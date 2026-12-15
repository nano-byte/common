# NanoByte.Common.EtoForms.Gtk

**NanoByte.Common.EtoForms.Gtk** builds upon [NanoByte.Common.EtoForms](https://www.nuget.org/packages/NanoByte.Common.EtoForms) and adds native GTK implementations and styling for its controls.

Call `ApplyNanoByte()` on the platform before creating any controls:

```csharp
using NanoByte.Common;

using var app = new Application(new Eto.GtkSharp.Platform().ApplyNanoByte());
```

[API documentation](https://common.nano-byte.net/)

## Related packages

- [NanoByte.Common.EtoForms.WinForms](https://www.nuget.org/packages/NanoByte.Common.EtoForms.WinForms) does the same for WinForms on Windows.
- [NanoByte.Common.EtoForms.Mac](https://www.nuget.org/packages/NanoByte.Common.EtoForms.Mac) does the same for macOS.
