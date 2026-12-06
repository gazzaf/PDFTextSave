using System;
using System.Threading;
using SkiaSharp;
using UglyToad.PdfPig;
using UglyToad.PdfPig.Rendering.Skia;

internal sealed class PdfRasterSource : IDisposable
{
    private readonly PdfDocument pdf;
    private readonly float scale;
    private const int MaxImageDimension = 10000;

    public int PageCount { get { return pdf.NumberOfPages; } }

    public void SetPrintSize(int pageNumber, Page page)
    {
        var size = pdf.GetPageSize(pageNumber);
        page.WidthPoints = (float)size.Width;
        page.HeightPoints = (float)size.Height;
    }

    public PdfRasterSource(string path, bool finePrint)
    {
        scale = (finePrint ? 600f : 300f) / 72f;
        pdf = PdfDocument.Open(path, SkiaRenderingParsingOptions.Instance);
        try
        {
            pdf.AddSkiaPageFactory();
        }
        catch
        {
            pdf.Dispose();
            throw;
        }
    }

    // PdfPig and Skia share document-level rendering state. Call this serially.
    public byte[] Render(int pageNumber, CancellationToken cancellation)
    {
        var size = pdf.GetPageSize(pageNumber);
        if (size.Width <= 0 || size.Height <= 0)
            throw new InvalidOperationException("The PDF contains a page with invalid dimensions.");
        float factor = Math.Min(scale, MaxImageDimension / (float)Math.Max(size.Width, size.Height));
        int width = (int)Math.Ceiling(size.Width * factor);
        int height = (int)Math.Ceiling(size.Height * factor);
        using (var picture = pdf.GetPageAsSKPicture(pageNumber, cancellation))
        using (var bitmap = new SKBitmap(width, height))
        using (var canvas = new SKCanvas(bitmap))
        {
            canvas.Clear(SKColors.White);
            canvas.Scale(factor);
            canvas.DrawPicture(picture);
            canvas.Flush();
            using (var image = SKImage.FromBitmap(bitmap))
            using (var encoded = image.Encode(SKEncodedImageFormat.Png, 100))
                return encoded.ToArray();
        }
    }

    public void Dispose()
    {
        pdf.Dispose();
    }
}
