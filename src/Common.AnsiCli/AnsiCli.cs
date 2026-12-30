// Copyright Bastian Eicher
// Licensed under the MIT License

using System.Reflection;
using NanoByte.Common.Net;
using Spectre.Console.Rendering;

namespace NanoByte.Common;

/// <summary>
/// Helper methods for ANSI console rendering.
/// </summary>
public static class AnsiCli
{
    /// <summary>
    /// Used to write to the standard error stream.
    /// </summary>
    public static IAnsiConsole Error { get; } = AnsiConsole.Create(new AnsiConsoleSettings {Out = new AnsiConsoleOutput(Console.Error)});

    /// <summary>
    /// Displays a prompt to the user.
    /// </summary>
    /// <typeparam name="T">The prompt result type.</typeparam>
    /// <param name="prompt">The prompt to display. Set <see cref="TextPrompt{T}.CancelResult"/> to return a value instead of throwing an exception when the user presses Escape.</param>
    /// <param name="cancellationToken">Used to cancel the prompt.</param>
    /// <returns>The prompt input result.</returns>
    /// <exception cref="OperationCanceledException">The user pressed Escape or <paramref name="cancellationToken"/> was signaled.</exception>
    public static T Prompt<T>(TextPrompt<T> prompt, CancellationToken cancellationToken = default)
    {
        prompt.CancelResult ??= () => throw new OperationCanceledException();
        return prompt.ShowAsync(Error, cancellationToken).GetAwaiter().GetResult();
    }

    /// <summary>
    /// Asks the user a yes/no question.
    /// </summary>
    /// <param name="question">The question to display, as markup.</param>
    /// <param name="defaultAnswer">The answer to use if the user just presses Enter.</param>
    /// <param name="cancellationToken">Used to cancel the prompt.</param>
    /// <returns><c>true</c> if the user answered with yes; <c>false</c> if the user answered with no.</returns>
    /// <exception cref="OperationCanceledException">The user pressed Escape or <paramref name="cancellationToken"/> was signaled.</exception>
    internal static bool Confirm(string question, bool defaultAnswer, CancellationToken cancellationToken = default)
        => Prompt(
            new TextPrompt<char>(question)
               .AddChoices(['y', 'n'])
               .DefaultValue(defaultAnswer ? 'y' : 'n'),
            cancellationToken) == 'y';

    /// <summary>
    /// Formats text as a title.
    /// </summary>
    public static IRenderable Title(string title)
        => new Paragraph(title, new Style(decoration: Decoration.Bold | Decoration.Underline)).Append(Environment.NewLine);

    /// <summary>
    /// Formats data as a table.
    /// </summary>
    /// <param name="data">The data to format.</param>
    public static IRenderable Table<[DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.PublicProperties)] T>(IEnumerable<T> data)
    {
        var table = new Table().RoundedBorder();
        var getters = new List<MethodInfo>();

        foreach (var property in typeof(T).GetProperties(BindingFlags.Public | BindingFlags.Instance))
        {
            if (property.GetIndexParameters().Length != 0) continue;
            if (property.Name == nameof(IHighlightColor.HighlightColor)) continue;
            if (property.GetMethod == null) continue;
            var browsable = property.GetCustomAttribute<BrowsableAttribute>(inherit: true);
            if (browsable?.Browsable == false) continue;
            var displayName = property.GetCustomAttribute<DisplayNameAttribute>(inherit: true);

            table.AddColumn(new TableColumn(new Text(displayName?.DisplayName ?? property.Name)));
            getters.Add(property.GetMethod);
        }

        foreach (var row in data)
        {
            var color = (row as IHighlightColor)?.HighlightColor ?? default;
            var style = new Style((color == default)
                ? Color.Default
                : new Color(color.R, color.G, color.B));

            table.AddRow(getters.Select(getter =>
            {
                object? value = getter.Invoke(row, []);
                return new Paragraph(
                    value?.ToString() ?? "", style,
                    link: value is Uri uri ? new Link(uri.ToStringRfc()) : null);
            }));
        }

        return table;
    }

    /// <summary>
    /// Formats data as a tree.
    /// </summary>
    /// <param name="data">The data to show as nodes in the tree. The first entry is used as the root.</param>
    /// <param name="separator">The character used to split <see cref="INamed.Name"/>s into tree levels.</param>
    [SuppressMessage("ReSharper", "SuspiciousTypeConversion.Global")]
    public static IRenderable Tree<[DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.PublicProperties)] T>(NamedCollection<T> data, char separator = Named.TreeSeparator)
        where T : INamed
    {
        static IRenderable Node(T entry) => Table(new NamedCollection<T> {entry});

        if (data.Count == 0) return Table(data);

        // Always use first entry as root
        var first = data[0];
        var tree = new Tree(Node(first));
        var nodeLookup = new Dictionary<string, IHasTreeNodes> {[first.Name] = tree};

        foreach (var entry in data.Skip(1))
        {
            // Start off at the top-level
            IHasTreeNodes subTree = tree;

            // Try to use existing nodes for parents, create simple text nodes if missing
            string[] nameSplit = entry.Name.Split(separator);
            string partialName = "";
            for (int i = 0; i < nameSplit.Length; i++)
            {
                partialName += nameSplit[i];
                subTree = nodeLookup.GetOrAdd(partialName, () => (i == nameSplit.Length - 1)
                    ? subTree.AddNode(Node(entry)) // Node for actual entry
                    : subTree.AddNode(new Text(nameSplit[i]))); // Intermediate node
                partialName += separator;
            }
        }

        return tree;
    }
}
