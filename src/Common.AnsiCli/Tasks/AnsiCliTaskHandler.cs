// Copyright Bastian Eicher
// Licensed under the MIT License

using System.Net;
using NanoByte.Common.Native;
using NanoByte.Common.Net;

namespace NanoByte.Common.Tasks;

/// <summary>
/// Informs the user about the progress of tasks and ask questions using ANSI console output.
/// </summary>
/// <remarks>This class is thread-safe.</remarks>
[MustDisposeResource]
public class AnsiCliTaskHandler : CliTaskHandler
{
    /// <inheritdoc/>
    protected override void DisplayLogEntry(LogSeverity severity, string message)
        => AnsiCli.Error.WriteLine(message, new Style(GetLogColor(severity)));

    /// <inheritdoc/>
    protected override ICredentialProvider CredentialProvider
        => new NetrcCredentialProvider(
            WindowsUtils.IsWindowsNT
                ? IsInteractive
                    ? new PromptCredentialProvider(this, new WindowsCliCredentialProvider())
                    : new WindowsNonInteractiveCredentialProvider()
                : KeyringCredentialProvider.ForCurrentOS(
                    IsInteractive ? new PromptCredentialProvider(this, new AnsiCliCredentialProvider(offerRemember: KeyringCredentialProvider.IsSupported)) : null,
                    interactive: IsInteractive));

    /// <summary>
    /// Prevents other tasks from showing progress bars while another provider prompts the user for credentials.
    /// </summary>
    private sealed class PromptCredentialProvider(AnsiCliTaskHandler handler, ICredentialProvider innerProvider) : ICredentialProvider
    {
        /// <inheritdoc/>
        public NetworkCredential? GetCredential(Uri uri, bool previousIncorrect = false)
        {
            lock (_progressContextLock)
            {
                handler.RemoveProgressBar(); // Avoid simultaneous progress bars and input prompts
                return innerProvider.GetCredential(uri, previousIncorrect);
            }
        }
    }

#if NET9_0_OR_GREATER
    private static readonly Lock _progressContextLock = new();
#else
    private static readonly object _progressContextLock = new();
#endif
    private AnsiCliProgressContext? _progressContext;

    /// <inheritdoc/>
    protected override bool IsInteractive
        => base.IsInteractive && AnsiConsole.Profile.Capabilities.Interactive;

    /// <inheritdoc/>
    public override void RunTask(ITask task)
    {
        #region Sanity checks
        if (task == null) throw new ArgumentNullException(nameof(task));
        #endregion

        Log.Info(task.Name);

        if (IsInteractive)
        {
            IProgress<TaskSnapshot> progress;
            lock (_progressContextLock)
            {
                CancellationToken.ThrowIfCancellationRequested();
                _progressContext ??= new();
                progress = _progressContext.Add(task.Name);
            }

            try
            {
                task.Run(CancellationToken, CredentialProvider, progress);
            }
            finally
            {
                lock (_progressContextLock)
                {
                    if (_progressContext is {IsFinished: true})
                        RemoveProgressBar();
                }
            }
        }
        else
        {
            AnsiCli.Error.WriteLine(task.Name);
            task.Run(CancellationToken, CredentialProvider);
        }
    }

    private void RemoveProgressBar()
    {
        lock (_progressContextLock)
        {
            _progressContext?.Dispose();
            _progressContext = null;
        }
    }

    /// <inheritdoc/>
    protected override bool AskInteractive(string question, bool defaultAnswer)
    {
        lock (_progressContextLock)
        {
            RemoveProgressBar(); // Avoid simultaneous progress bars and input prompts

            return AnsiCli.Prompt(
                       new TextPrompt<char>(question.EscapeMarkup())
                          .AddChoices(['y', 'n'])
                          .DefaultValue(defaultAnswer ? 'y' : 'n'),
                       CancellationToken)
                == 'y';
        }
    }

    /// <inheritdoc/>
    public override void Output(string title, string message)
    {
        #region Sanity checks
        if (title == null) throw new ArgumentNullException(nameof(title));
        if (message == null) throw new ArgumentNullException(nameof(message));
        #endregion

        if (Verbosity == Verbosity.Batch || Console.IsOutputRedirected)
        {
            base.Output(title, message);
            return;
        }

        RemoveProgressBar();
        AnsiConsole.Write(AnsiCli.Title(title));
        if (message.EndsWith("\n")) AnsiConsole.Write(message);
        else AnsiConsole.WriteLine(message);
    }

    /// <inheritdoc/>
    public override void Output<[DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.PublicProperties)] T>(string title, IEnumerable<T> data)
    {
        #region Sanity checks
        if (title == null) throw new ArgumentNullException(nameof(title));
        if (data == null) throw new ArgumentNullException(nameof(data));
        #endregion

        if (Verbosity == Verbosity.Batch || Console.IsOutputRedirected)
        {
            base.Output(title, data);
            return;
        }

        RemoveProgressBar();
        AnsiConsole.Write(AnsiCli.Title(title));
        if (typeof(T) == typeof(string) || typeof(Uri).IsAssignableFrom(typeof(T)))
        {
            foreach (var entry in data)
                AnsiConsole.WriteLine(entry?.ToString() ?? "");
        }
        else
            AnsiConsole.Write(AnsiCli.Table(data));
    }

    /// <inheritdoc/>
    public override void Output<[DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.PublicProperties)] T>(string title, NamedCollection<T> data)
    {
        #region Sanity checks
        if (title == null) throw new ArgumentNullException(nameof(title));
        if (data == null) throw new ArgumentNullException(nameof(data));
        #endregion

        if (Verbosity == Verbosity.Batch || Console.IsOutputRedirected)
        {
            base.Output(title, data);
            return;
        }

        RemoveProgressBar();
        AnsiConsole.Write(AnsiCli.Title(title));
        AnsiConsole.Write(AnsiCli.Tree(data));
    }

    /// <inheritdoc/>
    public override void Error(Exception exception)
    {
        lock (_progressContextLock)
        {
            RemoveProgressBar(); // Avoid simultaneous progress bars and error outputs
            base.Error(exception);
        }
    }

    /// <inheritdoc />
    public override void Dispose()
    {
        try
        {
            RemoveProgressBar();
        }
        finally
        {
            base.Dispose();
        }
    }
}
