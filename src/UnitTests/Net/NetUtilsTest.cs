// Copyright Bastian Eicher
// Licensed under the MIT License

using System.Net;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using NanoByte.Common.Streams;

namespace NanoByte.Common.Net;

/// <summary>
/// Contains test methods for <see cref="NetUtils"/>.
/// </summary>
public class NetUtilsTest
{
    [Fact]
    public void TestConfigureTls() => NetUtils.ConfigureTls();

    [Theory]
    [InlineData("localhost,.corp.example, example.com", "http://localhost:1234/", true)]
    [InlineData("localhost,.corp.example, example.com", "https://a.corp.example/x?y", true)]
    [InlineData("localhost,.corp.example, example.com", "https://example.com/", true)]
    [InlineData("localhost,.corp.example, example.com", "https://sub.example.com:444/", true)]
    [InlineData("localhost,.corp.example, example.com", "https://notexample.com/", false)]
    [InlineData("localhost,.corp.example, example.com", "https://example.com.other.org/", false)]
    [InlineData("localhost,.corp.example, example.com", "http://other.org/example.com", false)]
    [InlineData("*", "https://example.com/", true)]
    [InlineData("*.example.com", "https://sub.example.com/", true)]
    [InlineData(null, "https://example.com/", false)]
    public void TestApplyProxy(string? noProxy, string uri, bool bypassed)
    {
        var previousProxy = WebRequest.DefaultWebProxy;
        string? previousHttpProxy = Environment.GetEnvironmentVariable("http_proxy");
        string? previousNoProxy = Environment.GetEnvironmentVariable("no_proxy");
#if NET
        var previousClientProxy = System.Net.Http.HttpClient.DefaultProxy;
#endif

        try
        {
            Environment.SetEnvironmentVariable("http_proxy", "myproxy:8080");
            Environment.SetEnvironmentVariable("no_proxy", noProxy);
            NetUtils.ApplyProxy();

#if NET
            var proxy = System.Net.Http.HttpClient.DefaultProxy;
#else
            var proxy = WebRequest.DefaultWebProxy!;
#endif
            proxy.IsBypassed(new(uri)).Should().Be(bypassed);
            if (!bypassed) proxy.GetProxy(new(uri)).Should().Be(new Uri("http://myproxy:8080/"));
        }
        finally
        {
            Environment.SetEnvironmentVariable("http_proxy", previousHttpProxy);
            Environment.SetEnvironmentVariable("no_proxy", previousNoProxy);
            WebRequest.DefaultWebProxy = previousProxy;
#if NET
            System.Net.Http.HttpClient.DefaultProxy = previousClientProxy;
#endif
        }
    }

    private static string Download(Uri uri)
    {
        string? result = null;
        new DownloadFile(uri, stream => result = stream.ReadToString()).Run(TestContext.Current.CancellationToken);
        return result!;
    }

    private static X509Certificate2 CreateCertificate(string hostName)
    {
        using var key = RSA.Create();
        key.KeySize = 2048;
        var request = new CertificateRequest($"CN={hostName}", key, HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1);
        var alternativeName = new SubjectAlternativeNameBuilder();
        alternativeName.AddDnsName(hostName);
        request.CertificateExtensions.Add(alternativeName.Build());

        using var certificate = request.CreateSelfSigned(DateTimeOffset.UtcNow.AddDays(-1), DateTimeOffset.UtcNow.AddDays(1));
        var pfx = certificate.Export(X509ContentType.Pfx); // SslStream does not support ephemeral keys on Windows
#if NET
        return X509CertificateLoader.LoadPkcs12(pfx, password: null);
#else
        return new(pfx);
#endif
    }

    [Fact]
    public void TestTrustCertificates()
    {
        using var certificate = CreateCertificate("localhost");
        using var otherCertificate = CreateCertificate("localhost");
        using var mismatchedCertificate = CreateCertificate("other.invalid");
        using var server = StartTlsServer(certificate);
        using var otherServer = StartTlsServer(otherCertificate);
        using var mismatchedServer = StartTlsServer(mismatchedCertificate);

        try
        {
            ShouldBeRejected(server);

            NetUtils.TrustCertificates("dummy", certificate.GetPublicKeyString(), mismatchedCertificate.GetPublicKeyString());
            Download(GetUri(server)).Should().Be("abc");
            ShouldBeRejected(otherServer, because: "the public key is not listed");
            ShouldBeRejected(mismatchedServer, because: "name mismatches must not be accepted even for listed public keys");

            NetUtils.TrustCertificates();
            ShouldBeRejected(server, because: "calls are not cumulative");
        }
        finally
        {
            NetUtils.TrustCertificates(); // Reset
        }

        static RawHttpServer StartTlsServer(X509Certificate2 certificate)
            => new(_ => RawHttpServer.Response("200 OK", "abc"), certificate);

        static Uri GetUri(RawHttpServer server)
            => new($"https://localhost:{server.Port}/");

        static void ShouldBeRejected(RawHttpServer server, string because = "")
        {
            FluentActions.Invoking(() => Download(GetUri(server))).Should().Throw<WebException>(because);
            server.Requests.Count.Should().BeLessThanOrEqualTo(1);
        }
    }
}