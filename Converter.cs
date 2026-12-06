using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Threading;
using System.Threading.Tasks;

internal enum OcrEngine
{
    Tesseract,
    Windows
}

internal static class Converter
{
    private const int MaxOcrWorkers = 4;

    public static bool IsPdf(string source)
    {
        return String.Equals(Path.GetExtension(source), ".pdf", StringComparison.OrdinalIgnoreCase);
    }

    public static OcrDocument Read(string path, bool finePrint, OcrEngine engine,
        CancellationToken cancellation, Action<int, int> progress, Action<byte[], string, int> firstPageReady)
    {
#if PORTABLE_DESKTOP
        var tesseract = new TesseractOcr();
#else
        var tesseract = engine == OcrEngine.Tesseract ? new TesseractOcr() : null;
#endif
        var document = new OcrDocument();
        var pending = new List<Task>(MaxOcrWorkers);
        int completed = 0;
        try
        {
            using (var stopWork = CancellationTokenSource.CreateLinkedTokenSource(cancellation))
            using (var pdf = IsPdf(path) ? new PdfRasterSource(path, finePrint) : null)
#if !PORTABLE_DESKTOP
            using (var windows = tesseract == null ? new WindowsOcr(stopWork.Token) : null)
#endif
            {
                int count = pdf == null ? 1 : pdf.PageCount;
                if (count == 0) throw new InvalidOperationException("The PDF contains no pages.");
                progress(0, count);
                try
                {
                    for (int number = 1; number <= count; number++)
                    {
                        if (pending.Count == MaxOcrWorkers)
                        {
                            FinishPage(pending, stopWork.Token);
                            progress(++completed, count);
                        }
                        stopWork.Token.ThrowIfCancellationRequested();
                        byte[] image = pdf == null ? File.ReadAllBytes(path) : pdf.Render(number, stopWork.Token);
                        // Register the page in PDF order before starting its OCR task.
                        var page = document.AddPage(image);
                        if (pdf != null) pdf.SetPrintSize(number, page);
                        bool first = number == 1;
#if !PORTABLE_DESKTOP
                        if (tesseract == null)
                        {
                            page.Text = windows.Recognize(image);
                            if (first) firstPageReady(image, page.Text, count);
                            progress(++completed, count);
                        }
                        else
#endif
                        {
                            pending.Add(Task.Run(() =>
                            {
                                page.Text = tesseract.Recognize(image, stopWork.Token);
                                if (first) firstPageReady(image, page.Text, count);
                            }, stopWork.Token));
                        }
                    }
                    while (pending.Count > 0)
                    {
                        FinishPage(pending, stopWork.Token);
                        progress(++completed, count);
                    }
                    cancellation.ThrowIfCancellationRequested();
                }
                catch
                {
                    stopWork.Cancel();
                    try { Task.WaitAll(pending.ToArray()); }
                    catch (AggregateException) { } // Preserve the original error once every worker has stopped.
                    cancellation.ThrowIfCancellationRequested();
                    throw;
                }
            }
            return document;
        }
        catch
        {
            document.Dispose();
            throw;
        }
    }

    private static void FinishPage(List<Task> pending, CancellationToken cancellation)
    {
        int index = Task.WaitAny(pending.ToArray(), cancellation);
        var finished = pending[index];
        pending.RemoveAt(index);
        finished.GetAwaiter().GetResult();
    }

    internal static void Stop(Process worker)
    {
        try { if (!worker.HasExited) worker.Kill(); }
        catch (InvalidOperationException) { }
        catch (System.ComponentModel.Win32Exception) { }
    }
}
