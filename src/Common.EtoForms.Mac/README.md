# NanoByte.Common.EtoForms.Mac

**NanoByte.Common.EtoForms.Mac** builds upon [NanoByte.Common.EtoForms](https://www.nuget.org/packages/NanoByte.Common.EtoForms) and adds native macOS implementations and styling for its controls.

Call `ApplyNanoByte()` on the platform before creating any controls:

```csharp
using NanoByte.Common;

using var app = new Application(new Eto.Mac.Platform().ApplyNanoByte());
```

[API documentation](https://common.nano-byte.net/)

## Related packages

- [NanoByte.Common.EtoForms.WinForms](https://www.nuget.org/packages/NanoByte.Common.EtoForms.WinForms) does the same for WinForms on Windows.
- [NanoByte.Common.EtoForms.Gtk](https://www.nuget.org/packages/NanoByte.Common.EtoForms.Gtk) does the same for GTK on Linux.
