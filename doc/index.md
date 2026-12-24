---
title: Home
---

# NanoByte.Common

This website documents the [API](xref:NanoByte.Common) of the NanoByte.Common NuGet packages.

**[NanoByte.Common](https://www.nuget.org/packages/NanoByte.Common/)** provides various utility classes and data structures with an emphasis on:

- integration with [native Windows, macOS and Linux features](xref:NanoByte.Common.Native),
- [network](xref:NanoByte.Common.Net) and [disk](xref:NanoByte.Common.Storage) IO,
- [advanced collections](xref:NanoByte.Common.Collections) and
- [undo/redo logic](xref:NanoByte.Common.Undo).

**[NanoByte.Common.AnsiCli](https://www.nuget.org/packages/NanoByte.Common.AnsiCli/)** adds ANSI console output. Powered by [Spectre.Console](https://github.com/spectresystems/spectre.console).

**[NanoByte.Common.WinForms](https://www.nuget.org/packages/NanoByte.Common.WinForms/)** adds various Windows Forms controls with an emphasis on:

- [progress reporting](xref:NanoByte.Common.Tasks) and
- [data binding](xref:NanoByte.Common.Controls).

**[NanoByte.Common.EtoForms](https://www.nuget.org/packages/NanoByte.Common.EtoForms/)** adds cross-platform GUI controls powered by [Eto.Forms](https://github.com/picoe/Eto).

**[NanoByte.Common.EtoForms.WinForms](https://www.nuget.org/packages/NanoByte.Common.EtoForms.WinForms/)**, **[NanoByte.Common.EtoForms.Gtk](https://www.nuget.org/packages/NanoByte.Common.EtoForms.Gtk/)** and **[NanoByte.Common.EtoForms.Mac](https://www.nuget.org/packages/NanoByte.Common.EtoForms.Mac/)** add native implementations and styling for these controls on each platform.

## Dependencies

```mermaid
flowchart TD
    ansi_cli[NanoByte.Common.AnsiCli] --> common
    etoforms_winforms[NanoByte.Common.EtoForms.WinForms] --> winforms
    etoforms_winforms --> etoforms
    etoforms_gtk[NanoByte.Common.EtoForms.Gtk] --> etoforms
    etoforms_mac[NanoByte.Common.EtoForms.Mac] --> etoforms
    winforms[NanoByte.Common.WinForms] --> common
    etoforms[NanoByte.Common.EtoForms] --> common
    common[NanoByte.Common]
```
