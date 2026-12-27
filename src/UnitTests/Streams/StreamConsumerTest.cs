// Copyright Bastian Eicher
// Licensed under the MIT License

using System.Text;

namespace NanoByte.Common.Streams;

public class StreamConsumerTest
{
    [Fact]
    public void ReadsAllLines()
    {
        var consumer = new StreamConsumer(new StreamReader("line1\nline2\nline3".ToStream()));
        consumer.WaitForEnd();

        consumer.ReadLine().Should().Be("line1");
        consumer.ReadLine().Should().Be("line2");
        consumer.ReadLine().Should().Be("line3");
        consumer.ReadLine().Should().BeNull();
    }

    [Fact]
    public void ToStringReturnsBufferedLinesJoined()
    {
        var consumer = new StreamConsumer(new StreamReader("a\nb\nc".ToStream()));
        consumer.WaitForEnd();

        consumer.ToString().Should().Be($"a{Environment.NewLine}b{Environment.NewLine}c");
    }

    [Fact]
    public void ReadLineConsumesQueue()
    {
        var consumer = new StreamConsumer(new StreamReader("only".ToStream()));
        consumer.WaitForEnd();

        consumer.ReadLine().Should().Be("only");
        consumer.ToString().Should().BeEmpty();
    }

    [Fact]
    public void WaitForEndRethrowsReadError()
    {
        var consumer = new StreamConsumer(new StreamReader(new FailingStream("line1\n")));

        consumer.Invoking(x => x.WaitForEnd())
                .Should().Throw<IOException>().WithMessage("connection lost");
        consumer.ReadLine().Should().Be("line1", because: "Lines read before the error should remain available");
        consumer.ReadLine().Should().BeNull();
    }

    [Fact]
    public void KeepsDrainingStreamAfterDecodingError()
    {
        var stream = new MemoryStream([0xFF, (byte)'\n', ..new byte[100_000]]);
        var consumer = new StreamConsumer(new StreamReader(stream, new UTF8Encoding(encoderShouldEmitUTF8Identifier: false, throwOnInvalidBytes: true)));

        consumer.Invoking(x => x.WaitForEnd())
                .Should().Throw<DecoderFallbackException>();
        stream.Position.Should().Be(stream.Length, because: "A process writing to the stream would block otherwise");
    }

    /// <summary>
    /// Provides some data and then fails.
    /// </summary>
    private sealed class FailingStream(string data) : DelegatingStream(data.ToStream())
    {
        public override int Read(byte[] buffer, int offset, int count)
        {
            int read = base.Read(buffer, offset, count);
            return read == 0 ? throw new IOException("connection lost") : read;
        }

#if NET
        public override int Read(Span<byte> buffer)
        {
            int read = base.Read(buffer);
            return read == 0 ? throw new IOException("connection lost") : read;
        }
#endif
    }
}
