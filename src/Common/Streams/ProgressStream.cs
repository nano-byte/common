// Copyright Bastian Eicher
// Licensed under the MIT License

using System.Threading.Tasks;

namespace NanoByte.Common.Streams;

/// <summary>
/// Decorator that adds progress-tracking and cancellation to another <see cref="Stream"/>.
/// </summary>
/// <param name="underlyingStream">Underlying stream to delegate to. Will be disposed together with this stream.</param>
/// <param name="progress">Used to report back the number of bytes that have been read or written.</param>
/// <param name="cancellationToken">Used to signal when the user wants to cancel the stream. If signaled read an write requests will start throwing <see cref="OperationCanceledException"/>.</param>
public sealed class ProgressStream(Stream underlyingStream, IProgress<long>? progress = null, CancellationToken cancellationToken = default) : DelegatingStream(underlyingStream)
{
    private long? _length;

    /// <summary>
    /// The length of the underlying stream if <see cref="Stream.CanSeek"/> is <c>true</c>. Otherwise, the number of bytes read or written so far.
    /// This value can also be overriden by <see cref="SetLength"/>.
    /// </summary>
    public override long Length => _length ?? (UnderlyingStream.CanSeek ? UnderlyingStream.Length : _counter);

    /// <summary>
    /// Overrides the value returned by <see cref="Length"/>. Does not affect the underlying stream.
    /// </summary>
    public override void SetLength(long value) => _length = value;

    /// <inheritdoc/>
    public override int Read(byte[] buffer, int offset, int count)
        => Report(UnderlyingStream.Read(buffer, offset, count), requested: count);

    /// <inheritdoc/>
    public override void Write(byte[] buffer, int offset, int count)
    {
        UnderlyingStream.Write(buffer, offset, count);
        Report(count);
    }

    /// <inheritdoc/>
    public override async Task<int> ReadAsync(byte[] buffer, int offset, int count, CancellationToken ct)
    {
        using var cts = CombineTokens(ct);
        return Report(await UnderlyingStream.ReadAsync(buffer, offset, count, cts.Token), requested: count);
    }

    /// <inheritdoc/>
    public override async Task WriteAsync(byte[] buffer, int offset, int count, CancellationToken ct)
    {
        using var cts = CombineTokens(ct);
        await UnderlyingStream.WriteAsync(buffer, offset, count, cts.Token);
        Report(count);
    }

    private CancellationTokenSource CombineTokens(CancellationToken otherToken)
        => CancellationTokenSource.CreateLinkedTokenSource(otherToken, cancellationToken);

#if NET
    /// <inheritdoc/>
    public override int Read(Span<byte> buffer)
        => Report(UnderlyingStream.Read(buffer), requested: buffer.Length);

    /// <inheritdoc/>
    public override async ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken ct = default)
    {
        using var cts = CombineTokens(ct);
        return Report(await UnderlyingStream.ReadAsync(buffer, cts.Token), requested: buffer.Length);
    }

    /// <inheritdoc/>
    public override void Write(ReadOnlySpan<byte> buffer)
    {
        UnderlyingStream.Write(buffer);
        Report(buffer.Length);
    }

    /// <inheritdoc/>
    public override async ValueTask WriteAsync(ReadOnlyMemory<byte> buffer, CancellationToken ct = default)
    {
        using var cts = CombineTokens(ct);
        await UnderlyingStream.WriteAsync(buffer, cts.Token);
        Report(buffer.Length);
    }
#endif

    private long _counter;

    /// <summary>
    /// Reports the current progress. Reading zero bytes is only reported if it indicates the end of the stream.
    /// </summary>
    /// <param name="count">Number of bytes read or written in the current operation.</param>
    /// <param name="requested">The number of bytes that were requested to be read; <c>null</c> when writing.</param>
    /// <returns><paramref name="count"/></returns>
    /// <exception cref="OperationCanceledException">Cancellation has been requested.</exception>
    private int Report(int count, int? requested = null)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (requested != 0) progress?.Report(Interlocked.Add(ref _counter, count));
        return count;
    }
}
