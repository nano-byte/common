// Copyright Bastian Eicher
// Licensed under the MIT License

using NanoByte.Common.Storage;

namespace NanoByte.Common.Net;

public class NetrcTest
{
    [Fact]
    public void TestParse()
    {
        using var tempFile = new TemporaryFile("unit-tests");
        File.WriteAllText(tempFile, "machine example.com login user1 unknown extension password password1\nmachine 0install.net login user2 password password2");
        var netrc = Netrc.Load(tempFile);

        netrc.Should().BeEquivalentTo(new Netrc
        {
            ["example.com"] = new("user1", "password1"),
            ["0install.net"] = new("user2", "password2")
        });
    }

    private static Netrc Parse(string content)
    {
        using var tempFile = new TemporaryFile("unit-tests");
        File.WriteAllText(tempFile, content);
        return Netrc.Load(tempFile);
    }

    private static IEnumerable<string> ParseEntries(string content)
        => Parse(content).Select(x => $"{x.Key} {x.Value.UserName}:{x.Value.Password}");

    [Theory]
    [InlineData("# comment\nmachine a.com login u1 password p1\nmachine b.com login u2 password p2")]
    [InlineData("#comment with machine c.com login u3 password p3\nmachine a.com login u1 password p1\nmachine b.com login u2 password p2")]
    [InlineData("machine a.com # comment\n\tlogin u1 #comment\n\t# another comment\n\tpassword p1 # it's a comment\n#\nmachine b.com login u2 password p2 #")]
    [InlineData("# comment\r\nmachine a.com login u1 password p1\r\n# comment\r\nmachine b.com login u2 password p2\r\n")]
    public void TestParseComments(string content)
        => ParseEntries(content).Should().Equal("a.com u1:p1", "b.com u2:p2");

    [Theory]
    [InlineData("machine a.com login #u password #p\nmachine b.com login u# password p#q")]
    [InlineData("machine a.com\nlogin\n#u\npassword\n#p\nmachine b.com login u# password p#q")]
    public void TestParseHashInValue(string content)
        => ParseEntries(content).Should().Equal("a.com #u:#p", "b.com u#:p#q");

    [Theory]
    [InlineData("machine a.com login u1 password p1\nmacdef init\ncd /pub\nmachine c.com login u3 password p3\nbin\n\nmachine b.com login u2 password p2")]
    [InlineData("machine a.com login u1 password p1\r\nmacdef init\r\ncd /pub\r\nbin\r\n\r\nmachine b.com login u2 password p2")]
    [InlineData("macdef empty\n\nmachine a.com login u1 password p1\nmachine b.com login u2 password p2\nmacdef init\nodd number of tokens")]
    [InlineData("machine a.com login u1 password p1\nmacdef first\nbin\n\nmacdef second\n# not a comment\n\n\nmachine b.com login u2 password p2\nmacdef")]
    public void TestParseMacros(string content)
        => ParseEntries(content).Should().Equal("a.com u1:p1", "b.com u2:p2");

    [Fact]
    public void TestParseDefault()
    {
        var netrc = Parse("machine a.com login u1 password p1\ndefault login anonymous password guest\nmachine b.com login u2 password p2");
        netrc.Keys.Should().Equal("a.com", "b.com");
        netrc.Default!.UserName.Should().Be("anonymous");
        netrc.Default!.Password.Should().Be("guest");
    }

    [Theory]
    [InlineData("machine a.com login u1 password p1")]
    [InlineData("machine a.com login u1 password p1\ndefault login anonymous")]
    public void TestParseWithoutDefault(string content)
    {
        var netrc = Parse(content);
        netrc.Keys.Should().Equal("a.com");
        netrc.Default.Should().BeNull();
    }

    [Fact]
    public void TestParseFirstEntryWins()
    {
        var netrc = Parse("machine a.com login u1 password p1\nmachine a.com login u2 password p2\ndefault login d1 password p1\ndefault login d2 password p2");
        netrc["a.com"].UserName.Should().Be("u1");
        netrc.Default!.UserName.Should().Be("d1");
    }

    [Fact]
    public void TestHostNamesAreCaseInsensitive()
    {
        var netrc = Parse("machine A.com login u1 password p1\nmachine a.COM login u2 password p2");
        netrc.Should().ContainSingle().Which.Value.UserName.Should().Be("u1", because: "the first entry wins");
        netrc["a.com"].UserName.Should().Be("u1");

        new NetrcCredentialProvider(netrc).GetCredential(new("https://a.com/"))!.UserName.Should().Be("u1");
    }

    [Fact]
    public void TestProviderUsesDefault()
    {
        var provider = new NetrcCredentialProvider(Parse("machine a.com login u1 password p1\ndefault login anonymous password guest"));
        provider.GetCredential(new("https://a.com/"))!.UserName.Should().Be("u1");
        provider.GetCredential(new("https://a.com/"), previousIncorrect: true).Should().BeNull();
        provider.GetCredential(new("https://b.com/"))!.UserName.Should().Be("anonymous");
        provider.GetCredential(new("https://b.com/"), previousIncorrect: true).Should().BeNull();
        provider.GetCredential(new("https://c.com/"))!.UserName.Should().Be("anonymous");
    }
}
