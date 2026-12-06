using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;

internal sealed class Page
{
    public float WidthPoints;
    public float HeightPoints;
    public string Text;
    public readonly string PreviewPath;
    private bool editedWithJoining;

    public Page(string previewPath)
    {
        PreviewPath = previewPath;
    }

    public string GetText(bool join)
    {
        return join && !editedWithJoining ? SentenceLines.Join(Text) : Text;
    }

    public void Edit(string text, bool join)
    {
        Text = text;
        editedWithJoining = join;
    }
}

internal sealed class OcrDocument : IDisposable
{
    private readonly string previewDirectory = Path.Combine(Path.GetTempPath(), "pdftextsave-" + Guid.NewGuid().ToString("N"));
    public readonly List<Page> Pages = new List<Page>();

    public Page AddPage(byte[] image)
    {
#if PORTABLE_DESKTOP
        if (Pages.Count == 0)
        {
            if (OperatingSystem.IsWindows()) Directory.CreateDirectory(previewDirectory);
            else Directory.CreateDirectory(previewDirectory,
                UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
        }
#else
        Directory.CreateDirectory(previewDirectory);
#endif
        string name = Pages.Count.ToString(CultureInfo.InvariantCulture) + ".image";
        var page = new Page(Path.Combine(previewDirectory, name));
        File.WriteAllBytes(page.PreviewPath, image);
        Pages.Add(page);
        return page;
    }

    public void Dispose()
    {
        try { Directory.Delete(previewDirectory, true); }
        catch (IOException) { } // The directory may not exist if rendering stopped before the first page.
        catch (UnauthorizedAccessException) { }
    }
}
