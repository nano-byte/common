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
}
