using Avalonia;
using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Platform.Storage;

namespace PDFTextSave.Desktop;

internal sealed partial class MainWindow
{
    private async void SaveText(object sender, RoutedEventArgs args) => await SaveTextDocument(false);
    private async void SaveWord(object sender, RoutedEventArgs args) => await SaveTextDocument(true);

    private async Task SaveTextDocument(bool asWord)
    {
        string extension = asWord ? "docx" : "txt";
        string description = asWord ? "Word document" : "Text file";
        try
        {
            string destination = await PickSaveFile("Save " + description.ToLowerInvariant(), description,
                Path.GetFileNameWithoutExtension(sourcePath) + " - editable." + extension, extension);
            if (destination == null) return;
            var pages = document.Pages;
            bool join = Join;
            await RunOutput("Saving " + description.ToLowerInvariant() + "...", token =>
            {
                if (asWord) WordDocument.Save(destination, pages, join);
                else ExportFile.SaveText(destination, pages, join);
                return "Saved " + Path.GetFileName(destination);
            }, () => unsavedEdits = false);
        }
        catch (Exception error) { await Notify("Unable to save the file", error.Message); }
    }

    private async void SaveJpeg(object sender, RoutedEventArgs args)
    {
        try
        {
            var range = await PickPages();
            if (range == null) return;
            var (start, end) = range.Value;
            var pages = document.Pages;
            var destinations = new List<string>();
            bool single = start == end;
            if (single)
            {
                string path = await PickSaveFile("Save JPEG image", "JPEG image", RasterOutput.JpegName(sourcePath, start, pages.Count), "jpg", "jpeg");
                if (path == null) return;
                if (string.Equals(Path.GetFullPath(path), sourcePath, OperatingSystem.IsMacOS() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal))
                    throw new IOException("Choose a different name or folder to keep the source image.");
                destinations.Add(path);
            }
            else
            {
                var folders = await StorageProvider.OpenFolderPickerAsync(new FolderPickerOpenOptions { Title = "Choose a folder for the numbered JPEG files" });
                if (folders.FirstOrDefault()?.TryGetLocalPath() is not { } folder) return;
                for (int number = start; number <= end; number++)
                    destinations.Add(Path.Combine(folder, RasterOutput.JpegName(sourcePath, number, pages.Count)));
                if (destinations.Any(path => File.Exists(path) || Directory.Exists(path)))
                    throw new IOException("That folder already contains matching file names. Choose another folder.");
            }

            IProgress<int> updates = new Progress<int>(count =>
            {
                if (operation == null) return;
                Progress.Maximum = destinations.Count;
                Progress.Value = count;
                Status.Text = $"Saving JPEG files... {count}/{destinations.Count} pages";
            });
            await RunOutput($"Saving JPEG files... 0/{destinations.Count} pages", token =>
            {
                for (int i = 0; i < destinations.Count; i++)
                {
                    token.ThrowIfCancellationRequested();
                    RasterOutput.SaveJpeg(pages[start - 1 + i], destinations[i], single);
                    updates.Report(i + 1);
                }
                return single ? "Saved " + Path.GetFileName(destinations[0]) : $"Saved {destinations.Count} JPEG files.";
            });
        }
        catch (Exception error) { await Notify("Unable to save JPEG files", error.Message); }
    }

    private async void PrintPdf(object sender, RoutedEventArgs args)
    {
        if (!await Confirm("Print PDF", $"Send {Pages.Count} rendered pages to the system's default printer?", "Print")) return;
        var pages = document.Pages;
        string jobName = Path.GetFileNameWithoutExtension(sourcePath);
        await RunOutput("Preparing rendered pages for printing...", token =>
        {
            RasterPrint.SendToDefaultPrinter(jobName, pages, token);
            return "Sent to the default printer.";
        });
    }

    private async Task RunOutput(string message, Func<CancellationToken, string> write, Action onSaved = null)
    {
        if (operation != null) return;
        var work = new CancellationTokenSource();
        operation = work;
        UpdateActions();
        Status.Text = message;
        Progress.Value = 0;
        try
        {
            Status.Text = await Task.Run(() => write(work.Token), work.Token);
            Progress.Value = Progress.Maximum;
            onSaved?.Invoke();
        }
        catch (OperationCanceledException) { Status.Text = "Operation cancelled."; }
        catch (Exception error)
        {
            Status.Text = "Unable to finish the operation.";
            if (!closeAfterWork) await Notify("Unable to finish the operation", error.Message);
        }
        finally { FinishWork(work); }
    }

    private async Task<string> PickSaveFile(string title, string description, string name, params string[] extensions)
    {
        var file = await StorageProvider.SaveFilePickerAsync(new FilePickerSaveOptions
        {
            Title = title,
            DefaultExtension = extensions[0],
            SuggestedFileName = name,
            FileTypeChoices = [new FilePickerFileType(description) { Patterns = extensions.Select(ext => "*." + ext).ToArray() }]
        });
        if (file == null) return null;
        return file.TryGetLocalPath() ?? throw new IOException("Choose a destination on this computer.");
    }

    private NumericUpDown PagePicker(int value) => new()
    {
        Minimum = 1, Maximum = Pages.Count, Value = value, Increment = 1, FormatString = "0", Width = 116
    };

    private async Task<(int, int)?> PickPages()
    {
        var current = new RadioButton { Content = $"Current page ({currentPage + 1})", GroupName = "JPEG pages", IsChecked = true };
        var all = new RadioButton { Content = $"All pages ({Pages.Count})", GroupName = "JPEG pages" };
        var range = new RadioButton { Content = "Page range", GroupName = "JPEG pages" };
        var from = PagePicker(currentPage + 1);
        var to = PagePicker(Pages.Count);
        var fields = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8, IsEnabled = false };
        fields.Children.AddRange([from, new TextBlock { Text = "to", VerticalAlignment = VerticalAlignment.Center }, to]);
        range.IsCheckedChanged += (_, _) => fields.IsEnabled = range.IsChecked == true;
        var panel = new StackPanel { Spacing = 6 };
        panel.Children.AddRange([current, all, range, fields]);
        if (!await Dialog("Save JPEG pages", panel, "Continue", "Cancel")) return null;
        if (current.IsChecked == true) return (currentPage + 1, currentPage + 1);
        if (all.IsChecked == true) return (1, Pages.Count);
        if (from.Value == null || to.Value == null || from.Value > to.Value)
        {
            await Notify("Invalid page range", "Enter a first page at or before the last page.");
            return null;
        }
        return ((int)from.Value, (int)to.Value);
    }

    private async void About(object sender, RoutedEventArgs args) => await Notify("About PDFTextSave",
        "PDFTextSave can recover copyable text and print pages even when the PDF's permissions restrict copying or printing. " +
        "It uses offline OCR to recognise text and renders page images for printing. The app must be able to open the PDF for viewing.\n\n" +
        "• Open or drop a PDF or page image to start OCR automatically.\n" +
        "• Compare and edit recognised text beside the source page.\n" +
        "• Save text as TXT or Word (.docx).\n" +
        "• Export selected pages as JPEGs or print rendered PDF pages.\n\n" +
        "Thanks to PdfPig, SkiaSharp and HarfBuzz for rendering, Tesseract and Leptonica for OCR, and Avalonia for the desktop interface.\n\n" +
        "PDFTextSave is released under the MIT License. See LICENSE.txt for the full terms.");

    private Task<bool> Notify(string title, string message) => Dialog(title, Message(message), "OK");
    private Task<bool> Confirm(string title, string message, string action) => Dialog(title, Message(message), action, "Cancel");
    private static TextBlock Message(string message) => new() { Text = message, TextWrapping = TextWrapping.Wrap };

    private Task<bool> Dialog(string title, Control body, string action, string cancel = null)
    {
        var dialog = new Window
        {
            Title = title, Width = 510, SizeToContent = SizeToContent.Height, CanResize = false, ShowInTaskbar = false,
            WindowStartupLocation = WindowStartupLocation.CenterOwner
        };
        var buttons = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, Spacing = 8 };
        if (cancel != null)
        {
            var cancelButton = new Button { Content = cancel, IsCancel = true };
            cancelButton.Click += (_, _) => dialog.Close(false);
            buttons.Children.Add(cancelButton);
        }
        var accept = new Button { Content = action, IsDefault = cancel == null || body is StackPanel };
        accept.Click += (_, _) => dialog.Close(true);
        buttons.Children.Add(accept);
        var layout = new StackPanel { Margin = new Thickness(18), Spacing = 16 };
        layout.Children.AddRange([body, buttons]);
        dialog.Content = layout;
        return dialog.ShowDialog<bool>(this);
    }
}
