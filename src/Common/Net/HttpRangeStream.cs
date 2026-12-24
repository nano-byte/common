// Copyright Bastian Eicher
// Licensed under the MIT License

using System.Net;
using System.Net.Http;
using System.Net.Http.Headers;
using NanoByte.Common.Threading;

namespace NanoByte.Common.Net;

/// <summary>
/// Provides random access to a file on an HTTP server without downloading all of it, using range requests.
/// </summary>
/// <remarks>
/// <para>Call <see cref="Prefetch"/> before reading to avoid sending a large number of small requests.</para>
/// <para>Network problems and unsuitable server responses are reported as <see cref="WebException"/>s rather than <see cref="IOException"/>s. This allows callers to distinguish them from local disk problems.</para>
/// <para>Instances of this class are not thread-safe.</para>
/// </remarks>
public sealed class HttpRangeStream : Stream
{
    /// <summary>
    /// The number of bytes to download at once when reading outside of any range passed to <see cref="Prefetch"/>.
    /// </summary>
    private const int BlockSize = 64 * 1024;

    /// <summary>
    /// Ranges up to this size are kept in memory. Larger ranges are streamed.
    /// </summary>
    private const int MaxBufferedRange = 4 * 1024 * 1024;

    /// <summary>
    /// The maximum number of bytes to keep in memory across all buffered ranges.
    /// </summary>
    private const int MaxBufferedTotal = 4 * MaxBufferedRange;

    // Automatic decompression must be off, because it adds an Accept-Encoding header and ranges of compressed content are useless to us
    private static readonly HttpClient _httpClient = HttpRequestSender.CreateClient(DecompressionMethods.None);

    private readonly HttpRequestSender _requestSender = new(_httpClient);
    private readonly Uri _source;
    private readonly ICredentialProvider? _credentialProvider;
    private readonly CancellationToken _cancellationToken;

    /// <summary>
    /// Creates a new HTTP range stream. Does not send any requests yet.
    /// </summary>
    /// <param name="source">The URL of the file.</param>
    /// <param name="length">The expected size of the file in bytes. Responses for files with a different size are rejected.</param>
    /// <param name="credentialProvider">Used to retrieve credentials on demand; can be <c>null</c>.</param>
    /// <param name="cancellationToken">Used to signal when the user wants to cancel. If signaled, read requests will start throwing <see cref="OperationCanceledException"/>.</param>
    public HttpRangeStream(Uri source, long length, ICredentialProvider? credentialProvider = null, CancellationToken cancellationToken = default)
    {
        _source = source ?? throw new ArgumentNullException(nameof(source));
        Length = length >= 0 ? length : throw new ArgumentOutOfRangeException(nameof(length), "Must not be negative.");
        _credentialProvider = credentialProvider;
        _cancellationToken = cancellationToken;
    }

    /// <inheritdoc/>
    public override long Length { get; }

    /// <summary>
    /// The number of content bytes that have been downloaded so far.
    /// </summary>
    public long BytesDownloaded { get; private set; }

    #region Ranges
    /// <summary>A range of bytes in the file. The end is exclusive.</summary>
    private readonly struct ByteRange(long start, long end)
    {
        public readonly long Start = start, End = end;
        public long Length => End - Start;
        public bool Contains(long position) => position >= Start && position < End;
    }

    /// <summary>The ranges passed to <see cref="Prefetch"/> after merging. Sorted and not overlapping.</summary>
    private List<ByteRange> _planned = [];

    /// <summary>The parts of the ranges passed to <see cref="Prefetch"/> that were already in memory. Needed again if they are evicted before they are read. Sorted and not overlapping.</summary>
    private List<ByteRange> _plannedBuffered = [];

    /// <summary>Downloaded ranges, oldest first.</summary>
    private readonly List<(ByteRange range, byte[] data)> _buffers = [];

    /// <summary>
    /// Announces which parts of the file are going to be read. Replaces any previously announced ranges.
    /// </summary>
    /// <param name="ranges">The ranges that are going to be read. May be unordered and overlapping.</param>
    /// <param name="maxGap">Ranges that are at most this many bytes apart are merged. The gaps between them are downloaded and discarded.</param>
    /// <returns>The number of bytes that will be downloaded when reading all <paramref name="ranges"/>, including gaps but excluding data that is already in memory.</returns>
    /// <remarks>
    /// Each merged range is downloaded with a single request, the first time it is read from.
    /// Small ranges are kept in memory for a while. Large ranges are streamed and should therefore be read in ascending order. Going backwards causes additional requests.
    /// </remarks>
    /// <exception cref="ArgumentOutOfRangeException">One of the <paramref name="ranges"/> is not within the file.</exception>
    public long Prefetch(IEnumerable<(long offset, long length)> ranges, long maxGap = 64 * 1024)
    {
        #region Sanity checks
        if (ranges == null) throw new ArgumentNullException(nameof(ranges));
        if (maxGap < 0) throw new ArgumentOutOfRangeException(nameof(maxGap), "Must not be negative.");
        #endregion

        var buffered = new List<ByteRange>();
        var planned = Merge(ranges.Select(ToRange).Select(x => ExcludeBuffered(x, buffered)), maxGap);
        _planned = planned;
        _plannedBuffered = Merge(buffered, maxGap);

        // Only keep the current response if it can be used for the new plan without having to skip a lot of data
        if (!planned.Any(x => x.End == _remaining.End && x.Start - _remaining.Start <= maxGap)) CloseResponse();

        return planned.Sum(x => x.Length);
    }

    /// <summary>
    /// Sorts ranges and merges those that are at most <paramref name="maxGap"/> bytes apart.
    /// </summary>
    private static List<ByteRange> Merge(IEnumerable<ByteRange> ranges, long maxGap)
    {
        var result = new List<ByteRange>();
        foreach (var range in ranges.Where(x => x.Length > 0).OrderBy(x => x.Start))
        {
            if (result.Count > 0 && result[^1] is var previous && range.Start - previous.End <= maxGap)
                result[^1] = new(previous.Start, Math.Max(previous.End, range.End));
            else
                result.Add(range);
        }
        return result;
    }

    private ByteRange ToRange((long offset, long length) range)
        => range.offset >= 0 && range.length >= 0 && range.offset <= Length - range.length
            ? new(range.offset, range.offset + range.length)
            : throw new ArgumentOutOfRangeException(nameof(range), $"{range} is not within the file.");

    /// <summary>
    /// Cuts off the start and end of a range if they are already in memory.
    /// </summary>
    /// <param name="range">The range to cut.</param>
    /// <param name="excluded">The parts that were cut off are added here.</param>
    private ByteRange ExcludeBuffered(ByteRange range, List<ByteRange> excluded)
    {
        // Sort to handle multiple adjacent buffers, regardless of the order they were downloaded in
        foreach (var buffered in _buffers.Select(x => x.range).OrderBy(x => x.Start))
        {
            if (range.Length == 0) return range;
            if (!buffered.Contains(range.Start)) continue;

            long start = Math.Min(buffered.End, range.End);
            excluded.Add(new(range.Start, start));
            range = new(start, range.End);
        }
        foreach (var buffered in _buffers.Select(x => x.range).OrderByDescending(x => x.End))
        {
            if (range.Length == 0) return range;
            if (!buffered.Contains(range.End - 1)) continue;

            long end = Math.Max(buffered.Start, range.Start);
            excluded.Add(new(end, range.End));
            range = new(range.Start, end);
        }
        return range;
    }

    /// <summary>
    /// Determines the range to download for reading at a specific position.
    /// </summary>
    private ByteRange GetRangeFor(long position)
    {
        long start = position - position % BlockSize;
        long end = Math.Min(start + BlockSize, Length);

        foreach (var range in _planned)
        {
            if (range.Contains(position)) return range;
            if (range.End <= position) start = Math.Max(start, range.End);
            else end = Math.Min(end, range.Start);
        }

        // Was in memory when it was announced, but has been evicted since
        foreach (var range in _plannedBuffered)
            if (range.Contains(position)) return range;

        return new(start, end);
    }
    #endregion

    #region Requests
    /// <summary>The URI <see cref="_source"/> redirected to, if any.</summary>
    private Uri? _redirectTarget;

    /// <summary>
    /// Identifies the version of the file each server sent. Only contains servers that provided a strong ETag.
    /// Tracked per server, because different mirrors may use different ETags for the same file.
    /// </summary>
    private readonly Dictionary<string, EntityTagHeaderValue> _etags = [];

    private HttpResponseMessage? _response;
    private Stream? _content;

    /// <summary>The part of the current response that has not been read yet.</summary>
    private ByteRange _remaining;

    /// <summary>
    /// Requests a range, replacing the current response.
    /// </summary>
    /// <exception cref="WebException">The request failed or the server did not respond with the requested range.</exception>
    private void Open(ByteRange range)
    {
        CloseResponse();
        _requestSender.ReportAcceptedCredentials(_credentialProvider); // The previous response may not have been read to the end

        _response = Request(range);
        _content = _response.Content.ReadAsStream(_cancellationToken);
        _remaining = range;
    }

    private void CloseResponse()
    {
        _content?.Dispose();
        _content = null;
        _response?.Dispose();
        _response = null;
        _remaining = default;
    }

    private HttpResponseMessage Request(ByteRange range)
    {
        // Avoid repeating the redirect. In addition to being faster, this ensures we do not get sent to a different mirror each time.
        if (_redirectTarget != null)
        {
            try
            {
                // Only use credentials already known for the redirect target. Asking for new ones is pointless if the redirect target has expired.
                return Request(range, _redirectTarget, credentialProvider: null);
            }
            catch (WebException ex) when (ex is not FileChangedException) // Another server may not be able to detect the change
            {
                // Redirect targets may only be valid for a limited time
                Log.Debug($"Failed to reuse redirect target for {_source}", ex);
                _redirectTarget = null;
            }
        }

        var response = Request(range, _source, _credentialProvider);
        if (response.RequestMessage?.RequestUri is {} uri && uri != _source) _redirectTarget = uri;
        return response;
    }

    private HttpResponseMessage Request(ByteRange range, Uri uri, ICredentialProvider? credentialProvider)
    {
        // Do not set If-Range, because it would also be sent to redirect targets, which may use different ETags. Validate() compares the ETag instead.
        var response = _requestSender.Send(uri, credentialProvider, _cancellationToken, request =>
        {
            request.Headers.Range = new(range.Start, range.End - 1);
            request.Headers.AcceptEncoding.Add(new("identity"));
        });

        try
        {
            Validate(response, range, response.RequestMessage?.RequestUri ?? uri);
            return response;
        }
        #region Error handling
        catch
        {
            response.Dispose();
            throw;
        }
        #endregion
    }

    /// <summary>
    /// Ensures that a response contains exactly the requested range of the expected file.
    /// </summary>
    /// <param name="response">The response to check.</param>
    /// <param name="range">The requested range.</param>
    /// <param name="uri">The URI the response came from, after following redirects.</param>
    private void Validate(HttpResponseMessage response, ByteRange range, Uri uri)
    {
        if (response.StatusCode != HttpStatusCode.PartialContent)
            throw new WebException($"The server did not provide a partial download for {_source}. Status code: {(int)response.StatusCode}");

        var contentRange = response.Content.Headers.ContentRange;
        if (contentRange?.Length is {} length && length != Length)
            throw new WebException(string.Format(Resources.FileNotExpectedSize, _source, Length, length));
        if (contentRange is not {Unit: "bytes", HasLength: true} || contentRange.From != range.Start || contentRange.To != range.End - 1)
            throw new WebException($"The server provided the wrong range for {_source}. Requested: {range.Start}-{range.End - 1}/{Length}. Received: {contentRange}");

        if (response.Content.Headers.ContentEncoding.Any(x => !StringComparer.OrdinalIgnoreCase.Equals(x, "identity")))
            throw new WebException($"The server provided a compressed range for {_source}.");

        if (response.Headers.ETag is {IsWeak: false} etag)
        {
            if (!_etags.TryGetValue(uri.Authority, out var previous)) _etags.Add(uri.Authority, etag);
            else if (!previous.Equals(etag)) throw new FileChangedException($"The file at {_source} changed while downloading.");
        }
    }

    /// <summary>
    /// Indicates that a server provided a different version of the file than before.
    /// </summary>
    private sealed class FileChangedException(string message) : WebException(message);

    /// <summary>
    /// Reads from the current response.
    /// </summary>
    /// <exception cref="WebException">The connection was lost.</exception>
    private int ReadContent(byte[] buffer, int offset, int count)
    {
        _cancellationToken.ThrowIfCancellationRequested();

        int read;
        try
        {
            read = ReadCancelable(_content!, buffer, offset, (int)Math.Min(count, _remaining.Length));
            if (read == 0) throw new EndOfStreamException();
        }
        #region Error handling
        catch (OperationCanceledException)
        {
            CloseResponse();
            throw;
        }
        catch (Exception ex) when (ex is IOException or WebException || ex.IsHttpRequestException())
        {
            CloseResponse();
            _cancellationToken.ThrowIfCancellationRequested();

            // Wrap exception to distinguish network from disk problems
            throw new WebException(string.Format(Resources.FailedToDownload, _source), ex);
        }
        #endregion

        BytesDownloaded += read;
        _remaining = new(_remaining.Start + read, _remaining.End);
        if (_remaining.Length == 0)
        {
            CloseResponse();
            _requestSender.ReportAcceptedCredentials(_credentialProvider);
        }

        return read;
    }

    /// <summary>
    /// Reads from a stream. Unlike <see cref="Stream.Read(byte[],int,int)"/> this can be canceled while waiting for data.
    /// </summary>
    private int ReadCancelable(Stream stream, byte[] buffer, int offset, int count)
    {
        if (!_cancellationToken.CanBeCanceled) return stream.Read(buffer, offset, count);

#if NETFRAMEWORK
        // Network streams ignore the cancellation token, so we need to abandon the read instead.
        // Use a separate buffer, because an abandoned read may still write to it later.
        byte[] data = new byte[Math.Min(count, BlockSize)];
        var task = stream.ReadAsync(data, 0, data.Length);
        try
        {
            task.Wait(_cancellationToken);
        }
        catch (AggregateException ex)
        {
            throw ex.RethrowFirstInner();
        }
        Buffer.BlockCopy(data, 0, buffer, offset, task.Result);
        return task.Result;
#else
        return ThreadUtils.RunTask(() => stream.ReadAsync(buffer, offset, count, _cancellationToken));
#endif
    }
    #endregion

    #region Reading
    /// <inheritdoc/>
    public override int Read(byte[] buffer, int offset, int count)
    {
        #region Sanity checks
        if (buffer == null) throw new ArgumentNullException(nameof(buffer));
        if (offset < 0) throw new ArgumentOutOfRangeException(nameof(offset));
        if (count < 0 || count > buffer.Length - offset) throw new ArgumentOutOfRangeException(nameof(count));
        if (_disposed) throw new ObjectDisposedException(nameof(HttpRangeStream));
        #endregion

        _cancellationToken.ThrowIfCancellationRequested();
        if (count == 0 || _position >= Length) return 0;

        int read = ReadBuffered(buffer, offset, count);
        if (read == 0)
        {
            // Continue current response if possible, otherwise start a new one
            if (!_remaining.Contains(_position))
            {
                var range = GetRangeFor(_position);
                if (range.Length <= MaxBufferedRange)
                {
                    Download(range);
                    read = ReadBuffered(buffer, offset, count);
                    _position += read;
                    return read;
                }
                Open(new(_position, range.End));
            }

            SkipTo(_position);
            read = ReadContent(buffer, offset, count);
        }

        _position += read;
        return read;
    }

    /// <summary>
    /// Reads from the data held in memory.
    /// </summary>
    /// <returns>The number of bytes read; 0 if there is no data in memory for the current position.</returns>
    private int ReadBuffered(byte[] buffer, int offset, int count)
    {
        foreach (var (range, data) in _buffers)
        {
            if (range.Contains(_position))
            {
                int read = (int)Math.Min(count, range.End - _position);
                Buffer.BlockCopy(data, (int)(_position - range.Start), buffer, offset, read);
                return read;
            }
        }
        return 0;
    }

    /// <summary>
    /// Downloads an entire range into memory.
    /// </summary>
    private void Download(ByteRange range)
    {
        Open(range);

        byte[] data = new byte[range.Length];
        for (int count = 0; count < data.Length;)
            count += ReadContent(data, count, data.Length - count);

        _buffers.Add((range, data));
        while (_buffers.Sum(x => x.range.Length) > MaxBufferedTotal) _buffers.RemoveAt(0);
    }

    /// <summary>
    /// Discards data from the current response until a specific position is reached.
    /// </summary>
    private void SkipTo(long position)
    {
        if (_remaining.Start == position) return;

        byte[] buffer = new byte[BlockSize];
        while (_remaining.Start < position)
            ReadContent(buffer, 0, (int)Math.Min(buffer.Length, position - _remaining.Start));
    }
    #endregion

    #region Stream
    private long _position;

    /// <inheritdoc/>
    public override long Position
    {
        get => _position;
        set => _position = value >= 0 ? value : throw new ArgumentOutOfRangeException(nameof(value), "Must not be negative.");
    }

    /// <inheritdoc/>
    public override long Seek(long offset, SeekOrigin origin)
    {
        long position = origin switch
        {
            SeekOrigin.Begin => offset,
            SeekOrigin.Current => _position + offset,
            SeekOrigin.End => Length + offset,
            _ => throw new ArgumentOutOfRangeException(nameof(origin))
        };
        if (position < 0) throw new IOException("Unable to seek before the beginning of the stream.");
        return _position = position;
    }

    private bool _disposed;

    /// <inheritdoc/>
    public override bool CanRead => !_disposed;

    /// <inheritdoc/>
    public override bool CanSeek => !_disposed;

    /// <inheritdoc/>
    public override bool CanWrite => false;

    /// <inheritdoc/>
    public override void Flush() {}

    /// <inheritdoc/>
    public override void SetLength(long value) => throw new NotSupportedException();

    /// <inheritdoc/>
    public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();

    /// <inheritdoc/>
    protected override void Dispose(bool disposing)
    {
        if (disposing && !_disposed)
        {
            _disposed = true;
            CloseResponse();
            _buffers.Clear();

            // The last response may not have been read to the end
            if (!_cancellationToken.IsCancellationRequested) _requestSender.ReportAcceptedCredentials(_credentialProvider);
        }
        base.Dispose(disposing);
    }
    #endregion
}
