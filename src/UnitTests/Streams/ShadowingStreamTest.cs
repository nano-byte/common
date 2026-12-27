// Copyright Bastian Eicher
// Licensed under the MIT License

namespace NanoByte.Common.Streams;

/// <summary>
/// Contains test methods for <see cref="ShadowingStream"/>.
/// </summary>
public class ShadowingStreamTest
{
    private readonly MemoryStream _underlyingStream = new([0, 1, 2, 3, 4]);
    private readonly MemoryStream _shadowStream = new();
    private readonly ShadowingStream _stream;

    public ShadowingStreamTest()
    {
        _stream = new(_underlyingStream, _shadowStream);
    }

    [Fact]
    public void TestRead()
    {
        var buffer = new byte[3];
        _ = _stream.Read(buffer, 0, buffer.Length);
        buffer.Should().Equal(0, 1, 2);
        _shadowStream.ReadAll().Should().Equal(0, 1, 2);
    }

#if NET
    [Fact]
    public void TestReadSpan()
    {
        var buffer = new byte[3];
        _stream.ReadExactly(buffer);
        buffer.Should().Equal(0, 1, 2);
        _shadowStream.ReadAll().Should().Equal(0, 1, 2);
    }
#endif

    [Fact]
    public void TestBinaryReader()
    {
        new BinaryReader(_stream).ReadInt32().Should().Be(0x03020100);
        _shadowStream.ReadAll().Should().Equal(0, 1, 2, 3);
    }
}
