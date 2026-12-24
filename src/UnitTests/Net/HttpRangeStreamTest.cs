// Copyright Bastian Eicher
// Licensed under the MIT License

using System.IO.Compression;
using System.Net;
using System.Net.Http.Headers;
using System.Text;
using NanoByte.Common.Streams;

namespace NanoByte.Common.Net;

/// <summary>
/// Contains test methods for <see cref="HttpRangeStream"/>.
/// </summary>
public class HttpRangeStreamTest : IDisposable
{
    private const int KiB = 1024, MiB = 1024 * 1024;

    private static readonly byte[] _data = GetRandomData(10 * MiB);

    private static byte[] GetRandomData(int length)
    {
        byte[] data = new byte[length];
        new Random(42).NextBytes(data);
        return data;
    }

    private readonly MicroServer _server = new("file", _data.ToStream());

    public void Dispose() => _server.Dispose();

    private HttpRangeStream GetStream() => new(_server.FileUri, _data.Length, cancellationToken: TestContext.Current.CancellationToken);

    private static void AssertRead(Stream stream, int offset, int count)
    {
        stream.Position = offset;
        stream.Read(count).AsSpan().SequenceEqual(_data.AsSpan(offset, count))
              .Should().BeTrue(because: $"should provide correct data for {offset}+{count}");
    }

    [Fact]
    public void NoRequestsBeforeRead()
    {
        using var stream = GetStream();
        stream.Prefetch([(0, 100)]);
        stream.Length.Should().Be(_data.Length);
        _server.RequestCount.Should().Be(0);
    }

    [Fact]
    public void ReadsEntireFile()
    {
        using var stream = GetStream();
        stream.Prefetch([(0, _data.Length)]).Should().Be(_data.Length);
        AssertRead(stream, 0, _data.Length);
        stream.Read(new byte[1], 0, 1).Should().Be(0, because: "end of file");
        _server.RequestCount.Should().Be(1);
        stream.BytesDownloaded.Should().Be(_data.Length);
    }

    [Fact]
    public void MergesNearbyRanges()
    {
        using var stream = GetStream();
        stream.Prefetch([(5000, 100), (0, 100), (1100, 100), (50, 100)], maxGap: 1000).Should().Be(1200 + 100);
        AssertRead(stream, 0, 150);
        AssertRead(stream, 1100, 100);
        AssertRead(stream, 5000, 100);
        AssertRead(stream, 20, 10);
        _server.RequestCount.Should().Be(2);
        _server.BytesServed.Should().Be(1300);
        stream.BytesDownloaded.Should().Be(1300);
    }

    [Fact]
    public void StreamsLargeRanges()
    {
        using var stream = GetStream();
        stream.Prefetch([(100, 9 * MiB)]);
        AssertRead(stream, 100, 10);
        AssertRead(stream, 200, 1000);
        AssertRead(stream, 5 * MiB, 1000);
        AssertRead(stream, 100 + 9 * MiB - 10, 10);
        _server.RequestCount.Should().Be(1, because: "skipping ahead should not cause additional requests");
    }

    [Fact]
    public void GoesBackwardsInLargeRanges()
    {
        using var stream = GetStream();
        stream.Prefetch([(0, 9 * MiB)]);
        AssertRead(stream, 1000, 1000);
        AssertRead(stream, 0, 1000);
        _server.RequestCount.Should().Be(2);
    }

    [Fact]
    public void ReadsWithoutPrefetch()
    {
        using var stream = GetStream();
        for (int i = 1; i <= 100; i++) AssertRead(stream, _data.Length - i, 1);
        _server.RequestCount.Should().Be(1, because: "small reads should be combined");
        _server.BytesServed.Should().Be(64 * KiB);
    }

    [Fact]
    public void ReadsAcrossRangeBoundaries()
    {
        using var stream = GetStream();
        stream.Prefetch([(100 * KiB, 100), (150 * KiB, 5 * MiB)], maxGap: 0);
        AssertRead(stream, 50 * KiB, 7 * MiB);
        stream.BytesDownloaded.Should().BeLessThan(7 * MiB + 2 * 64 * KiB, because: "ranges should not be downloaded multiple times");
    }

    [Fact]
    public void PrefetchExcludesBuffered()
    {
        using var stream = GetStream();
        stream.Prefetch([(_data.Length - 1000, 1000)]);
        AssertRead(stream, _data.Length - 1000, 1000);

        stream.Prefetch([(_data.Length - 1500, 1000), (_data.Length - 100, 100)]).Should().Be(500);
        AssertRead(stream, _data.Length - 1500, 1500);
        _server.BytesServed.Should().Be(1500);
    }

    [Theory, InlineData(0, 1, 2), InlineData(2, 1, 0), InlineData(1, 0, 2), InlineData(1, 2, 0)]
    public void PrefetchExcludesAdjacentBuffers(params int[] order)
    {
        using var stream = GetStream();
        foreach (int i in order)
        {
            stream.Prefetch([(1000 + i * 100, 100)]);
            AssertRead(stream, 1000 + i * 100, 100);
        }

        stream.Prefetch([(1000, 400)]).Should().Be(100, because: "start is in memory");
        stream.Prefetch([(900, 400)]).Should().Be(100, because: "end is in memory");
        stream.Prefetch([(1000, 300)]).Should().Be(0, because: "everything is in memory");
    }

    [Fact]
    public void EvictsOldBuffers()
    {
        using var stream = GetStream();
        for (int round = 0; round < 3; round++)
        {
            for (int i = 0; i < 10; i++)
            {
                stream.Prefetch([(i * MiB, 1 * MiB)]);
                AssertRead(stream, i * MiB, 1 * MiB);
            }
        }
        _server.RequestCount.Should().Be(10, because: "10 MiB fit in memory");

        byte[] largeData = GetRandomData(40 * MiB);
        using var largeServer = new MicroServer("file", largeData.ToStream());
        using var largeStream = new HttpRangeStream(largeServer.FileUri, largeData.Length);
        foreach (int i in (int[])[0, 1, 2, 3, 4, 5, 6, 7, 8, 9, 0])
        {
            largeStream.Prefetch([(i * 4 * MiB, 4 * MiB)]);
            largeStream.Position = i * 4 * MiB;
            largeStream.Read(4 * MiB).AsSpan().SequenceEqual(largeData.AsSpan(i * 4 * MiB, 4 * MiB)).Should().BeTrue();
        }
        largeServer.RequestCount.Should().Be(11, because: "the first range should have been evicted from memory");
    }

    [Fact]
    public void NewPlanReplacesOpenResponse()
    {
        using var stream = GetStream();
        stream.Prefetch([(0, _data.Length)]);
        AssertRead(stream, 0, 10);

        stream.Prefetch([(9 * MiB, 1000)]).Should().Be(1000);
        AssertRead(stream, 9 * MiB, 1000);
        stream.BytesDownloaded.Should().Be(10 + 1000, because: "should not skip through the old response");
    }

    [Fact]
    public void SamePlanKeepsOpenResponse()
    {
        using var stream = GetStream();
        stream.Prefetch([(0, _data.Length)]);
        AssertRead(stream, 0, 10);
        stream.Prefetch([(10, _data.Length - 10)]);
        AssertRead(stream, 10, 1000);
        _server.RequestCount.Should().Be(1);
    }

    [Fact]
    public void EvictedPlannedRangeUsesSingleRequest()
    {
        byte[] data = GetRandomData(30 * MiB);
        using var server = new MicroServer("file", data.ToStream());
        using var stream = new HttpRangeStream(server.FileUri, data.Length);

        void Read(int offset)
        {
            stream.Position = offset;
            stream.Read(4 * MiB).AsSpan().SequenceEqual(data.AsSpan(offset, 4 * MiB)).Should().BeTrue();
        }

        int[] offsets = [0, 5 * MiB, 10 * MiB, 15 * MiB, 20 * MiB];
        stream.Prefetch([(0, 4 * MiB)]);
        Read(0);
        stream.Prefetch(offsets.Select(x => ((long)x, 4L * MiB))).Should().Be(16 * MiB);
        foreach (int offset in offsets.Skip(1)) Read(offset);
        Read(0);
        server.RequestCount.Should().Be(6);
    }

    [Fact]
    public void RejectsInvalidRanges()
    {
        using var stream = GetStream();
        stream.Invoking(x => x.Prefetch([(-1, 1)])).Should().Throw<ArgumentOutOfRangeException>();
        stream.Invoking(x => x.Prefetch([(0, -1)])).Should().Throw<ArgumentOutOfRangeException>();
        stream.Invoking(x => x.Prefetch([(_data.Length, 1)])).Should().Throw<ArgumentOutOfRangeException>();
        stream.Invoking(x => x.Prefetch([(long.MaxValue, long.MaxValue)])).Should().Throw<ArgumentOutOfRangeException>();
        stream.Prefetch([(_data.Length, 0)]).Should().Be(0);
    }

    [Fact]
    public void ZipArchive()
    {
        byte[] zipData = BuildZip();
        using var server = new MicroServer("file.zip", zipData.ToStream());

        using var stream = new HttpRangeStream(server.FileUri, zipData.Length);
        using var archive = new ZipArchive(stream);
        using (var entryStream = archive.GetEntry("5")!.Open())
            entryStream.ReadAll().Should().Equal(GetRandomData(200 * KiB + 5));

        server.RequestCount.Should().BeLessThan(7);
        server.BytesServed.Should().BeLessThan(500 * KiB);

        static byte[] BuildZip()
        {
            using var memory = new MemoryStream();
            using (var archive = new ZipArchive(memory, ZipArchiveMode.Create, leaveOpen: true))
            {
                for (int i = 0; i < 10; i++)
                {
                    using var entryStream = archive.CreateEntry(i.ToString()).Open();
                    entryStream.Write(GetRandomData(200 * KiB + i));
                }
            }
            return memory.ToArray();
        }
    }

    [Fact]
    public void RangesNotSupported()
    {
        _server.IgnoreRanges = true;
        AssertFails();
    }

    [Fact]
    public void FileMissing()
    {
        using var stream = new HttpRangeStream(new(_server.ServerUri, "wrong"), _data.Length);
        stream.Invoking(x => x.ReadByte()).Should().Throw<WebException>();
    }

    [Theory, InlineData(-1), InlineData(1)]
    public void IncorrectSize(int difference)
    {
        using var stream = new HttpRangeStream(_server.FileUri, _data.Length + difference);
        stream.Invoking(x => x.ReadByte()).Should().Throw<WebException>();
    }

    [Fact]
    public void ETagUnchanged()
    {
        _server.ETag = "\"1\"";
        using var stream = GetStream();
        AssertRead(stream, 0, 10);
        AssertRead(stream, MiB, 10);
        _server.RequestCount.Should().Be(2);
    }

    [Fact]
    public void ETagChanged()
    {
        _server.ETag = "\"1\"";
        using var stream = GetStream();
        AssertRead(stream, 0, 10);
        _server.ETag = "\"2\"";
        AssertRead(stream, 20, 10); // Already in memory
        stream.Position = MiB;
        stream.Invoking(x => x.ReadByte()).Should().Throw<WebException>();
    }

    [Fact]
    public void Canceled()
    {
        using var cts = new CancellationTokenSource();
        using var stream = new HttpRangeStream(_server.FileUri, _data.Length, cancellationToken: cts.Token);
        stream.Prefetch([(0, _data.Length)]);
        AssertRead(stream, 0, 10);
        cts.Cancel();
        stream.Invoking(x => x.ReadByte()).Should().Throw<OperationCanceledException>();
    }

    private void AssertFails()
    {
        using var stream = GetStream();
        stream.Invoking(x => x.ReadByte()).Should().Throw<WebException>();
    }

    #region Custom servers
    private sealed class CustomServer : HttpServer
    {
        private readonly Action<HttpListenerContext> _handler;
        public Uri Uri => new($"http://localhost:{Port}/file");

        public CustomServer(Action<HttpListenerContext> handler) : base(localOnly: true)
        {
            _handler = handler;
            StartHandlingRequests();
        }

        protected override void HandleRequest(HttpListenerContext context) => _handler(context);
    }

    private static void SendRange(HttpListenerContext context, Action<HttpListenerResponse>? configure = null, int offset = 0)
    {
        var range = RangeHeaderValue.Parse(context.Request.Headers["Range"]!).Ranges.Single();
        int from = (int)range.From!.Value + offset, length = (int)(range.To!.Value - range.From.Value) + 1;
        context.Response.StatusCode = (int)HttpStatusCode.PartialContent;
        context.Response.AddHeader("Content-Range", $"bytes {from}-{from + length - 1}/{_data.Length}");
        context.Response.ContentLength64 = length;
        configure?.Invoke(context.Response);
        context.Response.OutputStream.Write(_data, from, length);
    }

    private static HttpRangeStream GetStream(CustomServer server, ICredentialProvider? credentialProvider = null)
        => new(server.Uri, _data.Length, credentialProvider, TestContext.Current.CancellationToken);

    [Fact]
    public void WrongRange()
    {
        using var server = new CustomServer(context => SendRange(context, offset: 1));
        using var stream = GetStream(server);
        stream.Invoking(x => x.ReadByte()).Should().Throw<WebException>();
    }

    [Fact]
    public void CompressedRange()
    {
        using var server = new CustomServer(context =>
        {
            context.Request.Headers["Accept-Encoding"].Should().Be("identity");
            SendRange(context, response => response.AddHeader("Content-Encoding", "gzip"));
        });
        using var stream = GetStream(server);
        stream.Invoking(x => x.ReadByte()).Should().Throw<WebException>();
    }

    [Fact]
    public void IdentityEncoding()
    {
        using var server = new CustomServer(context => SendRange(context, response => response.AddHeader("Content-Encoding", "identity")));
        using var stream = GetStream(server);
        AssertRead(stream, 0, 10);
    }

    [Fact]
    public void MirrorsWithDifferentETags()
    {
        bool offline = false;
        using var mirror1 = new CustomServer(context =>
        {
            if (Volatile.Read(ref offline)) context.Response.StatusCode = (int)HttpStatusCode.ServiceUnavailable;
            else SendRange(context, response => response.AddHeader("ETag", "\"1\""));
        });
        _server.ETag = "\"2\"";
        using var redirector = new CustomServer(context =>
            context.Response.Redirect((Volatile.Read(ref offline) ? _server.FileUri : mirror1.Uri).AbsoluteUri));

        using var stream = GetStream(redirector);
        AssertRead(stream, 0, 10);
        Volatile.Write(ref offline, true);
        AssertRead(stream, MiB, 10);
        AssertRead(stream, 2 * MiB, 10);
    }

    [Fact]
    public void SourceAndMirrorWithDifferentETags()
    {
        _server.ETag = "\"2\"";
        int requests = 0;
        using var source = new CustomServer(context =>
        {
            if (Interlocked.Increment(ref requests) == 1) SendRange(context, response => response.AddHeader("ETag", "\"1\""));
            else context.Response.Redirect(_server.FileUri.AbsoluteUri);
        });

        using var stream = GetStream(source);
        AssertRead(stream, 0, 10);
        AssertRead(stream, MiB, 10);
    }

    [Fact]
    public void ETagChangedOnMirror()
    {
        int mirrorRequests = 0, redirects = 0;
        using var mirror = new CustomServer(context => SendRange(context,
            response => response.AddHeader("ETag", $"\"{Interlocked.Increment(ref mirrorRequests)}\"")));
        using var redirector = new CustomServer(context =>
            context.Response.Redirect((Interlocked.Increment(ref redirects) == 1 ? mirror.Uri : _server.FileUri).AbsoluteUri));

        using var stream = GetStream(redirector);
        AssertRead(stream, 0, 10);
        stream.Position = MiB;
        stream.Invoking(x => x.ReadByte()).Should().Throw<WebException>(because: "must not mix different versions of the file");
    }

    [Fact]
    public async Task CanceledWhileStalled()
    {
        using var release = new ManualResetEventSlim();
        using var server = new CustomServer(context =>
        {
            context.Response.StatusCode = (int)HttpStatusCode.PartialContent;
            context.Response.AddHeader("Content-Range", $"bytes 0-{_data.Length - 1}/{_data.Length}");
            context.Response.ContentLength64 = _data.Length;
            context.Response.OutputStream.Write(_data, 0, 10);
            context.Response.OutputStream.Flush();
            release.Wait(TimeSpan.FromSeconds(30));
        });
        using var cts = new CancellationTokenSource();
        var read = Task.Run(() =>
        {
            using var stream = new HttpRangeStream(server.Uri, _data.Length, cancellationToken: cts.Token);
            stream.Prefetch([(0, _data.Length)]);
            AssertRead(stream, 0, 10);
            cts.CancelAfter(200);
            stream.Invoking(x => x.ReadByte()).Should().Throw<OperationCanceledException>();
        }, TestContext.Current.CancellationToken);

        try
        {
            (await Task.WhenAny(read, Task.Delay(TimeSpan.FromSeconds(10), TestContext.Current.CancellationToken)))
               .Should().BeSameAs(read, because: "cancellation should interrupt the read");
            await read;
        }
        finally
        {
            release.Set();
        }
    }

    [Theory, InlineData(true), InlineData(false)]
    public void CredentialsReportedOnce(bool partialRead)
    {
        using var server = new CustomServer(context =>
        {
            if (context.Request.Headers["Authorization"] != null) SendRange(context);
            else
            {
                context.Response.AddHeader("WWW-Authenticate", "Basic realm=\"test\"");
                context.Response.StatusCode = (int)HttpStatusCode.Unauthorized;
            }
        });
        var provider = new Mock<ICredentialProvider>();
        var feedback = provider.As<ICredentialFeedback>();
        provider.Setup(x => x.GetCredential(server.Uri, false)).Returns(new NetworkCredential("user", "correct"));

        using (var stream = GetStream(server, provider.Object))
        {
            if (partialRead) stream.Prefetch([(0, _data.Length)]);
            AssertRead(stream, 0, 10);
            if (!partialRead) AssertRead(stream, MiB, 10);
        }
        feedback.Verify(x => x.Accepted(server.Uri, It.IsAny<NetworkCredential>()), Times.Once);
    }

#if NETFRAMEWORK
    [Fact]
    public void RaisesConnectionLimit()
    {
        // Loopback addresses are not limited by default
        ServicePointManager.FindServicePoint(_server.FileUri).ConnectionLimit = 2;

        var streams = Enumerable.Range(0, 3).Select(_ => GetStream()).ToList();
        try
        {
            foreach (var stream in streams)
            {
                stream.Prefetch([(0, _data.Length)]);
                AssertRead(stream, 0, 10);
            }
        }
        finally
        {
            foreach (var stream in streams) stream.Dispose();
        }
    }
#endif

    [Fact]
    public void ETagChangedOnEveryRequest()
    {
        int counter = 0;
        using var server = new CustomServer(context => SendRange(context,
            response => response.AddHeader("ETag", $"\"{Interlocked.Increment(ref counter)}\"")));
        using var stream = GetStream(server);
        AssertRead(stream, 0, 10);
        stream.Position = MiB;
        stream.Invoking(x => x.ReadByte()).Should().Throw<WebException>();
    }

    [Theory, InlineData(MiB), InlineData(9 * MiB)]
    public void ConnectionLost(int length)
    {
        using var server = new CustomServer(context =>
        {
            context.Response.StatusCode = (int)HttpStatusCode.PartialContent;
            context.Response.AddHeader("Content-Range", $"bytes 0-{length - 1}/{_data.Length}");
            context.Response.ContentLength64 = length;
            context.Response.OutputStream.Write(_data, 0, length / 2);
            context.Response.OutputStream.Flush();
            context.Response.Abort();
        });
        using var stream = GetStream(server);
        stream.Prefetch([(0, length)]);
        stream.Invoking(x => x.Read(length)).Should().Throw<WebException>(because: "network errors must be distinguishable from disk errors");
    }

    [Fact]
    public void ReusesRedirectTarget()
    {
        int redirects = 0;
        using var redirector = new CustomServer(context =>
        {
            Interlocked.Increment(ref redirects);
            context.Response.Redirect(_server.FileUri.AbsoluteUri);
        });
        using var stream = GetStream(redirector);
        AssertRead(stream, 0, 10);
        AssertRead(stream, MiB, 10);
        AssertRead(stream, 2 * MiB, 10);
        redirects.Should().Be(1);
        _server.RequestCount.Should().Be(3);
    }

    [Fact]
    public void RedirectTargetExpired()
    {
        int redirects = 0, requests = 0;
        using var target = new CustomServer(context =>
        {
            if (Interlocked.Increment(ref requests) == 2) context.Response.StatusCode = (int)HttpStatusCode.Forbidden;
            else SendRange(context);
        });
        using var redirector = new CustomServer(context =>
        {
            Interlocked.Increment(ref redirects);
            context.Response.Redirect(target.Uri.AbsoluteUri);
        });
        using var stream = GetStream(redirector);
        AssertRead(stream, 0, 10);
        AssertRead(stream, MiB, 10);
        redirects.Should().Be(2);
        requests.Should().Be(3);
    }

    [Fact]
    public void CredentialsNotSentToRedirectTarget()
    {
        string expectedAuth = "Basic " + Convert.ToBase64String(Encoding.UTF8.GetBytes("user:correct"));

        int leaks = 0;
        using var target = new CustomServer(context =>
        {
            if (context.Request.Headers["Authorization"] != null) Interlocked.Increment(ref leaks);
            SendRange(context);
        });
        using var redirector = new CustomServer(context =>
        {
            if (context.Request.Headers["Authorization"] == expectedAuth) context.Response.Redirect(target.Uri.AbsoluteUri);
            else
            {
                context.Response.AddHeader("WWW-Authenticate", "Basic realm=\"test\"");
                context.Response.StatusCode = (int)HttpStatusCode.Unauthorized;
            }
        });

        var provider = new Mock<ICredentialProvider>();
        var feedback = provider.As<ICredentialFeedback>();
        provider.Setup(x => x.GetCredential(redirector.Uri, false)).Returns(new NetworkCredential("user", "wrong"));
        provider.Setup(x => x.GetCredential(redirector.Uri, true)).Returns(new NetworkCredential("user", "correct"));

        using var stream = GetStream(redirector, provider.Object);
        AssertRead(stream, 0, 10);
        AssertRead(stream, MiB, 10);
        leaks.Should().Be(0);
        feedback.Verify(x => x.Accepted(redirector.Uri, It.Is<NetworkCredential>(y => y.Password == "correct")), Times.Once);
        feedback.Verify(x => x.Accepted(It.IsAny<Uri>(), It.IsAny<NetworkCredential>()), Times.Once);
    }

    [Fact]
    public void RedirectTargetRequiresCredentials()
    {
        string expectedAuth = "Basic " + Convert.ToBase64String(Encoding.UTF8.GetBytes("user:correct"));

        int leaks = 0, redirects = 0;
        using var target = new CustomServer(context =>
        {
            if (context.Request.Headers["Authorization"] == expectedAuth) SendRange(context);
            else
            {
                context.Response.AddHeader("WWW-Authenticate", "Basic realm=\"test\"");
                context.Response.StatusCode = (int)HttpStatusCode.Unauthorized;
            }
        });
        using var redirector = new CustomServer(context =>
        {
            if (context.Request.Headers["Authorization"] != null) Interlocked.Increment(ref leaks);
            Interlocked.Increment(ref redirects);
            context.Response.Redirect(target.Uri.AbsoluteUri);
        });

        var provider = new Mock<ICredentialProvider>();
        provider.Setup(x => x.GetCredential(target.Uri, false)).Returns(new NetworkCredential("user", "correct"));

        using var stream = GetStream(redirector, provider.Object);
        AssertRead(stream, 0, 10);
        AssertRead(stream, MiB, 10);
        leaks.Should().Be(0);
        redirects.Should().Be(1, because: "credentials should be reused for the redirect target");
        provider.Verify(x => x.GetCredential(It.IsAny<Uri>(), It.IsAny<bool>()), Times.Once);
    }
    #endregion
}
