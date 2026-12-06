using UglyToad.PdfPig;

internal static class SmokeTest
{
    // Used to verify the published runtime and native dependencies without opening a window.
    public static int Run(string path, string output)
    {
        try
        {
            Directory.CreateDirectory(output);
            using var document = Converter.Read(path, false, OcrEngine.Tesseract, CancellationToken.None,
                (done, count) => Console.WriteLine($"OCR {done}/{count}"), (_, _, _) => { });
            var pages = document.Pages;
            if (pages.Any(page => string.IsNullOrWhiteSpace(page.Text)))
                throw new InvalidDataException("At least one test page did not produce text.");
            ExportFile.SaveText(Path.Combine(output, "recognised.txt"), pages, false);
            WordDocument.Save(Path.Combine(output, "recognised.docx"), pages, true);
            RasterOutput.SaveJpeg(pages[0], Path.Combine(output, "page.jpg"), true);
            if (Converter.IsPdf(path))
            {
                var printPath = Path.Combine(output, "print.pdf");
                using (var file = File.Create(printPath)) RasterPrint.WritePdf(file, pages, CancellationToken.None);
                using var pdf = PdfDocument.Open(printPath);
                if (pdf.NumberOfPages != pages.Count || pdf.GetPages().Any(page => page.GetImages().Count() != 1 || page.Letters.Count != 0))
                    throw new InvalidDataException("The print PDF did not preserve the expected raster pages.");
            }
            return 0;
        }
        catch (Exception error)
        {
            Console.Error.WriteLine(error);
            return 1;
        }
    }
}
