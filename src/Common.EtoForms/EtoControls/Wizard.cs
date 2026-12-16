// Copyright Bastian Eicher
// Licensed under the MIT License

namespace NanoByte.Common.EtoControls;

/// <summary>
/// A dialog that guides the user through a series of <see cref="WizardPage"/>s.
/// </summary>
public class Wizard : Dialog<bool>
{
    private readonly Label _labelTitle = new() {Font = SystemFonts.Default(SystemFonts.Default().Size * 4 / 3), TextColor = SystemColors.Highlight, Wrap = WrapMode.Word};
    private readonly StackLayout _contentStack = new() {Orientation = Orientation.Vertical, HorizontalContentAlignment = HorizontalAlignment.Stretch, Padding = new(20, 0, 20, 12)};
    private readonly Button _buttonBack = new() {Text = Resources.Back, Visible = false};
    private readonly Button _buttonNext = new() {Text = Resources.Next, Visible = false};
    private readonly Button _buttonCancel = new() {Text = Resources.Cancel};
    private readonly StackLayout _buttonArea;

    /// <summary>Pages visited so far, for going back.</summary>
    private readonly Stack<WizardPage> _history = new();

    /// <summary>
    /// The pages of the wizard. Unless overridden by <see cref="WizardPage.NextPage"/>, Next goes to the next page in this list.
    /// </summary>
    public IList<WizardPage> Pages { get; } = new List<WizardPage>();

    /// <summary>
    /// The page currently shown; <c>null</c> before the wizard is shown.
    /// </summary>
    public WizardPage? CurrentPage { get; private set; }

    /// <summary>
    /// Creates a new wizard.
    /// </summary>
    public Wizard()
    {
        Resizable = true;

        _buttonBack.Click += delegate { PreviousPage(); };
        _buttonNext.Click += delegate { NextPage(); };
        _buttonCancel.Click += delegate { Close(); };
        AbortButton = _buttonCancel;

        _buttonArea = new StackLayout
        {
            Orientation = Orientation.Vertical,
            HorizontalContentAlignment = HorizontalAlignment.Stretch,
            Items =
            {
                new Panel {Height = 1, BackgroundColor = SystemColors.DisabledText},
                new StackLayout
                {
                    Orientation = Orientation.Horizontal,
                    VerticalContentAlignment = VerticalAlignment.Center,
                    Spacing = 6,
                    Padding = new(12, 10),
                    Items = {new StackLayoutItem(null, expand: true), _buttonBack, _buttonNext, _buttonCancel}
                }
            }
        };

        Content = new StackLayout
        {
            Orientation = Orientation.Vertical,
            HorizontalContentAlignment = HorizontalAlignment.Stretch,
            Items =
            {
                new StackLayoutItem(new Panel
                {
                    BackgroundColor = SystemColors.ControlBackground,
                    Content = new StackLayout
                    {
                        Orientation = Orientation.Vertical,
                        HorizontalContentAlignment = HorizontalAlignment.Stretch,
                        Items =
                        {
                            new Panel {Padding = new(20, 16, 20, 14), Content = _labelTitle.ReflowOnResize()},
                            new StackLayoutItem(_contentStack, expand: true)
                        }
                    }
                }, expand: true),
                _buttonArea
            }
        };

        Shown += delegate
        {
            Result = false;
            if (CurrentPage == null && Pages.Count != 0) ShowPage(Pages[0]);
        };
        Closed += delegate
        {
            // Start from scratch if the wizard is shown again
            if (CurrentPage != null) CurrentPage.Changed -= OnPageChanged;
            CurrentPage = null;
            _history.Clear();
        };
    }

    /// <summary>
    /// Commits the current page and goes to the next one.
    /// </summary>
    /// <param name="page">The page to go to; <c>null</c> for the page determined by <see cref="WizardPage.NextPage"/> or the order of <see cref="Pages"/>.</param>
    /// <param name="skipCommit"><c>true</c> to skip raising <see cref="WizardPage.Commit"/> for the current page.</param>
    public void NextPage(WizardPage? page = null, bool skipCommit = false)
    {
        if (CurrentPage is not {} current)
        {
            if ((page ?? Pages.FirstOrDefault()) is {} first) ShowPage(first);
            return;
        }

        if (!skipCommit && !current.OnCommit()) return;

        if (!current.IsFinishPage) page ??= current.NextPage ?? GetPageAfter(current);
        if (page == null)
        {
            Result = true;
            Close();
            return;
        }

        _history.Push(current);
        ShowPage(page);
    }

    private WizardPage? GetPageAfter(WizardPage page)
    {
        int index = Pages.IndexOf(page);
        return index < 0 ? null : Pages.ElementAtOrDefault(index + 1);
    }

    /// <summary>
    /// Goes back to the previously shown page without committing the current one.
    /// </summary>
    public void PreviousPage()
    {
        if (_history.Count != 0) ShowPage(_history.Pop());
    }

    private void ShowPage(WizardPage page)
    {
        if (CurrentPage != null) CurrentPage.Changed -= OnPageChanged;
        CurrentPage = page;
        page.Changed += OnPageChanged;

        page.OnInitialize();
        _labelTitle.Text = page.Title;

        _contentStack.Items.Clear();
        if (page.Content != null) _contentStack.Items.Add(new StackLayoutItem(page.Content, expand: true));

        UpdateButtons();

        if (_buttonNext is { Visible: true, Enabled: true }) _buttonNext.Focus();
    }

    private void OnPageChanged(object? sender, EventArgs e)
    {
        if (Application.Instance.IsUIThread) UpdateButtons();
        else Application.Instance.AsyncInvoke(UpdateButtons);
    }

    private void UpdateButtons()
    {
        if (CurrentPage is not {} page) return;

        bool showBack = page.AllowBack && _history.Count != 0;
        _buttonBack.Visible = showBack;
        _buttonNext.Visible = page.ShowNext;
        _buttonNext.Enabled = page.AllowNext;
        _buttonNext.Text = page.IsFinishPage ? Resources.Finish : Resources.Next;
        _buttonCancel.Visible = page.ShowCancel;
        _buttonArea.Visible = showBack || page.ShowNext || page.ShowCancel;
        AbortButton = page.ShowCancel ? _buttonCancel : null;
        Closeable = page.ShowCancel;
        DefaultButton = page is {ShowNext: true, AllowNext: true} ? _buttonNext : null;
    }
}
