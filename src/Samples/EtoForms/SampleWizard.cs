// Copyright Bastian Eicher
// Licensed under the MIT License

using Eto.Forms;
using NanoByte.Common.EtoControls;
using static NanoByte.Common.EtoControls.ControlFactory;

namespace NanoByte.Common.Samples.EtoForms;

/// <summary>
/// Demonstrates <see cref="Wizard"/> with input validation, branching, pages too big to fit, a busy page and a summary page.
/// </summary>
public sealed class SampleWizard : Wizard
{
    public string UserName { get; private set; } = "";
    public string Flavor { get; private set; } = "";

    public SampleWizard()
    {
        Title = "Sample Wizard";
        MinimumSize = new(480, 360);

        var welcomePage = new WizardPage
        {
            Title = "Welcome",
            Content = WrappedLabel("This wizard demonstrates validation, branching and pages that continue on their own.\n\nClick Next to continue.")
        };

        // Too big to fit in the window at its default size; the wizard scrolls these vertically
        var longTextPage = new WizardPage
        {
            Title = "Long text",
            Content = WrappedLabel(string.Join("\n\n", Enumerable.Range(1, 15).Select(i => $"Paragraph {i}: This text is long enough to wrap at the default window width, and there are enough paragraphs that they do not all fit in the window at once.")))
        };
        var manyControlsPage = new WizardPage
        {
            Title = "Many controls",
            Content = VerticalStack(6, Enumerable.Range(1, 30).Select(i => new StackLayoutItem(new CheckBox {Text = $"Option {i}"})).ToArray())
        };

        // Next is only enabled while the text box is not empty; Commit performs additional validation
        var nameBox = new TextBox();
        var namePage = new WizardPage
        {
            Title = "What is your name?",
            AllowNext = false,
            Content = VerticalStack(6, WrappedLabel("Name (at least 2 characters):"), nameBox)
        };
        nameBox.TextChanged += delegate { namePage.AllowNext = !string.IsNullOrWhiteSpace(nameBox.Text); };
        namePage.Initialize += delegate { nameBox.Focus(); };
        namePage.Commit += (_, e) =>
        {
            if (nameBox.Text.Trim().Length < 2)
            {
                Msg.Inform(this, "Please enter at least 2 characters.", MsgSeverity.Warn);
                e.Cancel = true;
            }
            else UserName = nameBox.Text.Trim();
        };

        // Branches to different pages depending on the selection
        var sweetPage = new WizardPage {Title = "Sweet", Content = WrappedLabel("You chose sweet. Good choice!")};
        var sourPage = new WizardPage {Title = "Sour", Content = WrappedLabel("You chose sour. Bold choice!")};
        var flavorList = new RadioButtonList {Orientation = Orientation.Vertical, Items = {"Sweet", "Sour"}, SelectedIndex = 0};
        var flavorPage = new WizardPage
        {
            Title = "Pick a flavor",
            Content = flavorList,
            NextPage = sweetPage
        };
        flavorList.SelectedIndexChanged += delegate { flavorPage.NextPage = flavorList.SelectedIndex == 0 ? sweetPage : sourPage; };
        flavorPage.Commit += delegate { Flavor = flavorList.SelectedValue?.ToString() ?? ""; };

        // Simulates background work; hides all buttons and continues on its own when done
        var progressBar = new ProgressBar {Indeterminate = true};
        var busyPage = new WizardPage
        {
            Title = "Working...",
            ShowNext = false,
            AllowBack = false,
            ShowCancel = false,
            Content = VerticalStack(6, WrappedLabel("Please wait while we prepare your result."), progressBar)
        };
        busyPage.Initialize += async delegate
        {
            await Task.Delay(2000);
            if (CurrentPage == busyPage) NextPage();
        };
        sweetPage.NextPage = busyPage;
        sourPage.NextPage = busyPage;

        var summaryLabel = WrappedLabel("");
        var summaryPage = new WizardPage
        {
            Title = "Done",
            Content = summaryLabel,
            AllowBack = false,
            ShowCancel = false,
            IsFinishPage = true
        };
        summaryPage.Initialize += delegate { summaryLabel.Text = $"Name: {UserName}\nFlavor: {Flavor}\n\nClick Finish to close the wizard."; };
        busyPage.NextPage = summaryPage;

        Pages.Add(welcomePage);
        Pages.Add(longTextPage);
        Pages.Add(manyControlsPage);
        Pages.Add(namePage);
        Pages.Add(flavorPage);
        Pages.Add(sweetPage);
        Pages.Add(sourPage);
        Pages.Add(busyPage);
        Pages.Add(summaryPage);
    }
}
