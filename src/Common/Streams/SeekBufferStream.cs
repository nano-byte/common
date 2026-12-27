// Copyright Bastian Eicher
// Licensed under the MIT License

using System.Threading.Tasks;

namespace NanoByte.Common.Streams;

/// <summary>
/// Decorator that adds seek buffering to another <see cref="Stream"/>.
/// </summary>
/// <param name="underlyingStream">Underlying stream to delegate to. Will be disposed together with this stream.</param>
/// <param name="bufferSize">The maximum number of bytes to buffer for seeking backwards. Set this to 0 to allow forward but no backward seeking.</param>
public sealed class SeekBufferStream(Stream underlyingStream, int bufferSize = SeekBufferStream.DefaultBufferSize)
    : DelegatingStream(underlyingStream.CanRead ? underlyingStream : throw new ArgumentException("The underlying stream does not support reading.", nameof(underlyingStream)))
{
    /// <summary>
    /// The default for the maximum number of bytes to buffer for seeking backwards.
    /// </summary>
    public const int DefaultBufferSize = 256 * 1024;

    /// <summary>Stores already read bytes as a ring buffer.</summary>
    private readonly ArrayBuffer<byte> _buffer = new(bufferSize >= 0 ? bufferSize : throw new ArgumentOutOfRangeException(nameof(bufferSize)));

    /// <inheritdoc/>
    protected override void Dispose(bool disposing)
    {
        try
        {
            if (disposing) _buffer.Dispose();
        }
        finally
        {
            base.Dispose(disposing);
        }
    }

    /// <inheritdoc/>
    public override bool CanSeek => true;

    private long _position;

    /// <inheritdoc/>
    /// <exception cref="IOException">The value is negative.</exception>
    public override long Position
    {
        get => _position;
        set => _position = value >= 0 ? value : throw new IOException("Cannot seek to before the beginning of the stream.");
    }

    /// <inheritdoc/>
    /// <exception cref="IOException">The resulting position is negative.</exception>
    public override long Seek(long offset, SeekOrigin origin)
        => origin switch
        {
            SeekOrigin.Begin => Position = offset,
            SeekOrigin.Current => Position += offset,
            SeekOrigin.End => throw new NotSupportedException("Seeking from end is not supported."),
            _ => throw new ArgumentOutOfRangeException(nameof(origin), origin, null)
        };

    /// <summary>The current position of the <see cref="DelegatingStream.UnderlyingStream"/>.</summary>
    private long _underlyingPosition;

    /// <inheritdoc/>
    public override int Read(byte[] buffer, int offset, int count)
    {
        if (!TryReadFromBuffer(new Span<byte>(buffer, offset, count), out int read))
        {
            if (count > MaxRead) count = MaxRead;
            read = UnderlyingStream.Read(buffer, offset, count);
            _underlyingPosition += read;
            WriteToBuffer(new ReadOnlySpan<byte>(buffer, offset, read));
        }

        Position += read;
        return read;
    }

    /// <inheritdoc/>
    public override async Task<int> ReadAsync(byte[] buffer, int offset, int count, CancellationToken cancellationToken)
    {
        if (!TryReadFromBuffer(new Span<byte>(buffer, offset, count), out int read))
        {
            if (count > MaxRead) count = MaxRead;
            read = await UnderlyingStream.ReadAsync(buffer, offset, count, cancellationToken);
            _underlyingPosition += read;
            WriteToBuffer(new ReadOnlySpan<byte>(buffer, offset, read));
        }

        Position += read;
        return read;
    }

#if NET
    /// <inheritdoc/>
    public override int Read(Span<byte> buffer)
    {
        if (!TryReadFromBuffer(buffer, out int read))
        {
            if (buffer.Length > MaxRead) buffer = buffer[..MaxRead];
            read = UnderlyingStream.Read(buffer);
            _underlyingPosition += read;
            WriteToBuffer(buffer[..read]);
        }

        Position += read;
        return read;
    }

    /// <inheritdoc/>
    public override async ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default)
    {
        if (!TryReadFromBuffer(buffer.Span, out int read))
        {
            if (buffer.Length > MaxRead) buffer = buffer[..MaxRead];
            read = await UnderlyingStream.ReadAsync(buffer, cancellationToken);
            _underlyingPosition += read;
            WriteToBuffer(buffer.Span[..read]);
        }

        Position += read;
        return read;
    }
#endif

    /// <summary>The index of the next byte to be written in the <see cref="_buffer"/>.</summary>
    private int _nextWriteIndex;

    /// <summary>
    /// Tries to read data from the buffer to <paramref name="output"/>.
    /// </summary>
    /// <param name="output">The span to read the data to.</param>
    /// <param name="read">The number of bytes that were read.</param>
    /// <returns><c>true</c> if data was read from the buffer; <c>false</c> if <see cref="DelegatingStream.UnderlyingStream"/> should be used instead.</returns>
    /// <exception cref="IOException">Tried to read data outside of the buffered range.</exception>
    private bool TryReadFromBuffer(Span<byte> output, out int read)
    {
        long diff = Position - _underlyingPosition;
        if (-diff > _buffer.Length)
            throw new IOException(string.Format(Resources.SeekOffsetTooLarge, Position, diff, _underlyingPosition, _buffer.Length));

        switch (diff)
        {
            case > 0: // Seek forwards by performing read on underlying stream
                Position = _underlyingPosition;
                const int chunkSize = 81920;
                for (; diff > 0; diff -= chunkSize)
                    this.Read((int)Math.Min(diff, chunkSize));
                read = 0;
                return false;

            case 0: // Position in sync with underlying stream
                read = 0;
                return false;

            case < 0: // Seek backwards relative to underlying stream
                int startIndex = (_nextWriteIndex + (int)diff).Modulo(_buffer.Length);
                var data = startIndex < _nextWriteIndex
                    ? _buffer.Span[startIndex.._nextWriteIndex]
                    : _buffer.Span[startIndex..];
                if (data.Length > output.Length) data = data[..output.Length];
                data.CopyTo(output);
                read = data.Length;
                return true;
        }
    }

    /// <summary>
    /// The maximum number of bytes that may be read consecutively.
    /// </summary>
    private int MaxRead
        => _buffer.Length == 0
            ? int.MaxValue
            : _buffer.Length - _nextWriteIndex;

    /// <summary>
    /// Writes <paramref name="data"/> to the buffer.
    /// </summary>
    private void WriteToBuffer(ReadOnlySpan<byte> data)
    {
        if (_buffer.Length == 0) return;
        data.CopyTo(_buffer.Span[_nextWriteIndex..]);
        _nextWriteIndex = (_nextWriteIndex + data.Length).Modulo(_buffer.Length);
    }
}
