// Copyright Bastian Eicher
// Licensed under the MIT License

using System.Net.Http;
using System.Runtime.InteropServices;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using System.Xml;
using System.Xml.Serialization;
using NanoByte.Common.Info;
using NanoByte.Common.Storage;

namespace NanoByte.Common;

/// <summary>
/// Wraps information about a crash in a serializer-friendly format.
/// </summary>
// Note: Must be public, not internal, so XML Serialization will work
[XmlRoot("error-report"), XmlType("error-report")]
public sealed class ErrorReport
{
    /// <summary>
    /// Information about the current application.
    /// </summary>
    [XmlElement("application")]
    public required AppInfo Application { get; set; }

    /// <summary>
    /// Information about the current operating system.
    /// </summary>
    [XmlElement("os")]
    public required OSInfo OS { get; set; }

    /// <summary>
    /// Information about the exception that occurred.
    /// </summary>
    [XmlElement("exception")]
    public ExceptionInfo? Exception { get; set; }

    /// <summary>
    /// The contents of the <see cref="Log"/> file.
    /// </summary>
    [XmlElement("log"), DefaultValue("")]
    public string? Log { get; set; }

    /// <summary>
    /// Comments about the crash entered by the user.
    /// </summary>
    [XmlElement("comments"), DefaultValue("")]
    public string? Comments { get; set; }

    /// <summary>
    /// Determines whether an exception should be reported.
    /// </summary>
    public static bool ShouldReport(Exception exception)
        => !IsExternalProblem(exception)
        && !IsExternalProblem(exception.InnerException);

    private static bool IsExternalProblem(Exception? ex)
        => ex is ExternalException or SEHException or OutOfMemoryException
        || (ex is FileNotFoundException && ex.Message.Contains("PublicKeyToken="));

    /// <summary>
    /// Generates an error report.
    /// </summary>
    /// <param name="exception">The exception that occurred.</param>
    /// <param name="comments">Comments about the crash entered by the user.</param>
    public static ErrorReport Generate(Exception exception, string comments) => new()
    {
        Application = AppInfo.Current,
        OS = OSInfo.Current,
        Exception = new ExceptionInfo(exception),
        Log = NanoByte.Common.Log.GetBuffer(),
        Comments = comments
    };

    /// <summary>
    /// Serializes the error report to an XML string, removing user-specific information.
    /// </summary>
    /// <remarks>Characters that are not allowed in XML are replaced with <c>U+FFFD</c>.</remarks>
    [RequiresDynamicCode("XML serialization requires runtime code generation.")]
    public string ToXmlStringAnonymized() => ToXmlStringAnonymized(Environment.UserName);

    [RequiresDynamicCode("XML serialization requires runtime code generation.")]
    [UnconditionalSuppressMessage("Trimming", "IL2026", Justification = "All serialized types are part of this assembly.")]
    internal string ToXmlStringAnonymized(string userName)
    {
        using var stream = new MemoryStream();
        using (var writer = new ReportXmlWriter(stream, userName) {Formatting = Formatting.Indented})
            XmlStorage.GetSerializer(typeof(ErrorReport)).Serialize(writer, this, new XmlSerializerNamespaces([new XmlQualifiedName("", "")]));
        return EncodingUtils.Utf8.GetString(stream.ToArray());
    }

    /// <summary>
    /// Replaces the user name and characters that are not allowed in XML 1.0 (e.g., control characters or unpaired surrogates).
    /// </summary>
    private sealed class ReportXmlWriter(Stream stream, string userName) : XmlTextWriter(stream, EncodingUtils.Utf8)
    {
        private static readonly Regex _illegalChars = new(@"[\0-\x08\x0B\x0C\x0E-\x1F\uFFFE\uFFFF]|[\uD800-\uDBFF](?![\uDC00-\uDFFF])|(?<![\uD800-\uDBFF])[\uDC00-\uDFFF]");

        public override void WriteString(string? text)
        {
            if (userName.Length > 1) text = text?.Replace(userName, "[USERNAME]");
            base.WriteString(text == null ? null : _illegalChars.Replace(text, "\ufffd"));
        }
    }

    /// <summary>
    /// Sends the error report to a remote server.
    /// </summary>
    /// <param name="uri">The URI to send the report to.</param>
    /// <returns>The response from the server, if any. May contain instructions how to mitigate the error.</returns>
    [RequiresDynamicCode("XML serialization requires runtime code generation.")]
    public async Task<string> SendAsync(Uri uri)
    {
        // ReSharper disable once ShortLivedHttpClient
        using var httpClient = new HttpClient();
        using var content = new MultipartFormDataContent {{new StringContent(ToXmlStringAnonymized()), "file", "error-report.xml"}};
        using var response = await httpClient.PostAsync(uri, content);
        response.EnsureSuccessStatusCode();

        return await response.Content.ReadAsStringAsync();
    }
}
