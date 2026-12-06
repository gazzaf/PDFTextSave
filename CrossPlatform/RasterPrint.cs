using System.ComponentModel;
using System.Diagnostics;
using SkiaSharp;

internal static class RasterPrint
{
    public static void WritePdf(Stream output, IReadOnlyList<Page> pages, CancellationToken cancellationToken)
    {
        using var document = SKDocument.CreatePdf(output);
        foreach (var page in pages)
        {
            cancellationToken.ThrowIfCancellationRequested();
            using var image = SKImage.FromEncodedData(page.PreviewPath)
                ?? throw new InvalidDataException("The cached page image could not be read.");
            var canvas = document.BeginPage(page.WidthPoints, page.HeightPoints);
            canvas.DrawImage(image, SKRect.Create(page.WidthPoints, page.HeightPoints), SKSamplingOptions.Default);
            document.EndPage();
        }
        document.Close();
    }

    public static void SendToDefaultPrinter(string title, IReadOnlyList<Page> pages, CancellationToken cancellationToken)
    {
        string path = Path.Combine(Path.GetTempPath(), "pdftextsave-print-" + Guid.NewGuid().ToString("N") + ".pdf");
        try
        {
            var options = new FileStreamOptions { Mode = FileMode.CreateNew, Access = FileAccess.Write };
            if (!OperatingSystem.IsWindows()) options.UnixCreateMode = UnixFileMode.UserRead | UnixFileMode.UserWrite;
            using (var output = new FileStream(path, options)) WritePdf(output, pages, cancellationToken);
            cancellationToken.ThrowIfCancellationRequested();
            var command = new ProcessStartInfo(OperatingSystem.IsMacOS() ? "/usr/bin/lp" : "lp")
            {
                UseShellExecute = false, RedirectStandardOutput = true, RedirectStandardError = true,
                ArgumentList = { "-t", title, "-o", "fit-to-page", "--", path }
            };
            using var job = StartPrintCommand(command);
            var outputText = job.StandardOutput.ReadToEndAsync();
            var errorText = job.StandardError.ReadToEndAsync();
            using (cancellationToken.Register(() => Converter.Stop(job))) job.WaitForExit();
            cancellationToken.ThrowIfCancellationRequested();
            if (job.ExitCode != 0)
            {
                string details = errorText.GetAwaiter().GetResult().Trim();
                throw new IOException(details.Length == 0 ? "The printing system rejected the job." : details);
            }
            outputText.GetAwaiter().GetResult();
        }
        finally { File.Delete(path); }
    }

    private static Process StartPrintCommand(ProcessStartInfo command)
    {
        try { return Process.Start(command); }
        catch (Win32Exception error)
        {
            throw new InvalidOperationException("The CUPS print command (lp) could not be started. Check your system printing setup.", error);
        }
    }
}
