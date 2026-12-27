// Copyright Bastian Eicher
// Licensed under the MIT License

#if NET
using System.Net;
using Microsoft.Extensions.Configuration;
using NanoByte.Common.Streams;
using NanoByte.Common.Tasks;

namespace NanoByte.Common.Net;

/// <summary>
/// Contains test methods for <see cref="ConfigurationCredentialProvider"/>.
/// </summary>
public class ConfigurationCredentialProviderTest
{
    private static readonly Uri _uri = new("https://example.com/path");

    private static IConfiguration MockConfiguration(string? userName = null, string? password = null)
    {
        var section = new Mock<IConfigurationSection>();
        section.Setup(x => x["User"]).Returns(userName);
        section.Setup(x => x["Password"]).Returns(password);

        var configuration = new Mock<IConfiguration>();
        configuration.Setup(x => x.GetSection(It.IsAny<string>())).Returns(new Mock<IConfigurationSection>().Object);
        configuration.Setup(x => x.GetSection("https://example.com/path")).Returns(section.Object);
        return configuration.Object;
    }

    [Fact]
    public void ReturnsConfiguredCredential()
    {
        var credential = new ConfigurationCredentialProvider(MockConfiguration("user", "password")).GetCredential(_uri)!;
        credential.UserName.Should().Be("user");
        credential.Password.Should().Be("password");
    }

    [Fact]
    public void ReturnsTokenWithoutPassword()
        => new ConfigurationCredentialProvider(MockConfiguration("token")).GetCredential(_uri)!.UserName.Should().Be("token");

    [Fact]
    public void ReturnsNullIfNotConfigured()
    {
        new ConfigurationCredentialProvider(MockConfiguration()).GetCredential(_uri).Should().BeNull();
        new ConfigurationCredentialProvider(MockConfiguration("", "")).GetCredential(_uri).Should().BeNull();
        new ConfigurationCredentialProvider(MockConfiguration("user", "password")).GetCredential(new("https://example.com/other")).Should().BeNull();
    }

    [Fact]
    public void ReturnsNullIfRejected()
        => new ConfigurationCredentialProvider(MockConfiguration("user", "password")).GetCredential(_uri, previousIncorrect: true).Should().BeNull();

    [Fact]
    public void DownloadFailsIfNotConfigured()
    {
        using var server = new RawHttpServer(_ => RawHttpServer.Unauthorized());
        var services = new Mock<IServiceProvider>();
        services.Setup(x => x.GetService(typeof(ICredentialProvider))).Returns(new ConfigurationCredentialProvider(MockConfiguration()));
        using var handler = new ServiceTaskHandler(services.Object);

        handler.Invoking(x => x.RunTask(new DownloadFile(server.Uri, stream => stream.ReadAll())))
               .Should().Throw<WebException>();
        server.Requests.Should().HaveCount(1);
    }
}
#endif
