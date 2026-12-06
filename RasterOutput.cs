using System;
using System.Collections.Generic;
#if !PORTABLE_DESKTOP
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Printing;
#endif
using System.Globalization;
using System.IO;
using SkiaSharp;

internal static class RasterOutput
{
    public static string JpegName(string sourcePath, int pageNumber, int pageCount)
    {
        int digits = Math.Max(3, pageCount.ToString(CultureInfo.InvariantCulture).Length);
        return Path.GetFileNameWithoutExtension(sourcePath) + " - page " +
            pageNumber.ToString("D" + digits, CultureInfo.InvariantCulture) + ".jpg";
    }

    public static void SaveJpeg(Page page, string destination, bool replace)
    {
        string extension = Path.GetExtension(destination);
        if (!String.Equals(extension, ".jpg", StringComparison.OrdinalIgnoreCase) &&
            !String.Equals(extension, ".jpeg", StringComparison.OrdinalIgnoreCase))
            throw new ArgumentException("Choose a file name ending in .jpg or .jpeg.");

        ExportFile.Write(destination, extension, output =>
        {
            using (var input = File.OpenRead(page.PreviewPath))
            using (var bitmap = SKBitmap.Decode(input))
            {
                if (bitmap == null) throw new InvalidDataException("The cached page image could not be read.");
                using (var jpeg = bitmap.Encode(SKEncodedImageFormat.Jpeg, 95))
                {
                    if (jpeg == null) throw new InvalidDataException("The page could not be encoded as JPEG.");
                    jpeg.SaveTo(output);
                }
            }
        }, replace);
    }

#if !PORTABLE_DESKTOP
    public static PrintDocument CreatePrintDocument(string name, IList<Page> pages)
    {
        if (pages.Count == 0) throw new ArgumentException("Open a PDF before printing.");
        var job = new PrintDocument { DocumentName = name };
        try
        {
            using (var stream = File.OpenRead(pages[0].PreviewPath))
            using (var image = Image.FromStream(stream))
                job.DefaultPageSettings.Landscape = image.Width > image.Height;
            job.DefaultPageSettings.Margins = new Margins(25, 25, 25, 25);
        }
        catch
        {
            job.Dispose();
            throw;
        }

        int index = 0;
        job.BeginPrint += (sender, e) => index = 0;
        job.PrintPage += (sender, e) => {
            using (var stream = File.OpenRead(pages[index].PreviewPath))
            using (var image = Image.FromStream(stream))
            {
                RectangleF printable = e.PageSettings.PrintableArea;
                var area = RectangleF.Intersect(printable, e.MarginBounds);
                area.Offset(-printable.Left, -printable.Top);
                if (area.Width <= 0 || area.Height <= 0)
                    throw new InvalidOperationException("The selected paper and margins leave no printable area.");

                e.Graphics.InterpolationMode = InterpolationMode.HighQualityBicubic;
                e.Graphics.DrawImage(image, FitPage(image.Size, area));
            }
            e.HasMorePages = ++index < pages.Count;
        };
        return job;
    }

    private static RectangleF FitPage(Size image, RectangleF area)
    {
        float scale = Math.Min(area.Width / image.Width, area.Height / image.Height);
        float width = image.Width * scale;
        float height = image.Height * scale;
        return new RectangleF(area.Left + (area.Width - width) / 2,
            area.Top + (area.Height - height) / 2, width, height);
    }
#endif
}
