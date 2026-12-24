// Copyright Bastian Eicher
// Licensed under the MIT License

using System.Net;
using NanoByte.Common.Streams;
using NanoByte.Common.Threading;

namespace NanoByte.Common.Net;

public class MicroServerTest
{
    [Fact(Skip = "Slow")]
    public void Stress()
    {
        const string content = "abc";

        StressTest.Run(() =>
        {
            using var server = new MicroServer("file", content.ToStream());
            // ReSharper disable once ShortLivedHttpClient
            using var client = new HttpClient();
            using var response = client.Send(new(HttpMethod.Get, server.FileUri), TestContext.Current.CancellationToken);
            response.EnsureSuccessStatusCode();
            response.Content.ReadAsStream(TestContext.Current.CancellationToken).ReadToString().Should().Be(content);
        });
    }

    [Theory]
    [InlineData("bytes=2-4", HttpStatusCode.PartialContent, "cde", "bytes 2-4/10")]
    [InlineData("bytes=7-", HttpStatusCode.PartialContent, "hij", "bytes 7-9/10")]
    [InlineData("bytes=7-100", HttpStatusCode.PartialContent, "hij", "bytes 7-9/10")]
    [InlineData("bytes=-2", HttpStatusCode.PartialContent, "ij", "bytes 8-9/10")]
    [InlineData("bytes=-100", HttpStatusCode.PartialContent, "abcdefghij", "bytes 0-9/10")]
    [InlineData("bytes=10-", HttpStatusCode.RequestedRangeNotSatisfiable, "", "bytes */10")]
    [InlineData("bytes=0-1,4-5", HttpStatusCode.OK, "abcdefghij", null)]
    public void Range(string range, HttpStatusCode statusCode, string content, string? contentRange)
    {
        using var server = new MicroServer("file", "abcdefghij".ToStream());
        AssertResponse(server, new() {{"Range", range}}, statusCode, content, contentRange);
        server.RequestCount.Should().Be(1);
        server.BytesServed.Should().Be(content.Length);
    }

    [Fact]
    public void ConcurrentFullAndRangeRequests()
    {
        string content = string.Concat(Enumerable.Range(0, 200_000).Select(x => (char)('a' + x % 26)));
        using var server = new MicroServer("file", content.ToStream());
        Parallel.For(0, 40, new ParallelOptions {MaxDegreeOfParallelism = 4}, i =>
        {
            if (i % 2 == 0) AssertResponse(server, [], HttpStatusCode.OK, content, contentRange: null);
            else AssertResponse(server, new() {{"Range", "bytes=2-4"}}, HttpStatusCode.PartialContent, "cde", "bytes 2-4/200000");
        });
    }

    [Fact]
    public void IgnoreRanges()
    {
        using var server = new MicroServer("file", "abcdefghij".ToStream());
        server.IgnoreRanges = true;
        AssertResponse(server, new() {{"Range", "bytes=2-4"}}, HttpStatusCode.OK, "abcdefghij", contentRange: null);
    }

    [Fact]
    public void IfRange()
    {
        using var server = new MicroServer("file", "abcdefghij".ToStream());
        server.ETag = "\"1\"";
        AssertResponse(server, new() {{"Range", "bytes=2-4"}, {"If-Range", "\"1\""}}, HttpStatusCode.PartialContent, "cde", "bytes 2-4/10");
        AssertResponse(server, new() {{"Range", "bytes=2-4"}, {"If-Range", "\"2\""}}, HttpStatusCode.OK, "abcdefghij", contentRange: null);
    }

    private static void AssertResponse(MicroServer server, Dictionary<string, string> headers, HttpStatusCode statusCode, string content, string? contentRange)
    {
        using var client = new HttpClient();
        var request = new HttpRequestMessage(HttpMethod.Get, server.FileUri);
        foreach (var (key, value) in headers) request.Headers.Add(key, value);

        using var response = client.Send(request, TestContext.Current.CancellationToken);
        response.StatusCode.Should().Be(statusCode);
        response.Content.ReadAsStream(TestContext.Current.CancellationToken).ReadToString().Should().Be(content);
        (response.Content.Headers.ContentRange?.ToString()).Should().Be(contentRange);
    }
}
