// Copyright Bastian Eicher
// Licensed under the MIT License

using System.Net;
using System.Net.Http.Headers;
using NanoByte.Common.Streams;

namespace NanoByte.Common.Net;

/// <summary>
/// A minimalistic HTTP server that only serves a single file on localhost. Useful for unit tests.
/// </summary>
[CLSCompliant(false)]
public sealed class MicroServer : HttpServer
{
    /// <summary>
    /// The URL under which the server root can be reached. Usually you should use <see cref="FileUri"/> instead.
    /// </summary>
    public Uri ServerUri => new($"http://localhost:{Port}/");

    /// <summary>
    /// The complete URL under which the server provides its file.
    /// </summary>
    public Uri FileUri => new(ServerUri, _resourceName);

    /// <summary>
    /// The content of the file to be served under <see cref="FileUri"/>.
    /// </summary>
    public Stream FileContent { get; private set; }

    /// <summary>
    /// Wait for twenty seconds every time before finishing a response.
    /// </summary>
    public bool Slow { get; set; }

    /// <summary>
    /// Ignore range requests and always respond with the entire file, like a server without range support.
    /// </summary>
    public bool IgnoreRanges { get; set; }

    /// <summary>
    /// The ETag to report for the file, including quotes; <c>null</c> to not report an ETag.
    /// </summary>
    public string? ETag { get; set; }

    private int _requestCount;

    /// <summary>
    /// The number of requests for the file that have been received so far.
    /// </summary>
    public int RequestCount => Volatile.Read(ref _requestCount);

    private long _bytesServed;

    /// <summary>
    /// The number of content bytes that have been served so far.
    /// </summary>
    public long BytesServed => Interlocked.Read(ref _bytesServed);

    private readonly string _resourceName;

    /// <summary>
    /// Starts serving a single file via HTTP on localhost.
    /// </summary>
    /// <param name="resourceName">The HTTP resource name under which to provide the content.</param>
    /// <param name="fileContent">The content of the file to serve.</param>
    public MicroServer([Localizable(false)] string resourceName, Stream fileContent) : base(localOnly: true)
    {
        _resourceName = resourceName;
        FileContent = fileContent;

        StartHandlingRequests();
    }

    protected override void HandleRequest(HttpListenerContext context)
    {
        // Only return one specific file
        if (context.Request.RawUrl != $"/{_resourceName}")
        {
            context.Response.StatusCode = (int)HttpStatusCode.NotFound;
            return;
        }

        Interlocked.Increment(ref _requestCount);

        // Delay finishing the file transfer if Slow-mode is active
        if (Slow) Thread.Sleep(20000);

        switch (context.Request.HttpMethod)
        {
            case "GET":
                HandleGet(context);
                break;

            case "PUT":
                FileContent = new MemoryStream();
                context.Request.InputStream.CopyToEx(FileContent);
                break;

            default:
                context.Response.StatusCode = (int)HttpStatusCode.MethodNotAllowed;
                break;
        }
    }

    private void HandleGet(HttpListenerContext context)
    {
        if (ETag != null) context.Response.AddHeader("ETag", ETag);

        if (!IgnoreRanges && FileContent.CanSeek)
        {
            context.Response.AddHeader("Accept-Ranges", "bytes");
            if (GetRequestedRange(context.Request) is {} range)
            {
                HandleRange(context.Response, range);
                return;
            }
        }

        var content = FileContent;
        long length = content.Length;
        context.Response.ContentLength64 = length;
        if (content.CanSeek) SendContent(context.Response, content, from: 0, length);
        else
        {
            Interlocked.Add(ref _bytesServed, length);
            content.CopyToEx(context.Response.OutputStream);
        }
    }

    private readonly object _positionLock = new();

    /// <summary>
    /// Sends a part of a seekable stream. Can safely be called for the same stream from multiple threads.
    /// </summary>
    private void SendContent(HttpListenerResponse response, Stream content, long from, long count)
    {
        // Count first, because the client may finish reading before we get to run again
        Interlocked.Add(ref _bytesServed, count);

        byte[] buffer = new byte[Math.Min(count, 80 * 1024)];
        while (count > 0)
        {
            int read;
            lock (_positionLock) // The position in the stream is shared between requests
            {
                content.Position = from;
                read = content.Read(buffer, 0, (int)Math.Min(count, buffer.Length));
            }
            if (read == 0) throw new EndOfStreamException();

            response.OutputStream.Write(buffer, 0, read);
            from += read;
            count -= read;
        }
    }

    /// <summary>
    /// Determines the range requested by the client.
    /// </summary>
    /// <returns>The requested range; <c>null</c> if the entire file should be sent.</returns>
    private RangeItemHeaderValue? GetRequestedRange(HttpListenerRequest request)
    {
        // Servers may ignore requests for multiple ranges
        if (!RangeHeaderValue.TryParse(request.Headers["Range"], out var header)
         || header is not {Unit: "bytes", Ranges.Count: 1}) return null;

        // The file has changed since the client's last request
        if (request.Headers["If-Range"] is {} ifRange && ifRange != ETag) return null;

        return header.Ranges.Single();
    }

    private void HandleRange(HttpListenerResponse response, RangeItemHeaderValue range)
    {
        var content = FileContent;
        long length = content.Length;
        long from = range.From ?? Math.Max(0, length - range.To!.Value);
        long to = range.From == null ? length - 1 : Math.Min(range.To ?? long.MaxValue, length - 1);
        if (from > to)
        {
            response.StatusCode = (int)HttpStatusCode.RequestedRangeNotSatisfiable;
            response.AddHeader("Content-Range", $"bytes */{length}");
            return;
        }

        long count = to - from + 1;
        response.StatusCode = (int)HttpStatusCode.PartialContent;
        response.AddHeader("Content-Range", $"bytes {from}-{to}/{length}");
        response.ContentLength64 = count;
        SendContent(response, content, from, count);
    }
}
