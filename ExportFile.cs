using System;
using System.Collections.Generic;
using System.IO;
using System.Text;

internal static class ExportFile
{
    public static void SaveText(string path, IList<Page> pages, bool joinSentenceLines)
    {
        Write(path, ".txt", stream =>
        {
            using (var writer = new StreamWriter(stream, new UTF8Encoding(false)))
            {
                for (int index = 0; index < pages.Count; index++)
                {
                    if (index > 0) writer.Write("\r\n\r\n");
                    writer.Write(pages[index].GetText(joinSentenceLines).Replace("\r\n", "\n").Replace('\r', '\n').Replace("\n", "\r\n"));
                }
            }
        });
    }

    public static void Write(string path, string extension, Action<Stream> write, bool replace = true)
    {
        if (!String.Equals(Path.GetExtension(path), extension, StringComparison.OrdinalIgnoreCase))
            throw new ArgumentException("Choose a file name ending in " + extension + ".");

        string temporary = Path.Combine(Path.GetDirectoryName(Path.GetFullPath(path)),
            ".pdftextsave-" + Guid.NewGuid().ToString("N") + ".tmp");
        try
        {
            using (var file = new FileStream(temporary, FileMode.CreateNew, FileAccess.Write, FileShare.None))
                write(file);

            if (replace && File.Exists(path))
                File.Replace(temporary, path, null);
            else
                File.Move(temporary, path);
        }
        finally
        {
            if (File.Exists(temporary)) File.Delete(temporary);
        }
    }
}
