// Copyright Bastian Eicher
// Licensed under the MIT License

using NanoByte.Common.Info;
using NanoByte.Common.Storage;

namespace NanoByte.Common;

/// <summary>
/// Contains test methods for <see cref="ErrorReport"/>.
/// </summary>
public class ErrorReportTest
{
    private static ErrorReport GetReport(string text) => new()
    {
        Application = new AppInfo {Name = "MyApp", Version = "1.0", Arguments = ["my-app", text]},
        OS = OSInfo.Current,
        Exception = new ExceptionInfo
        {
            ExceptionType = "System.Exception",
            Message = text,
            Source = text,
            StackTrace = text,
            InnerException = new ExceptionInfo {ExceptionType = "System.IO.IOException", Message = text}
        },
        Log = text,
        Comments = text
    };

    private static void ShouldContain(ErrorReport report, string text)
    {
        report.Application.Name.Should().Be("MyApp");
        report.Application.Version.Should().Be("1.0");
        report.Application.Arguments.Should().Equal("my-app", text);
        report.OS.Should().Be(OSInfo.Current);
        report.Exception!.ExceptionType.Should().Be("System.Exception");
        report.Exception.Message.Should().Be(text);
        report.Exception.Source.Should().Be(text);
        report.Exception.StackTrace.Should().Be(text);
        report.Exception.InnerException!.ExceptionType.Should().Be("System.IO.IOException");
        report.Exception.InnerException.Message.Should().Be(text);
        report.Exception.InnerException.StackTrace.Should().BeNull();
        report.Log.Should().Be(text);
        report.Comments.Should().Be(text);
    }

    /// <summary>
    /// Makes sure characters that are not allowed in XML are replaced while everything else is preserved.
    /// </summary>
    [Fact]
    public void TestIllegalXmlCharacters()
    {
        const string emoji = "\ud83d\ude00";
        var report = GetReport($"a\x1b[31mb\0c\ud83dd\ude00e\uffff <&> \t\n ä {emoji}");

        string xml = report.ToXmlStringAnonymized();

        ShouldContain(XmlStorage.FromXmlString<ErrorReport>(xml), $"a\ufffd[31mb\ufffdc\ufffdd\ufffde\ufffd <&> \t\n ä {emoji}");
    }

    /// <summary>
    /// Makes sure the user name is replaced in all text values but not in the XML markup.
    /// </summary>
    [Theory]
    [InlineData("alice")]
    [InlineData("os")] // Also an XML tag name
    [InlineData("er")] // Also part of an XML tag name
    [InlineData("xml")]
    [InlineData("a&b")] // Escaped in XML
    public void TestAnonymize(string userName)
    {
        string text = $"C:\\Data\\{userName}\\file /home/{userName}";
        var report = GetReport(text);

        string xml = report.ToXmlStringAnonymized(userName);

        var deserialized = XmlStorage.FromXmlString<ErrorReport>(xml);
        deserialized.Application.Arguments![1].Should().Be(@"C:\Data\[USERNAME]\file /home/[USERNAME]");
        deserialized.Exception!.Message.Should().Be(@"C:\Data\[USERNAME]\file /home/[USERNAME]");
        deserialized.Exception.Source.Should().Be(@"C:\Data\[USERNAME]\file /home/[USERNAME]");
        deserialized.Exception.StackTrace.Should().Be(@"C:\Data\[USERNAME]\file /home/[USERNAME]");
        deserialized.Exception.InnerException!.Message.Should().Be(@"C:\Data\[USERNAME]\file /home/[USERNAME]");
        deserialized.Log.Should().Be(@"C:\Data\[USERNAME]\file /home/[USERNAME]");
        deserialized.Comments.Should().Be(@"C:\Data\[USERNAME]\file /home/[USERNAME]");

        ShouldContain(report, text); // Original remains unmodified
    }

    [Fact]
    public void TestAnonymizeShortUserName()
        => XmlStorage.FromXmlString<ErrorReport>(GetReport("a b c").ToXmlStringAnonymized("b"))
                     .Log.Should().Be("a b c");
}
