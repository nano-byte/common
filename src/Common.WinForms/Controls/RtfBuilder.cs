// Copyright Bastian Eicher
// Licensed under the MIT License

using System.Globalization;
using System.Text;

namespace NanoByte.Common.Controls;

/// <seealso cref="RtfBuilder.AppendPar"/>
public enum RtfColor
{
    Black = 0,
    Blue = 1,
    Green = 2,
    Yellow = 3,
    Orange = 4,
    Red = 5
}

/// <summary>
/// Builds an RTF-formatted string with paragraphs.
/// </summary>
/// <remarks>This class is thread-safe.</remarks>
public sealed class RtfBuilder
{
    private readonly List<KeyValuePair<string, RtfColor>> _paragraphs = [];

#if NET9_0_OR_GREATER
    private readonly Lock _lock = new();
#else
    private readonly object _lock = new();
#endif

    /// <summary>
    /// Indicates whether the builder is currently empty (contains no paragraphs).
    /// </summary>
    public bool IsEmpty
    {
        get
        {
            lock (_lock)
                return _paragraphs.Count == 0;
        }
    }

    /// <summary>
    /// Appends a new paragraph.
    /// </summary>
    /// <param name="text">The text in the paragraph.</param>
    /// <param name="color">The color of the text.</param>
    public void AppendPar(string text, RtfColor color)
    {
        lock (_lock)
            _paragraphs.Add(new(text, color));
    }

    /// <inheritdoc/>
    public override string ToString()
    {
        KeyValuePair<string, RtfColor>[] paragraphs;
        lock (_lock)
            paragraphs = _paragraphs.ToArray();

        var builder = new StringBuilder("{\\rtf1\r\n{\\colortbl ;\\red0\\green0\\blue0;\\red0\\green0\\blue255;\\red0\\green255\\blue0;\\red255\\green255\\blue0;\\red255\\green106\\blue0;\\red255\\green0\\blue0;}\r\n");
        foreach (var (text, color) in paragraphs)
        {
            builder.Append("\\cf");
            builder.Append((int)color + 1);
            builder.Append(" ");
            AppendUnicode(builder, text.Replace(@"\", @"\\")
                                       .Replace("{", @"\{")
                                       .Replace("}", @"\}")
                                       .Replace(Environment.NewLine, "\\par\n")
                                       .Replace("\n", "\\par\n"));
            builder.Append("\\par\\par\n");
        }
        builder.Append("}");
        return builder.ToString();
    }

    /// <summary>
    /// Appends text, escaping all non-ASCII characters. RTF itself is limited to the current ANSI code page.
    /// </summary>
    private static void AppendUnicode(StringBuilder builder, string text)
    {
        foreach (char c in text)
        {
            if (c <= 0x7F) builder.Append(c);
            else
            { // Signed 16-bit value followed by a replacement character for readers without Unicode support
                builder.Append(@"\u")
                       .Append(unchecked((short)c).ToString(CultureInfo.InvariantCulture))
                       .Append('?');
            }
        }
    }
}
