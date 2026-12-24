// Copyright Bastian Eicher
// Licensed under the MIT License

using System.Net;
using System.Net.Http;
using NanoByte.Common.Info;
#if NETFRAMEWORK
using System.Configuration;
#endif

namespace NanoByte.Common.Net;

/// <summary>
/// Sends HTTP GET requests, asking for server and proxy credentials when required and translating exceptions to <see cref="WebException"/>s.
/// </summary>
/// <param name="client">The HTTP client used to send the requests.</param>
/// <remarks>Remembers credentials between requests. Instances of this class are not thread-safe.</remarks>
internal sealed class HttpRequestSender(HttpClient client)
{
    /// <summary>
    /// Creates a new HTTP client with no timeout. Should be reused for multiple requests.
    /// </summary>
    /// <param name="automaticDecompression">The types of transport compression to request from servers and to transparently decompress.</param>
    public static HttpClient CreateClient(DecompressionMethods automaticDecompression)
        => new(
#if NETFRAMEWORK
            new HttpClientHandler
            {
#else
            new SocketsHttpHandler
            {
                Proxy = new CurrentDefaultProxy(),
                PooledConnectionLifetime = TimeSpan.FromMinutes(1),
                SslOptions = {RemoteCertificateValidationCallback = NetUtils.ValidateServerCertificate}, // Ignores ServicePointManager
#endif
                AutomaticDecompression = automaticDecompression
            }
        )
        {
            Timeout = Timeout.InfiniteTimeSpan
        };

#if !NETFRAMEWORK
    /// <summary>
    /// Forwards to the current <see cref="HttpClient.DefaultProxy"/>, since <see cref="SocketsHttpHandler"/> only reads the proxy and its credentials once.
    /// </summary>
    private sealed class CurrentDefaultProxy : IWebProxy, ICredentials
    {
        public ICredentials? Credentials { get => this; set => throw new NotSupportedException(); }
        public Uri? GetProxy(Uri destination) => HttpClient.DefaultProxy.GetProxy(destination);
        public bool IsBypassed(Uri host) => HttpClient.DefaultProxy.IsBypassed(host);
        public NetworkCredential? GetCredential(Uri uri, string authType) => HttpClient.DefaultProxy.Credentials?.GetCredential(uri, authType);
    }
#endif

    /// <summary>
    /// The maximum number of times to send a request if credentials keep getting rejected.
    /// </summary>
    private const int MaxAttempts = 10;

    /// <summary>
    /// The HTTP Basic Auth credentials to use. Tracked per server root, to never send credentials to a different server after a redirection.
    /// </summary>
    private readonly Dictionary<Uri, NetworkCredential> _credentials = [];

    /// <summary>
    /// The last credentials that were accepted and the URI they were accepted for, if this has not been reported yet.
    /// </summary>
    private (Uri Uri, NetworkCredential Credentials)? _acceptedCredentials;

    /// <summary>
    /// The last credentials that were reported as accepted.
    /// </summary>
    private NetworkCredential? _reportedCredentials;

    /// <summary>
    /// The proxy server and the credentials this instance set for it, if any.
    /// </summary>
    private (Uri Proxy, NetworkCredential Credentials)? _proxyCredentials;

    /// <summary>
    /// Indicates whether a request succeeded since <see cref="_proxyCredentials"/> was set.
    /// </summary>
    private bool _proxyCredentialsAccepted;

    /// <summary>
    /// Sends an HTTP GET request. Returns as soon as the response headers have been received.
    /// </summary>
    /// <param name="uri">The URI to send the request to.</param>
    /// <param name="credentialProvider">Used to retrieve credentials on demand; can be <c>null</c>.</param>
    /// <param name="cancellationToken">Used to cancel the request.</param>
    /// <param name="configure">Callback for setting additional request headers. May be called multiple times.</param>
    /// <returns>A response with a successful status code.</returns>
    /// <exception cref="OperationCanceledException">The request was canceled.</exception>
    /// <exception cref="WebException">The request failed.</exception>
    public HttpResponseMessage Send(Uri uri, ICredentialProvider? credentialProvider, CancellationToken cancellationToken, Action<HttpRequestMessage>? configure = null)
    {
        for (int attempt = 1;; attempt++)
        {
            HttpRequestMessage? request = null;
            HttpResponseMessage? response = null;
            ICredentials? usedProxyCredentials = null;
            try
            {
                usedProxyCredentials = DefaultProxy?.Credentials;
                _credentials.TryGetValue(uri.GetRoot(), out var credentials);
                request = new(HttpMethod.Get, uri)
                {
                    Headers =
                    {
                        UserAgent = {new(ToToken(AppInfo.Current.Name) ?? "dotnet", ToToken(AppInfo.Current.Version))},
                        Authorization = credentials?.ToBasicAuth()
                    }
                };
                configure?.Invoke(request);

#if NETFRAMEWORK
                RaiseConnectionLimit(uri);
#endif
                response = client.Send(request, HttpCompletionOption.ResponseHeadersRead, cancellationToken);
                response.EnsureSuccessStatusCode();
#if NETFRAMEWORK
                // The request may have been redirected to a different server
                if (response.RequestMessage?.RequestUri is {} finalUri) RaiseConnectionLimit(finalUri);
#endif
                if (credentials != null && !ReferenceEquals(credentials, _reportedCredentials)) _acceptedCredentials = (uri, credentials);
                if (_proxyCredentials != null) _proxyCredentialsAccepted = true;
                return response;
            }
            #region Error handling
            catch (Exception ex)
            {
                var statusCode = response?.StatusCode;
                response?.Dispose();

                if (ex.IsHttpRequestException())
                {
#if NETFRAMEWORK
                    statusCode ??= ((ex.InnerException as WebException)?.Response as HttpWebResponse)?.StatusCode;
#else
                    statusCode ??= (ex as HttpRequestException)?.StatusCode; // Set if a proxy refused to open a tunnel for HTTPS
#endif

                    // The HTTP client changes the URI of the request when it follows redirections
                    if (attempt < MaxAttempts && UpdateCredentials(ref uri, request?.RequestUri ?? uri, statusCode, usedProxyCredentials, credentialProvider))
                    {
                        Log.Info($"Retrying download for {uri} with credentials");
                        continue;
                    }
                }

                if (WrapException(ex, uri) is {} wrapped) throw wrapped;
                throw;
            }
            #endregion
        }
    }

#if NETFRAMEWORK
    /// <summary>
    /// Removes the default limit of two connections per server, like in modern .NET.
    /// Otherwise, responses that are kept open could block further requests indefinitely.
    /// </summary>
    private static void RaiseConnectionLimit(Uri uri)
    {
        if (!uri.IsAbsoluteUri || (uri.Scheme != Uri.UriSchemeHttp && uri.Scheme != Uri.UriSchemeHttps)) return;
        ServicePointManager.FindServicePoint(uri, DefaultProxy).ConnectionLimit = int.MaxValue;
    }
#endif

    /// <summary>
    /// Wraps HTTP-related exceptions to add context and since only certain exception types are allowed.
    /// </summary>
    /// <param name="exception">The exception to wrap.</param>
    /// <param name="uri">The URI the request was sent to.</param>
    /// <returns>The wrapped exception; <c>null</c> if <paramref name="exception"/> does not need to be wrapped.</returns>
    public static WebException? WrapException(Exception exception, Uri uri)
    {
        if (exception.IsHttpRequestException())
        {
            string message = string.Format(Resources.FailedToDownload, uri);
#if NETFRAMEWORK
            if (exception.InnerException is WebException webException)
                return new WebException(message, webException, webException.Status, webException.Response);
#endif
            return new WebException(message, exception);
        }

#if NETFRAMEWORK
        if (exception is ConfigurationErrorsException)
            return new WebException(exception.Message, exception);
#endif

        return exception is NotSupportedException or ArgumentOutOfRangeException
            ? new WebException(exception.Message, exception)
            : null;
    }

    /// <summary>
    /// Replaces all characters that are not allowed in HTTP header tokens (e.g., spaces) with dashes.
    /// </summary>
    private static string? ToToken(string? value)
        => value.EmptyAsNull() is {} nonEmpty
            ? new(nonEmpty.Select(c => IsTokenChar(c) ? c : '-').ToArray())
            : null;

    private static bool IsTokenChar(char c)
        => c is >= 'a' and <= 'z' or >= 'A' and <= 'Z' or >= '0' and <= '9'
            or '!' or '#' or '$' or '%' or '&' or '\'' or '*' or '+' or '-' or '.' or '^' or '_' or '`' or '|' or '~';

    /// <summary>
    /// Tries to get new credentials in response to a failed request.
    /// </summary>
    /// <param name="uri">The URI the request was sent to. Changed to <paramref name="responseUri"/> if that is what requires credentials.</param>
    /// <param name="responseUri">The URI that sent the response. Different from <paramref name="uri"/> if there were redirections.</param>
    /// <param name="statusCode">The status code of the response, if any.</param>
    /// <param name="usedProxyCredentials">The credentials that were set for <see cref="DefaultProxy"/> when the request was sent.</param>
    /// <param name="credentialProvider">Used to retrieve credentials; can be <c>null</c>.</param>
    /// <returns><c>true</c> if the request should be retried.</returns>
    private bool UpdateCredentials(ref Uri uri, Uri responseUri, HttpStatusCode? statusCode, ICredentials? usedProxyCredentials, ICredentialProvider? credentialProvider)
    {
        if (credentialProvider == null) return false;

        switch (statusCode)
        {
            case HttpStatusCode.Unauthorized:
                bool redirected = responseUri != uri;
                uri = responseUri;
                var root = uri.GetRoot();
                bool hasCredentials = _credentials.ContainsKey(root);
                if (redirected && hasCredentials) return true; // The HTTP client drops credentials when it follows redirections

                _acceptedCredentials = null;
                _credentials.Remove(root);
                if (credentialProvider.GetCredential(uri, previousIncorrect: hasCredentials) is not {} credentials) return false;
                _credentials.Add(root, credentials);
                return true;

            case HttpStatusCode.ProxyAuthenticationRequired when DefaultProxy is {} defaultProxy && defaultProxy.GetProxy(responseUri) is {} proxy:
                // The proxy is shared, so someone else may have replaced the credentials since the request was sent
                if (!ReferenceEquals(defaultProxy.Credentials, usedProxyCredentials)) return true;

                // Only report credentials as incorrect if they came from the provider
                var proxyCredentials = credentialProvider.GetCredential(proxy, previousIncorrect: _proxyCredentials != null);
                defaultProxy.Credentials = proxyCredentials;
                _proxyCredentials = proxyCredentials == null ? null : (proxy, proxyCredentials);
                _proxyCredentialsAccepted = false;
                return proxyCredentials != null;

            default:
                return false;
        }
    }

    private static IWebProxy? DefaultProxy
#if NETFRAMEWORK
        => WebRequest.DefaultWebProxy;
#else
        => HttpClient.DefaultProxy;
#endif

    /// <summary>
    /// Informs the credential provider about credentials that were accepted and have not been reported yet.
    /// Should be called after the response content has been processed, since saving credentials may involve user interaction.
    /// </summary>
    public void ReportAcceptedCredentials(ICredentialProvider? credentialProvider)
    {
        var feedback = credentialProvider as ICredentialFeedback;

        if (_proxyCredentialsAccepted && _proxyCredentials is var (proxy, proxyCredentials))
        {
            _proxyCredentials = null; // Only report once

            // The proxy is shared, so someone else may have replaced the credentials before the successful request
            if (ReferenceEquals(DefaultProxy?.Credentials, proxyCredentials))
                feedback?.Accepted(proxy, proxyCredentials);
        }

        if (_acceptedCredentials is var (uri, credentials))
        {
            _acceptedCredentials = null;
            _reportedCredentials = credentials; // Only report once
            feedback?.Accepted(uri, credentials);
        }
    }
}
