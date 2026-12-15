# NanoByte.Common.EtoForms.WinForms

**NanoByte.Common.EtoForms.WinForms** builds upon [NanoByte.Common.EtoForms](https://www.nuget.org/packages/NanoByte.Common.EtoForms) and adds native Windows Forms implementations and styling for its controls.

Call `ApplyNanoByte()` on the platform before creating any controls:

```csharp
using NanoByte.Common;

using var app = new Application(new Eto.WinForms.Platform().ApplyNanoByte());
```

[API documentation](https://common.nano-byte.net/)

## Related packages

- [NanoByte.Common.EtoForms.Gtk](https://www.nuget.org/packages/NanoByte.Common.EtoForms.Gtk) does the same for GTK on Linux.
- [NanoByte.Common.EtoForms.Mac](https://www.nuget.org/packages/NanoByte.Common.EtoForms.Mac) does the same for macOS.
