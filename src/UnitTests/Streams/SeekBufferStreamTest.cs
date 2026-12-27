// Copyright Bastian Eicher
// Licensed under the MIT License

namespace NanoByte.Common.Streams;

/// <summary>
/// Contains test methods for <see cref="SeekBufferStream"/>.
/// </summary>
public class SeekBufferStreamTest
{
    private static readonly byte[] _data = [1, 2, 3, 4, 5];

    [Fact]
    public void SeekBackwards()
    {
        using var stream = new SeekBufferStream(new MemoryStream(_data));

        stream.Read(4).Should().Equal(1, 2, 3, 4);
        stream.Seek(-2, SeekOrigin.Current);
        stream.Read(2).Should().Equal(3, 4);
    }

    [Fact]
    public void SeekForwardsAndBackwards()
    {
        using var stream = new SeekBufferStream(new MemoryStream(_data));

        stream.Seek(2, SeekOrigin.Current);
        stream.Read(2).Should().Equal(3, 4);
        stream.Seek(0, SeekOrigin.Begin);
        stream.Read(2).Should().Equal(1, 2);
    }

    [Fact]
    public void SmallBuffer()
    {
        using var stream = new SeekBufferStream(new MemoryStream(_data), bufferSize: 2);

        stream.Read(4).Should().Equal(1, 2, 3, 4);
        stream.Seek(-2, SeekOrigin.Current);
        stream.Read(2).Should().Equal(3, 4);
    }

    [Fact]
    public void CannotSeekBackwardsTooFar()
    {
        using var stream = new SeekBufferStream(new MemoryStream(_data), bufferSize: 2);

        stream.Read(4);
        stream.Seek(-4, SeekOrigin.Current);
        stream.Invoking(x => x.Read(2))
              .Should().Throw<IOException>();
    }

    [Fact]
    public void CanSeekForwardsBeyondBuffer()
    {
        using var stream = new SeekBufferStream(new MemoryStream(_data), bufferSize: 2);

        stream.Seek(3, SeekOrigin.Current);
        stream.Read(2).Should().Equal(4, 5);
    }

    [Fact]
    public void CanSeekForwardsWithZeroBuffer()
    {
        using var stream = new SeekBufferStream(new MemoryStream(_data), bufferSize: 0);

        stream.Seek(3, SeekOrigin.Current);
        stream.Read(2).Should().Equal(4, 5);
    }

    [Theory]
    [InlineData(3000000000L)] // Overflows int to a negative value
    [InlineData(4294967296L)] // Overflows int to zero
    [InlineData(4294967304L)] // Overflows int to a small positive value
    public void CanSeekForwardsMoreThan2GiB(long position)
    {
        using var stream = new SeekBufferStream(new PositionStream(), bufferSize: 0);

        stream.Position = position;
        BitConverter.ToInt64(stream.Read(sizeof(long)), 0).Should().Be(position);
        stream.Position.Should().Be(position + sizeof(long));
    }

    [Fact]
    public void CanSeekBackwardsAfterSeekingForwards()
    {
        byte[] data = [..Enumerable.Range(0, 200_000).Select(x => (byte)(x % 251))];
        using var stream = new SeekBufferStream(new MemoryStream(data), bufferSize: 1000);

        stream.Position = 190_000;
        stream.Position -= 1000;
        stream.Read(2000).Should().Equal(data.Skip(189_000).Take(2000));
    }

    [Fact]
    public void CannotSeekBeyondEnd()
    {
        using var stream = new SeekBufferStream(new MemoryStream(_data));

        stream.Position = _data.Length + 1;
        stream.Invoking(x => x.Read(1))
              .Should().Throw<IOException>();
    }

    [Fact]
    public void CannotSeekBeforeStart()
    {
        using var stream = new SeekBufferStream(new MemoryStream(_data), bufferSize: 16);
        stream.Read(3).Should().Equal(1, 2, 3);

        stream.Invoking(x => x.Seek(-8, SeekOrigin.Current)).Should().Throw<IOException>();
        stream.Invoking(x => x.Seek(-1, SeekOrigin.Begin)).Should().Throw<IOException>();
        stream.Invoking(x => x.Position = -1).Should().Throw<IOException>();

        stream.Position.Should().Be(3, because: "Failed seeks should not move the position");
        stream.Read(2).Should().Equal(4, 5);
    }

    /// <summary>
    /// An endless non-seekable stream where each read starts with the 64-bit offset it was performed at.
    /// </summary>
    private sealed class PositionStream() : NonSeekableStream(Null)
    {
        private long _position;

        public override bool CanRead => true;

        public override int Read(byte[] buffer, int offset, int count)
        {
            var data = BitConverter.GetBytes(_position);
            Array.Copy(data, 0, buffer, offset, Math.Min(data.Length, count));
            _position += count;
            return count;
        }
    }
}
