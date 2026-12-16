// Copyright Bastian Eicher
// Licensed under the MIT License

using Eto.Drawing;
using Eto.Forms;
using NanoByte.Common.EtoControls;
using NanoByte.Common.Net;
using NanoByte.Common.Tasks;

namespace NanoByte.Common.Samples.EtoForms;

public sealed class MainForm : Form
{
    public MainForm()
    {
        Title = "NanoByte.Common.EtoForms Sample";
        ClientSize = new Size(420, 500);

        var progressBar = new TaskProgressBar();
        var taskControl = new TaskControl {TaskName = "Background work"};

        var messageButton = new Button {Text = "Message boxes"};
        messageButton.Click += delegate
        {
            if (Msg.OkCancel(this, "Continue?", MsgSeverity.Info))
            {
                switch (Msg.YesNoCancel(this, "Good?", MsgSeverity.Info))
                {
                    case DialogResult.Yes:
                        Msg.Inform(this, "Good", MsgSeverity.Info);
                        break;
                    case DialogResult.No:
                        Msg.Inform(this, "Not good", MsgSeverity.Warn);
                        break;
                }
            }
        };

        var outputButton = new Button {Text = "Output"};
        outputButton.Click += delegate { OutputBox.Show(this, "Test", "Test message\nSecond line"); };

        var gridButton = new Button {Text = "Grid"};
        gridButton.Click += delegate { OutputGridBox.Show(this, "Test", ["Test 1", "Test 2", "Test 3"]); };

        var treeButton = new Button {Text = "Tree"};
        treeButton.Click += delegate
        {
            var data = new NamedCollection<TreeEntry>
            {
                new() {Name = "Fruit|Apple"},
                new() {Name = "Fruit|Banana"},
                new() {Name = "Vegetable|Carrot"},
                new() {Name = "Vegetable|Potato", HighlightColor = System.Drawing.Color.Green}
            };
            OutputTreeBox.Show(this, "Test", data);
        };

        var checkedTreeButton = new Button {Text = "Tree with check boxes"};
        checkedTreeButton.Click += delegate { ShowCheckedTree(); };

        var errorButton = new Button {Text = "Error"};
        errorButton.Click += delegate
        {
            var formattedText = new FormattedTextBuilder();
            formattedText.AppendLine(LogSeverity.Info, "Some info");
            formattedText.AppendLine(LogSeverity.Error, "Something went wrong");
            ErrorBox.Show(this, new Exception("Sample error\nWith some details"), formattedText);
        };

        var inputButton = new Button {Text = "Input"};
        inputButton.Click += delegate
        {
            string? text = InputBox.Show(this, "Input", "Enter something:", "default");
            if (text != null) Msg.Inform(this, $"You entered: {text}", MsgSeverity.Info);
        };

        var credentialsButton = new Button {Text = "Credentials"};
        credentialsButton.Click += delegate { Login(new EtoCredentialProvider(this, offerRemember: true)); };

        var platformCredentialsButton = new Button {Text = "Platform credentials"};
        platformCredentialsButton.Click += delegate
        {
            var provider = KeyringCredentialProvider.ForCurrentOS(
                    new EtoCredentialProvider(this, offerRemember: KeyringCredentialProvider.IsSupported),
                    interactive: true)!;
            Login(provider);
        };

        var taskButton = new Button {Text = "Run task in dialog"};
        taskButton.Click += delegate
        {
            using var handler = new EtoDialogTaskHandler(this);
            try
            {
                handler.RunTask(new ActionTask("Sample task", cancellationToken =>
                {
                    for (int i = 0; i < 30; i++)
                    {
                        cancellationToken.ThrowIfCancellationRequested();
                        Thread.Sleep(100);
                    }
                }));
                Msg.Inform(this, "Task completed", MsgSeverity.Info);
            }
            catch (OperationCanceledException)
            {
                Msg.Inform(this, "Task canceled", MsgSeverity.Warn);
            }
        };

        var splitButton = SplitButton.Create();
        splitButton.Text = "Split button";
        splitButton.Click += delegate { Msg.Inform(this, "Main action", MsgSeverity.Info); };
        splitButton.ContextMenu = new ContextMenu
        {
            Items =
            {
                new ButtonMenuItem((_, _) => Msg.Inform(this, "Option 1", MsgSeverity.Info)) {Text = "Option 1"},
                new ButtonMenuItem((_, _) => Msg.Inform(this, "Option 2", MsgSeverity.Info)) {Text = "Option 2"}
            }
        };

        var wizardButton = new Button {Text = "Wizard"};
        wizardButton.Click += delegate
        {
            var wizard = new SampleWizard();
            if (wizard.ShowModal(this)) Msg.Inform(this, $"Wizard completed by {wizard.UserName} ({wizard.Flavor})", MsgSeverity.Info);
            else Msg.Inform(this, "Wizard canceled", MsgSeverity.Warn);
        };

        Content = new StackLayout
        {
            Padding = 10,
            Spacing = 8,
            HorizontalContentAlignment = HorizontalAlignment.Stretch,
            Items =
            {
                progressBar,
                taskControl,
                messageButton,
                outputButton,
                gridButton,
                treeButton,
                checkedTreeButton,
                errorButton,
                inputButton,
                credentialsButton,
                platformCredentialsButton,
                taskButton,
                splitButton,
                wizardButton
            }
        };

        Shown += async delegate
        {
            for (int i = 0; i <= 10; i++)
            {
                progressBar.Report(new TaskSnapshot(TaskState.Data, UnitsProcessed: i, UnitsTotal: 10));
                taskControl.Report(new TaskSnapshot(TaskState.Data, UnitsProcessed: i, UnitsTotal: 10));
                await Task.Delay(250);
            }
            progressBar.Report(new TaskSnapshot(TaskState.Complete));
            taskControl.Report(new TaskSnapshot(TaskState.Complete));
        };
    }

    /// <summary>
    /// Simulates logging in to a server that accepts any user name with the password "secret".
    /// </summary>
    private void Login(ICredentialProvider provider)
    {
        var uri = new Uri("https://example.com/");
        try
        {
            var credential = provider.GetCredential(uri);
            while (credential is {Password: not "secret"})
                credential = provider.GetCredential(uri, previousIncorrect: true);
            if (credential == null)
            {
                Msg.Inform(this, "No credentials available", MsgSeverity.Warn);
                return;
            }

            // Lets keyring providers save credentials the user asked to remember
            (provider as ICredentialFeedback)?.Accepted(uri, credential);

            bool remember = credential is PromptedCredential {Remember: true};
            Msg.Inform(this, $"Logged in as: {credential.UserName}\nRemember: {remember}", MsgSeverity.Info);
        }
        catch (OperationCanceledException)
        {
            Msg.Inform(this, "Login canceled", MsgSeverity.Warn);
        }
    }

    /// <summary>
    /// Shows a <see cref="FilteredTreeView{T}"/> with check boxes, along with the state it reports via its events.
    /// </summary>
    private void ShowCheckedTree()
    {
        var data = new NamedCollection<TreeEntry>();
        for (int group = 1; group <= 8; group++)
        {
            for (int item = 1; item <= 6; item++)
                data.Add(new() {Name = $"Group {group}|Sub {item % 2}|Item {group}.{item}", HighlightColor = item == 1 ? System.Drawing.Color.Green : default});
        }

        var treeView = new FilteredTreeView<TreeEntry> {CheckBoxes = true, Nodes = data};
        treeView.SelectionConfirmed += delegate { Msg.Inform(this, $"Confirmed: {treeView.SelectedEntry?.Name}", MsgSeverity.Info); };

        using var dialog = new Dialog
        {
            Title = "Tree with check boxes",
            Padding = 10,
            Resizable = true,
            ClientSize = new Size(420, 420),
            Content = treeView
        };
        dialog.ShowModal(this);
    }

    private sealed class TreeEntry : INamed, IHighlightColor, IContextMenu
    {
        public string Name { get; set; } = "";
        public System.Drawing.Color HighlightColor { get; init; }

        public ContextMenu GetContextMenu()
            => new(new ButtonMenuItem((_, _) => Msg.Inform(null, $"Context menu for {Name}", MsgSeverity.Info)) {Text = $"Show {Name}"});
    }
}
