// Copyright Bastian Eicher
// Licensed under the MIT License

using System.Net;
using System.Net.Security;
using System.Net.Sockets;
using System.Security.Cryptography.X509Certificates;
using System.Text;

namespace NanoByte.Common.Net;

/// <summary>
/// An HTTP server on the loopback interface that sends raw responses. Allows tests to violate the protocol and to act as a proxy server.
/// </summary>
internal sealed class RawHttpServer : IDisposable
{
    private readonly TcpListener _listener = new(IPAddress.Loopback, 0);
    private readonly Func<RawHttpRequest, byte[]> _handler;
    private readonly X509Certificate2? _certificate;
    private readonly List<RawHttpRequest> _requests = [];

    /// <summary>
    /// Starts the server.
    /// </summary>
    /// <param name="handler">Returns the raw response for a request. The connection is closed afterwards.</param>
    /// <param name="certificate">The certificate to use for TLS; <c>null</c> for plain HTTP.</param>
    public RawHttpServer(Func<RawHttpRequest, byte[]> handler, X509Certificate2? certificate = null)
    {
        _handler = handler;
        _certificate = certificate;

        _listener.Start();
        new Thread(Listen) {IsBackground = true}.Start();
    }

    public int Port => ((IPEndPoint)_listener.LocalEndpoint).Port;

    public Uri Uri => new($"{(_certificate == null ? "http" : "https")}://127.0.0.1:{Port}/");

    /// <summary>
    /// All requests received so far.
    /// </summary>
    public IReadOnlyList<RawHttpRequest> Requests
    {
        get
        {
            lock (_requests) return _requests.ToArray();
        }
    }

    public void Dispose() => _listener.Stop();

    private void Listen()
    {
        try
        {
            while (true)
            {
                var client = _listener.AcceptTcpClient();
                new Thread(() => Handle(client)) {IsBackground = true}.Start();
            }
        }
        catch (Exception ex) when (ex is SocketException or ObjectDisposedException or InvalidOperationException)
        {} // Server was stopped
    }

    private void Handle(TcpClient client)
    {
        try
        {
            using (client)
            {
                Stream stream = client.GetStream();
                if (_certificate != null)
                {
                    var sslStream = new SslStream(stream);
                    sslStream.AuthenticateAsServer(_certificate);
                    stream = sslStream;
                }

                var header = new StringBuilder();
                while (!header.ToString().EndsWith("\r\n\r\n"))
                {
                    int value = stream.ReadByte();
                    if (value == -1) return;
                    header.Append((char)value);
                }

                var request = new RawHttpRequest(header.ToString());
                lock (_requests) _requests.Add(request);

                var response = _handler(request);
                stream.Write(response, 0, response.Length);
                stream.Flush();

                // Close gracefully, so that the client receives everything
                client.Client.Shutdown(SocketShutdown.Send);
                client.ReceiveTimeout = 1000;
                while (stream.ReadByte() != -1) {}
            }
        }
        catch (Exception ex) when (ex is IOException or SocketException or ObjectDisposedException or System.Security.Authentication.AuthenticationException)
        {} // Client closed the connection
    }

    /// <summary>
    /// Builds a response with a <c>Content-Length</c> header.
    /// </summary>
    public static byte[] Response(string status, string body = "", params string[] headers)
        => Raw(status, body, [..headers, $"Content-Length: {body.Length}"]);

    /// <summary>
    /// Builds a response with a body that is sent as a single chunk.
    /// </summary>
    public static byte[] Chunked(string body)
        => Raw("200 OK", $"{body.Length:X}\r\n{body}\r\n0\r\n\r\n", "Transfer-Encoding: chunked");

    /// <summary>
    /// Builds a response without adding any headers that describe the body.
    /// </summary>
    public static byte[] Raw(string status, string body, params string[] headers)
        => Encoding.ASCII.GetBytes($"HTTP/1.1 {status}\r\n{string.Concat(headers.Select(x => x + "\r\n"))}Connection: close\r\n\r\n{body}");

    public static byte[] Redirect(Uri target)
        => Response("302 Found", "", $"Location: {target.AbsoluteUri}");

    public static byte[] Unauthorized()
        => Response("401 Unauthorized", "", "WWW-Authenticate: Basic realm=\"test\"");

    public static byte[] ProxyAuthenticationRequired()
        => Response("407 Proxy Authentication Required", "", "Proxy-Authenticate: Basic realm=\"test\"");
}

/// <summary>
/// A request received by <see cref="RawHttpServer"/>.
/// </summary>
/// <param name="header">The request line and the header fields.</param>
internal sealed class RawHttpRequest(string header)
{
    /// <summary>The path or, for proxy servers, the absolute URI or authority.</summary>
    public string Target { get; } = header.Split(' ')[1];

    /// <summary>The credentials in the format <c>user:password</c>; <c>null</c> if there are none.</summary>
    public string? Credentials => GetCredentials("Authorization");

    /// <summary>The proxy credentials in the format <c>user:password</c>; <c>null</c> if there are none.</summary>
    public string? ProxyCredentials => GetCredentials("Proxy-Authorization");

    private string? GetCredentials(string name)
    {
        string prefix = $"{name}: Basic ";
        return header.Split(["\r\n"], StringSplitOptions.None)
                     .FirstOrDefault(x => x.StartsWith(prefix, StringComparison.OrdinalIgnoreCase)) is {} line
            ? Encoding.UTF8.GetString(Convert.FromBase64String(line[prefix.Length..]))
            : null;
    }
}

/// <summary>
/// Returns credentials using a callback and records all calls.
/// </summary>
/// <param name="callback">Receives the URI and the number of previous calls.</param>
internal sealed class CallbackCredentialProvider(Func<Uri, int, NetworkCredential?> callback) : ICredentialProvider, ICredentialFeedback
{
    public readonly List<(Uri Uri, bool PreviousIncorrect)> Calls = [];
    public readonly List<(Uri Uri, string UserName)> Accepted = [];

    public NetworkCredential? GetCredential(Uri uri, bool previousIncorrect = false)
    {
        if (Calls.Count == 50) throw new InvalidOperationException("Endless credential requests");
        Calls.Add((uri, previousIncorrect));
        return callback(uri, Calls.Count - 1);
    }

    void ICredentialFeedback.Accepted(Uri uri, NetworkCredential credential) => Accepted.Add((uri, credential.UserName));
}
