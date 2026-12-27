// Copyright Bastian Eicher
// Licensed under the MIT License

using System.Drawing.Design;
using System.Windows.Forms.Design;

#if NETFRAMEWORK
using System.Security.Permissions;
#endif

namespace NanoByte.Common.Values.Design;

/// <summary>
/// An editor that can be associated with <see cref="TimeSpan"/> and nullable <see cref="TimeSpan"/> properties. Uses <see cref="TimeSpanControl"/>.
/// </summary>
/// <remarks>The value remains exactly the same if the user leaves it unchanged. A <c>null</c> value is shown as <see cref="TimeSpan.Zero"/>.</remarks>
#if NETFRAMEWORK
[PermissionSet(SecurityAction.Demand, Name = "FullTrust")]
#endif
public class TimeSpanEditor : UITypeEditor
{
    /// <inheritdoc/>
    public override UITypeEditorEditStyle GetEditStyle(ITypeDescriptorContext? context) => UITypeEditorEditStyle.DropDown;

    /// <inheritdoc/>
    // ReSharper disable once NullnessAnnotationConflictWithJetBrainsAnnotations
    public override object? EditValue(ITypeDescriptorContext? context, IServiceProvider provider, object? value)
    {
        #region Sanity checks
        if (context == null) throw new ArgumentNullException(nameof(context));
        if (provider == null) throw new ArgumentNullException(nameof(provider));
        #endregion

        if (value is not (null or TimeSpan)) return value;

        var editorService = (IWindowsFormsEditorService?)provider.GetService(typeof(IWindowsFormsEditorService));
        if (editorService == null) return value;

        var initialValue = value as TimeSpan? ?? TimeSpan.Zero;
        var picker = new TimeSpanControl {Value = initialValue};
        editorService.DropDownControl(picker);

        // Do not set a previously unset value just because the drop-down was opened and closed
        return picker.Value == initialValue ? value : picker.Value;
    }
}
