// Copyright Bastian Eicher
// Licensed under the MIT License

using System.Net;
using System.Net.Http;
using NanoByte.Common.Info;
using NanoByte.Common.Streams;
using NanoByte.Common.Tasks;
using NanoByte.Common.Threading;
#if NETFRAMEWORK
using System.Configuration;
#endif

namespace NanoByte.Common.Net;

/// <summary>
/// Downloads a file from a specific internet address to a stream.
/// </summary>
public class DownloadFile : TaskBase
{
    /// <inheritdoc/>
    public override string Name => string.Format(Resources.Downloading, Source);

    /// <inheritdoc/>
    protected override bool UnitsByte => true;

    /// <summary>
    /// The maximum number of bytes to download. The download fails as soon as this is exceeded.
    /// </summary>
    /// <remarks>For compressed responses this refers to the decompressed size.</remarks>
    public long BytesMaximum { get; set; } = long.MaxValue;

    /// <summary>
    /// The URL the file is to be downloaded from.
    /// </summary>
    /// <remarks>This value may change while the task is running, based on HTTP redirections.</remarks>
    [Description("The URL the file is to be downloaded from.")]
    public Uri Source { get; private set; }

    /// <summary>
    /// Set to <c>true</c> to add a No-Cache header to the request for any intermediate proxy servers.
    /// </summary>
    public bool NoCache { get; set; }

    /// <summary>
    /// Indicates whether the server has started sending content.
    /// </summary>
    public bool ContentStarted { get; private set; }

    private readonly Action<Stream> _callback;

    /// <summary>
    /// Creates a new download task.
    /// </summary>
    /// <param name="source">The URL the file is to be downloaded from.</param>
    /// <param name="callback">Called with a stream providing the download content. May stop reading before the end of the stream.</param>
    /// <param name="bytesTotal">The number of bytes the file to be downloaded is long. The file will be rejected if it does not have this length. -1 if the size is unknown.</param>
    public DownloadFile(Uri source, Action<Stream> callback, long bytesTotal = -1)
    {
        Source = source ?? throw new ArgumentNullException(nameof(source));
        _callback = callback ?? throw new ArgumentNullException(nameof(callback));
        UnitsTotal = bytesTotal;
    }

    /// <summary>
    /// Creates a new download task.
    /// </summary>
    /// <param name="source">The URL the file is to be downloaded from.</param>
    /// <param name="target">The local path to save the file to. A preexisting file will be overwritten.</param>
    /// <param name="bytesTotal">The number of bytes the file to be downloaded is long. The file will be rejected if it does not have this length. -1 if the size is unknown.</param>
    public DownloadFile(Uri source, [Localizable(false)] string target, long bytesTotal = -1)
        : this(source, stream =>
        {
            using var fileStream = File.Create(target);
            stream.CopyToEx(fileStream);
        }, bytesTotal)
    {}

    /// <summary>
    /// The HTTP Basic Auth credentials to use for <see cref="Source"/>.
    /// </summary>
    private NetworkCredential? _credentials;

    /// <summary>
    /// Changes the <see cref="Source"/> after a redirection.
    /// </summary>
    private void SetSource(Uri source)
    {
        if (source.GetRoot() != Source.GetRoot()) _credentials = null; // Never send credentials to a different server
        Source = source;
    }

    /// <summary>
    /// The proxy server and the credentials this task set for it, if any.
    /// </summary>
    private (Uri Proxy, NetworkCredential Credentials)? _proxyCredentials;

    private static readonly HttpClient _httpClient = new(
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
            AutomaticDecompression = DecompressionMethods.Deflate | DecompressionMethods.GZip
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

    /// <inheritdoc/>
    protected override void Execute()
    {
        // Give up after 10 attempts if credentials keep getting rejected
        for (int attempt = 1; !TryExecute(canRetry: attempt < 10); attempt++)
            Log.Info($"Retrying download for {Source} with credentials");
    }

    /// <summary>
    /// Performs a single attempt to download the file.
    /// </summary>
    /// <param name="canRetry"><c>false</c> if this is the last attempt.</param>
    /// <returns><c>true</c> if the download was successful; <c>false</c> if it should be retried with new credentials.</returns>
    private bool TryExecute(bool canRetry)
    {
        HttpRequestMessage? request = null;
        HttpStatusCode? statusCode = null;
        ICredentials? usedProxyCredentials = null;
        try
        {
            State = TaskState.Header;
            usedProxyCredentials = DefaultProxy?.Credentials;
            request = new(HttpMethod.Get, Source)
            {
                Headers =
                {
                    UserAgent = { new(ToToken(AppInfo.Current.Name) ?? "dotnet", ToToken(AppInfo.Current.Version)) },
                    CacheControl = new() { NoCache = NoCache },
                    Authorization = _credentials?.ToBasicAuth()
                }
            };
            using var response = _httpClient.Send(request, HttpCompletionOption.ResponseHeadersRead, CancellationToken);
            statusCode = response.StatusCode;
            response.EnsureSuccessStatusCode();

            CancellationToken.ThrowIfCancellationRequested();
            var (credentialSource, credentials) = (Source, _credentials); // May be changed by redirections
            HandleHeaders(response);

            State = TaskState.Data;
            ContentStarted = true;
            UnitsProcessed = 0;
            using var stream = new ProgressStream(
                response.Content.ReadAsStream(CancellationToken),
                new SynchronousProgress<long>(x =>
                {
                    CheckSize(x, endOfStream: x == UnitsProcessed);
                    UnitsProcessed = x;
                }),
                CancellationToken);
            if (UnitsTotal > 0) stream.SetLength(UnitsTotal);
            _callback(stream);

            // Report only after downloading, since saving credentials may involve user interaction
            ReportAcceptedProxyCredentials();
            if (credentials != null) (CredentialProvider as ICredentialFeedback)?.Accepted(credentialSource, credentials);
            return true;
        }
        #region Error handling
        catch (Exception ex) when (ex.IsHttpRequestException())
        {
#if NETFRAMEWORK
            var webException = ex.InnerException as WebException;
            statusCode ??= (webException?.Response as HttpWebResponse)?.StatusCode;
#else
            statusCode ??= (ex as HttpRequestException)?.StatusCode; // Set if a proxy refused to open a tunnel for HTTPS
#endif

            // The HTTP client changes the URI of the request when it follows redirections
            if (canRetry && RetryWithCredentials(statusCode, request?.RequestUri ?? Source, usedProxyCredentials)) return false;

            // Wrap exception to add context and since only certain exception types are allowed
            throw new WebException(string.Format(Resources.FailedToDownload, Source),
#if NETFRAMEWORK
                (Exception?)webException ?? ex, webException?.Status ?? default, webException?.Response);
#else
                ex);
#endif
        }
#if NETFRAMEWORK
        catch (ConfigurationErrorsException ex)
        {
            // Wrap exception since only certain exception types are allowed
            throw new WebException(ex.Message, ex);
        }
#endif
        catch (Exception ex) when (ex is NotSupportedException or ArgumentOutOfRangeException)
        {
            // Wrap exception since only certain exception types are allowed
            throw new WebException(ex.Message, ex);
        }
        #endregion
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
    /// Tries to get new credentials after a request failed.
    /// </summary>
    /// <param name="statusCode">The status code of the response, if any.</param>
    /// <param name="responseUri">The URI that sent the response. Different from <see cref="Source"/> if there were redirections.</param>
    /// <param name="usedProxyCredentials">The credentials that were set for <see cref="DefaultProxy"/> when the request was sent.</param>
    /// <returns><c>true</c> if the request should be sent again.</returns>
    private bool RetryWithCredentials(HttpStatusCode? statusCode, Uri responseUri, ICredentials? usedProxyCredentials)
    {
        if (CredentialProvider == null) return false;

        switch (statusCode)
        {
            case HttpStatusCode.Unauthorized:
                bool redirected = responseUri != Source;
                SetSource(responseUri);
                if (redirected && _credentials != null) return true; // The HTTP client drops credentials when it follows redirections

                _credentials = CredentialProvider.GetCredential(Source, previousIncorrect: _credentials != null);
                return _credentials != null;

            case HttpStatusCode.ProxyAuthenticationRequired when DefaultProxy is {} defaultProxy && defaultProxy.GetProxy(responseUri) is {} proxy:
                // The proxy is shared, so another task may have replaced the credentials since the request was sent
                if (!ReferenceEquals(defaultProxy.Credentials, usedProxyCredentials)) return true;

                // Only report credentials as incorrect if they came from the provider
                var proxyCredentials = CredentialProvider.GetCredential(proxy, previousIncorrect: _proxyCredentials != null);
                defaultProxy.Credentials = proxyCredentials;
                _proxyCredentials = proxyCredentials == null ? null : (proxy, proxyCredentials);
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
    /// Informs the credential provider that the proxy accepted the credentials this task set for it.
    /// </summary>
    private void ReportAcceptedProxyCredentials()
    {
        if (_proxyCredentials is not var (proxy, proxyCredentials)) return;
        _proxyCredentials = null; // Only report once

        // The proxy is shared, so another task may have replaced the credentials before the successful request
        if (!ReferenceEquals(DefaultProxy?.Credentials, proxyCredentials)) return;

        (CredentialProvider as ICredentialFeedback)?.Accepted(proxy, proxyCredentials);
    }

    private void HandleHeaders(HttpResponseMessage response)
    {
        if (response.RequestMessage?.RequestUri is {} source) SetSource(source);
        if (response.Content.Headers.ContentLength is {} contentLength) // Missing for chunked and compressed responses
        {
            CheckSize(contentLength, endOfStream: true);
            UnitsTotal = contentLength;
        }
    }

    /// <summary>
    /// Ensures that the content is not longer or shorter than expected.
    /// </summary>
    /// <param name="size">The number of bytes in the content so far.</param>
    /// <param name="endOfStream"><c>true</c> if there is no more content after this.</param>
    /// <exception cref="WebException">The content does not have the expected size.</exception>
    private void CheckSize(long size, bool endOfStream)
    {
        if (UnitsTotal != -1 && (size > UnitsTotal || (endOfStream && size < UnitsTotal)))
            throw new WebException(string.Format(Resources.FileNotExpectedSize, Source, UnitsTotal, size));
        if (size > BytesMaximum)
            throw new WebException(string.Format(Resources.FileNotExpectedSize, Source, BytesMaximum, size));
    }
}
