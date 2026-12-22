// Copyright Bastian Eicher
// Licensed under the MIT License

namespace NanoByte.Common.EtoControls;

/// <summary>
/// A single page in a <see cref="Wizard"/>.
/// </summary>
public class WizardPage
{
    /// <summary>
    /// The title shown above the page.
    /// </summary>
    [Localizable(true)]
    public string Title { get; set; } = "";

    /// <summary>
    /// The content of the page. Scrolls vertically if it is too big to fit in the <see cref="Wizard"/>.
    /// </summary>
    /// <remarks>
    /// Set <see cref="Control.Height"/> on controls that scroll on their own, such as <see cref="GridView"/>. Otherwise they grow to show all their rows. Controls set to expand still fill the available space.
    /// </remarks>
    public Control? Content { get; set; }

    /// <summary>
    /// Allow the user to go to the next page or finish the wizard.
    /// </summary>
    [DefaultValue(true)]
    public bool AllowNext { get; set => SetButtonProperty(ref field, value); } = true;

    /// <summary>
    /// Allow the user to go back to the previous page.
    /// </summary>
    [DefaultValue(true)]
    public bool AllowBack { get; set => SetButtonProperty(ref field, value); } = true;

    /// <summary>
    /// Show the Next/Finish button. Set to <c>false</c> for pages that offer their own buttons for continuing.
    /// </summary>
    [DefaultValue(true)]
    public bool ShowNext { get; set => SetButtonProperty(ref field, value); } = true;

    /// <summary>
    /// Show the Cancel button.
    /// </summary>
    [DefaultValue(true)]
    public bool ShowCancel { get; set => SetButtonProperty(ref field, value); } = true;

    /// <summary>
    /// This is the last page; the Next button finishes the wizard.
    /// </summary>
    [DefaultValue(false)]
    public bool IsFinishPage { get; set => SetButtonProperty(ref field, value); }

    private void SetButtonProperty(ref bool field, bool value)
    {
        if (field == value) return;
        field = value;
        Changed?.Invoke(this, EventArgs.Empty);
    }

    /// <summary>
    /// The page to go to when the user clicks Next; <c>null</c> for the page after this one in <see cref="Wizard.Pages"/>, or to complete the wizard if there is none.
    /// </summary>
    public WizardPage? NextPage { get; set; }

    /// <summary>
    /// Raised each time the page is about to be shown.
    /// </summary>
    public event EventHandler<EventArgs>? Initialize;

    /// <summary>
    /// Raised when the user clicks Next or Finish. Set <see cref="CancelEventArgs.Cancel"/> to stay on the page.
    /// </summary>
    public event EventHandler<CancelEventArgs>? Commit;

    /// <summary>
    /// Raised when a property affecting the <see cref="Wizard"/>'s buttons changes.
    /// </summary>
    internal event EventHandler? Changed;

    internal void OnInitialize() => Initialize?.Invoke(this, EventArgs.Empty);

    internal bool OnCommit()
    {
        var args = new CancelEventArgs();
        Commit?.Invoke(this, args);
        return !args.Cancel;
    }
}
