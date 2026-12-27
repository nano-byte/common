// Copyright Bastian Eicher
// Licensed under the MIT License

using System.IO.Compression;
using System.Net;
using NanoByte.Common.Storage;
using NanoByte.Common.Streams;
using NanoByte.Common.Tasks;

namespace NanoByte.Common.Net;

/// <summary>
/// Contains test methods for <see cref="DownloadFile"/>.
/// </summary>
public class DownloadFileTest : IDisposable
{
    private static MemoryStream GetTestFileStream() => "abc".ToStream();

    private readonly MicroServer _server = new("file", GetTestFileStream());

    public void Dispose()
    {
        _server.Dispose();
    }

    [Fact]
    public void TestRun()
    {
        // Download the file
        ArraySegment<byte> data = default;
        var download = new DownloadFile(_server.FileUri, stream => data = stream.ReadAll());
        download.Run(TestContext.Current.CancellationToken);

        // Ensure the download was successful and the file is identical
        download.State.Should().Be(TaskState.Complete);
        data.Should().Equal(GetTestFileStream().ReadAll());
    }

    [Fact]
    public void TestRunFile()
    {
        using var tempFile = new TemporaryFile("unit-tests");

        // Download the file
        var download = new DownloadFile(_server.FileUri, tempFile);
        download.Run(TestContext.Current.CancellationToken);

        // Ensure the download was successful and the file is identical
        download.State.Should().Be(TaskState.Complete);
        File.ReadAllBytes(tempFile).Should().Equal(GetTestFileStream().ReadAll());
    }

    [Fact]
    public async Task TestCancel()
    {
        // Prepare a very slow download of the file and monitor for a cancellation exception
        _server.Slow = true;
        var download = new DownloadFile(_server.FileUri, stream => stream.ReadAll());
        bool exceptionThrown = false;
        using var cancellationTokenSource = new CancellationTokenSource();
        var downloadTask = Task.Run(() =>
        {
            try
            {
                download.Run(cancellationTokenSource.Token);
            }
            catch (OperationCanceledException)
            {
                exceptionThrown = true;
            }
        }, TestContext.Current.CancellationToken);

        // Start and then cancel the download
        Thread.Sleep(100);
        cancellationTokenSource.Cancel();
        await downloadTask;

        exceptionThrown.Should().BeTrue(because: "Should throw OperationCanceledException");
    }

    [Fact]
    public void TestFileMissing()
    {
        var download = new DownloadFile(new Uri(_server.ServerUri, "wrong"), stream => stream.ReadAll());
        download.Invoking(x => x.Run(TestContext.Current.CancellationToken)).Should().Throw<WebException>();
    }

    [Fact]
    public void TestIncorrectSize()
    {
        var download = new DownloadFile(_server.FileUri, stream => stream.ReadAll(), bytesTotal: 1024);
        download.Invoking(x => x.Run(TestContext.Current.CancellationToken)).Should().Throw<WebException>();
    }

    [Fact]
    public void TestCredentials()
    {
        using var server = new BasicAuthServer("user", "correct");
        var provider = new MockCredentialProvider(new("user", "wrong"), new("user", "correct"));

        var download = new DownloadFile(server.Uri, stream => stream.ReadAll());
        download.Run(TestContext.Current.CancellationToken, provider);

        download.State.Should().Be(TaskState.Complete);
        provider.PreviousIncorrect.Should().Equal(false, true);
        provider.Accepted.Should().ContainSingle().Which.Password.Should().Be("correct");
    }

    [Fact]
    public void TestCredentialsRepeatedlyRejected()
    {
        using var server = new BasicAuthServer("user", "correct");
        var provider = new CallbackCredentialProvider((_, _) => new("user", "wrong"));

        var download = new DownloadFile(server.Uri, stream => stream.ReadAll());
        download.Invoking(x => x.Run(TestContext.Current.CancellationToken, provider)).Should().Throw<WebException>();

        provider.Calls.Count.Should().BeInRange(2, 10);
        provider.Calls.Skip(1).Should().OnlyContain(x => x.PreviousIncorrect);
        provider.Accepted.Should().BeEmpty();
    }

    [Fact]
    public void TestCredentialsManyAttempts()
    {
        using var server = new BasicAuthServer("user", "correct");
        string[] passwords = ["wrong1", "wrong2", "wrong2", "wrong3", "wrong1", "wrong4", "wrong5", "wrong6", "correct"];
        var provider = new CallbackCredentialProvider((_, i) => new("user", passwords[i]));

        var download = new DownloadFile(server.Uri, stream => stream.ReadAll());
        download.Run(TestContext.Current.CancellationToken, provider);

        provider.Calls.Count.Should().Be(passwords.Length, because: "users may need multiple attempts and may repeat a typo");
        provider.Accepted.Should().Equal((server.Uri, "user"));
    }

    [Fact]
    public void TestCredentialsNotAvailable()
    {
        using var server = new BasicAuthServer("user", "correct");
        var provider = new CallbackCredentialProvider((_, _) => null);

        var download = new DownloadFile(server.Uri, stream => stream.ReadAll());
        download.Invoking(x => x.Run(TestContext.Current.CancellationToken, provider)).Should().Throw<WebException>();

        provider.Calls.Should().Equal((server.Uri, false));
    }

    private static string Repeat(int count) => new('x', count);

    private static byte[] GZip(string content)
    {
        using var buffer = new MemoryStream();
        using (var gzip = new GZipStream(buffer, CompressionMode.Compress))
            content.ToStream().CopyTo(gzip);
        return buffer.ToArray();
    }

    private static byte[] GZipResponse(string content)
    {
        var body = GZip(content);
        return [..RawHttpServer.Raw("200 OK", "", "Content-Encoding: gzip", $"Content-Length: {body.Length}"), ..body];
    }

    private static long CountBytes(Stream stream)
    {
        var buffer = new byte[100];
        long count = 0;
        int read;
        while ((read = stream.Read(buffer, 0, buffer.Length)) > 0) count += read;
        return count;
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void TestBytesMaximumWithoutLength(bool compressed)
    {
        using var server = new RawHttpServer(_ => compressed ? GZipResponse(Repeat(100000)) : RawHttpServer.Chunked(Repeat(100000)));

        long received = 0;
        var download = new DownloadFile(server.Uri, stream =>
        {
            var buffer = new byte[100];
            int read;
            while ((read = stream.Read(buffer, 0, buffer.Length)) > 0) received += read;
        }) {BytesMaximum = 1000};
        download.Invoking(x => x.Run(TestContext.Current.CancellationToken)).Should().Throw<WebException>();

        download.State.Should().Be(TaskState.WebError);
        received.Should().BeLessThanOrEqualTo(1000);
    }

    [Theory]
    [InlineData(999)]
    [InlineData(1001)]
    public void TestIncorrectSizeWithoutLength(long bytesTotal)
    {
        using var server = new RawHttpServer(_ => RawHttpServer.Chunked(Repeat(1000)));

        var download = new DownloadFile(server.Uri, stream => CountBytes(stream), bytesTotal);
        download.Invoking(x => x.Run(TestContext.Current.CancellationToken)).Should().Throw<WebException>();
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void TestCorrectSizeWithoutLength(bool compressed)
    {
        using var server = new RawHttpServer(_ => compressed ? GZipResponse(Repeat(1000)) : RawHttpServer.Chunked(Repeat(1000)));

        long received = 0;
        new DownloadFile(server.Uri, stream => received = CountBytes(stream), bytesTotal: 1000) {BytesMaximum = 1000}
           .Run(TestContext.Current.CancellationToken);

        received.Should().Be(1000);
    }

    [Fact]
    public void TestCompressedWithUnknownSize()
    {
        using var server = new RawHttpServer(_ => GZipResponse(Repeat(1000)));

        long received = 0;
        new DownloadFile(server.Uri, stream => received = CountBytes(stream)).Run(TestContext.Current.CancellationToken);

        received.Should().Be(1000);
    }

    [Theory]
    [InlineData(-1)]
    [InlineData(1000)]
    public void TestConnectionDropped(long bytesTotal)
    {
        using var server = new RawHttpServer(_ => RawHttpServer.Raw("200 OK", Repeat(400), "Content-Length: 1000"));

        var download = new DownloadFile(server.Uri, stream => CountBytes(stream), bytesTotal);
        download.Invoking(x => x.Run(TestContext.Current.CancellationToken))
                .Should().Throw<Exception>().Which.Should().Match(x => x is WebException || x is IOException);
        download.State.Should().BeOneOf(TaskState.WebError, TaskState.IOError);
    }

    [Fact]
    public void TestIncorrectSizeAsync()
    {
        using var server = new RawHttpServer(_ => RawHttpServer.Chunked(Repeat(1000)));

        var download = new DownloadFile(server.Uri, stream => stream.CopyToAsync(new MemoryStream()).GetAwaiter().GetResult(), bytesTotal: 10);
        download.Invoking(x => x.Run(TestContext.Current.CancellationToken)).Should().Throw<WebException>();
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void TestCallbackStopsEarly(bool chunked)
    {
        using var server = new RawHttpServer(_ => chunked ? RawHttpServer.Chunked(Repeat(1000)) : RawHttpServer.Response("200 OK", Repeat(1000)));

        var download = new DownloadFile(server.Uri, stream =>
        {
            stream.ReadByte();
            if (!chunked) _ = stream.Read(new byte[1], 0, 0); // Does not indicate the end of the stream. Not supported for chunked responses on .NET Framework.
        }, bytesTotal: 1000);
        download.Run(TestContext.Current.CancellationToken);

        download.State.Should().Be(TaskState.Complete);
    }

    private sealed class MockCredentialProvider(params NetworkCredential[] credentials) : ICredentialProvider, ICredentialFeedback
    {
        private int _index;
        public readonly List<bool> PreviousIncorrect = [];
        public readonly List<NetworkCredential> Accepted = [];

        public NetworkCredential GetCredential(Uri uri, bool previousIncorrect = false)
        {
            PreviousIncorrect.Add(previousIncorrect);
            return credentials[_index++];
        }

        void ICredentialFeedback.Accepted(Uri uri, NetworkCredential credential) => Accepted.Add(credential);
    }

    private sealed class BasicAuthServer : HttpServer
    {
        private readonly string _expectedAuth;

        public Uri Uri => new($"http://localhost:{Port}/file");

        public BasicAuthServer(string userName, string password) : base(localOnly: true)
        {
            _expectedAuth = "Basic " + Convert.ToBase64String(System.Text.Encoding.UTF8.GetBytes($"{userName}:{password}"));
            StartHandlingRequests();
        }

        protected override void HandleRequest(HttpListenerContext context)
        {
            if (context.Request.Headers["Authorization"] == _expectedAuth)
            {
                var content = GetTestFileStream();
                context.Response.ContentLength64 = content.Length;
                content.CopyToEx(context.Response.OutputStream);
            }
            else
            {
                context.Response.AddHeader("WWW-Authenticate", "Basic realm=\"test\"");
                context.Response.StatusCode = (int)HttpStatusCode.Unauthorized;
            }
        }
    }
}
