// Copyright Bastian Eicher
// Licensed under the MIT License

using Eto;
using Eto.Forms;

namespace NanoByte.Common.Samples.EtoForms;

public static class Program
{
    [STAThread]
    public static void Main()
    {
        using var app = new Application(CreatePlatform());
        app.Run(new MainForm());
    }

    private static Platform CreatePlatform()
#if WINFORMS
        => new Eto.WinForms.Platform().ApplyNanoByte();
#elif MAC
        => new Eto.Mac.Platform().ApplyNanoByte();
#elif GTK
        => new Eto.GtkSharp.Platform().ApplyNanoByte();
#else
        => Platform.Detect;
#endif
}
