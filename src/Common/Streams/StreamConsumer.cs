// Copyright Bastian Eicher
// Licensed under the MIT License

using System.Diagnostics;
using NanoByte.Common.Threading;

namespace NanoByte.Common.Streams;

/// <summary>
/// Continuously reads lines from a <see cref="StreamReader"/> using a background thread while providing them to a foreground thread on demand.
/// </summary>
/// <remarks>Useful for processing <see cref="Process.StandardOutput"/> and <see cref="Process.StandardError"/> without risking deadlocks.</remarks>
public class StreamConsumer
{
#if NET9_0_OR_GREATER
    private readonly Lock _lock = new();
#else
    private readonly object _lock = new();
#endif

    private readonly Queue<string> _queue = [];
    private readonly StreamReader _reader;
    private readonly Thread _thread;
    private Exception? _error;

    /// <summary>
    /// Starts reading from the stream in a background thread.
    /// </summary>
    /// <param name="reader">The stream to read from.</param>
    public StreamConsumer(StreamReader reader)
    {
        _reader = reader ?? throw new ArgumentNullException(nameof(reader));
        _thread = ThreadUtils.StartBackground(ThreadStart, name: "StreamConsumer");
    }

    [SuppressMessage("Microsoft.Design", "CA1031:DoNotCatchGeneralExceptionTypes", Justification = "Exceptions are rethrown by WaitForEnd().")]
    private void ThreadStart()
    {
        try
        {
            while (_reader.ReadLine() is {} line)
            {
                lock (_lock)
                    _queue.Enqueue(line);
            }
        }
        catch (Exception ex)
        {
            _error = ex;
            Drain();
        }
    }

    /// <summary>
    /// Discards any remaining data, so that a process writing to the stream does not block forever (e.g., after a decoding error).
    /// </summary>
    [SuppressMessage("Microsoft.Design", "CA1031:DoNotCatchGeneralExceptionTypes", Justification = "The original exception is more relevant.")]
    private void Drain()
    {
        try
        {
            _reader.BaseStream.CopyTo(Stream.Null);
        }
        catch (Exception)
        {}
    }

    /// <summary>
    /// Returns the next pending line; <c>null</c> if there are no pending lines.
    /// </summary>
    /// <remarks>Does not report errors that occurred while reading from the stream. Use <see cref="WaitForEnd"/> to detect these.</remarks>
    public string? ReadLine()
    {
        lock (_lock)
            return (_queue.Count == 0) ? null : _queue.Dequeue();
    }

    /// <summary>
    /// Waits for <see cref="StreamReader.EndOfStream"/>.
    /// </summary>
    /// <remarks>Rethrows any exception that occurred while reading from the stream. Lines that were read before that remain available.</remarks>
    /// <exception cref="IOException">There was a problem reading from the stream.</exception>
    public void WaitForEnd()
    {
        _thread.Join();
        _error?.Rethrow();
    }

    /// <summary>
    /// Returns all buffered lines that have not been read yet.
    /// </summary>
    public override string ToString()
    {
        lock (_lock)
            return StringUtils.Join(Environment.NewLine, _queue);
    }
}
