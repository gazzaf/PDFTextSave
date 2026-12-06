using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Platform;
using Avalonia.Platform.Storage;
using Avalonia.Threading;

namespace PDFTextSave.Desktop;

internal sealed partial class MainWindow : Window
{
    private static readonly FilePickerFileType SourceType = new("PDF or page image")
    {
        Patterns = ["*.pdf", "*.png", "*.jpg", "*.jpeg", "*.bmp"],
        AppleUniformTypeIdentifiers = ["com.adobe.pdf", "public.png", "public.jpeg", "com.microsoft.bmp"],
        MimeTypes = ["application/pdf", "image/png", "image/jpeg", "image/bmp"]
    };

    private readonly Cursor openHand;
    private readonly Cursor closedHand;
    private OcrDocument document;
    private Bitmap bitmap;
    private CancellationTokenSource operation;
    private string sourcePath;
    private int currentPage;
    private bool showingDocument;
    private bool unsavedEdits;
    private bool closeAfterWork;
    private bool confirmingEditDiscard;
    private string displayedText = string.Empty;
    private double wheelDelta;
    private IPointer panPointer;
    private Point panStart;
    private Vector panOffset;
    private IReadOnlyList<Page> Pages => document?.Pages ?? (IReadOnlyList<Page>)Array.Empty<Page>();
    private bool Join => JoinLines.IsChecked == true;
    private bool Fit => Zoom.Value <= Zoom.Minimum;

    public MainWindow() : this(null) { }

    public MainWindow(string initialPath)
    {
        InitializeComponent();
        using (var icon = AssetLoader.Open(new Uri("avares://PDFTextSave/Assets/AppIcon.png")))
            Icon = new WindowIcon(icon);
        openHand = LoadCursor("OpenHand");
        closedHand = LoadCursor("ClosedHand");
        AddHandler(DragDrop.DragOverEvent, DragOver);
        AddHandler(DragDrop.DropEvent, Drop);
        Preview.AddHandler(PointerWheelChangedEvent, PageWheel, RoutingStrategies.Tunnel);
        PreviewScroll.SizeChanged += (_, _) => UpdateZoom();
        Zoom.ValueChanged += (_, _) => UpdateZoom();
        PageImage.PointerPressed += StartPan;
        PageImage.PointerMoved += MovePan;
        PageImage.PointerReleased += (_, _) => EndPan();
        PageImage.PointerCaptureLost += (_, _) => EndPan();
        KeyDown += (_, e) =>
        {
            if (e.Key != Key.G || !(e.KeyModifiers.HasFlag(KeyModifiers.Control) || e.KeyModifiers.HasFlag(KeyModifiers.Meta)) || !GoToButton.IsEnabled) return;
            GoTo(this, null);
            e.Handled = true;
        };
        Closing += OnClosing;
        Closed += (_, _) =>
        {
            SetImage(null);
            document?.Dispose();
            openHand.Dispose();
            closedHand.Dispose();
        };
        UpdateActions();
        if (initialPath != null) Opened += async (_, _) => await OpenFile(initialPath);
    }

    private static Cursor LoadCursor(string name)
    {
        using var stream = AssetLoader.Open(new Uri($"avares://PDFTextSave/Assets/{name}.png"));
        using var image = new Bitmap(stream);
        return new Cursor(image, new PixelPoint(17, 17));
    }

    private async void ChooseFile(object sender, RoutedEventArgs args)
    {
        try
        {
            var files = await StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions
            {
                Title = "Choose a PDF or page image", FileTypeFilter = [SourceType, FilePickerFileTypes.All]
            });
            if (files.Count > 0 && files[0].TryGetLocalPath() is { } path) await OpenFile(path);
        }
        catch (Exception error) { await Notify("Unable to open the file", error.Message); }
    }

    private void DragOver(object sender, DragEventArgs e) => e.DragEffects = operation == null &&
        e.DataTransfer.TryGetFiles() is [var file] && IsSupported(file.TryGetLocalPath())
        ? e.DragEffects & DragDropEffects.Copy : DragDropEffects.None;

    private async void Drop(object sender, DragEventArgs e)
    {
        if (e.DataTransfer.TryGetFiles() is [var file] && file.TryGetLocalPath() is { } path)
            await OpenFile(path);
    }

    private static bool IsSupported(string path) => Path.GetExtension(path)?.ToLowerInvariant() is
        ".pdf" or ".png" or ".jpg" or ".jpeg" or ".bmp";

    internal async Task OpenFile(string file)
    {
        if (operation != null) return;
        if (!IsSupported(file) || !File.Exists(file))
        {
            await Notify("Unable to open the file", "Choose a local PDF, PNG, JPEG or BMP file.");
            return;
        }
        if (!await ConfirmDiscard()) return;
        document?.Dispose();
        document = null;
        unsavedEdits = false;
        sourcePath = Path.GetFullPath(file);
        SourceFile.Text = sourcePath;
        Zoom.Value = Zoom.Minimum;
        await Recognize();
    }

    private async void Reprocess(object sender, RoutedEventArgs args)
    {
        if (await ConfirmDiscard()) await Recognize();
    }

    private async Task Recognize()
    {
        if (operation != null || sourcePath == null) return;
        var work = new CancellationTokenSource();
        operation = work;
        showingDocument = false;
        SetImage(null);
        SetText(string.Empty);
        PageNumber.Text = "No pages";
        Status.Text = "Opening file...";
        Progress.Value = 0;
        UpdateActions();
        var path = sourcePath;
        bool fine = Converter.IsPdf(path) && FinePrint.IsChecked == true;
        bool firstVisible = false;
        int complete = 0;
        int total = 0;

        void Report()
        {
            Progress.Maximum = Math.Max(1, total);
            Progress.Value = complete;
            Status.Text = $"{(firstVisible ? "Please wait, processing all pages..." : "Processing pages...")} {complete}/{total} pages";
        }

        try
        {
            var result = await Task.Run(() => Converter.Read(path, fine, OcrEngine.Tesseract, work.Token,
                (done, count) => Dispatcher.UIThread.Post(() =>
                {
                    if (operation != work || work.IsCancellationRequested) return;
                    complete = Math.Max(complete, done);
                    total = count;
                    Report();
                }),
                (data, text, count) => Dispatcher.UIThread.Post(() =>
                {
                    if (operation != work || work.IsCancellationRequested || count < 2) return;
                    using var image = new MemoryStream(data);
                    SetImage(new Bitmap(image));
                    SetText(Join ? SentenceLines.Join(text) : text);
                    PageNumber.Text = $"Page 1 of {count}";
                    firstVisible = true;
                    complete = Math.Max(1, complete);
                    total = count;
                    Report();
                    UpdateActions();
                })), work.Token);
            if (work.IsCancellationRequested)
            {
                result.Dispose();
                work.Token.ThrowIfCancellationRequested();
            }
            document?.Dispose();
            document = result;
            unsavedEdits = false;
            ShowPage(0);
            Progress.Maximum = Pages.Count;
            Progress.Value = Pages.Count;
            int blankCount = Pages.Count(page => string.IsNullOrWhiteSpace(page.Text));
            Status.Text = blankCount == 0 ? "Review the text before saving." :
                $"No text recognised on {blankCount} of {Pages.Count} pages. Review before saving.";
        }
        catch (OperationCanceledException) { RestoreReview("Recognition cancelled."); }
        catch (Exception error)
        {
            RestoreReview("Unable to recognise this file.");
            if (!closeAfterWork) await Notify("Unable to recognise this file", error.Message);
        }
        finally { FinishWork(work); }
    }

    private void RestoreReview(string message)
    {
        Status.Text = message;
        Progress.Value = 0;
        if (Pages.Count > 0) ShowPage(Math.Min(currentPage, Pages.Count - 1));
        else
        {
            SetImage(null);
            SetText(string.Empty);
            PageNumber.Text = "No pages";
        }
    }

    private void FinishWork(CancellationTokenSource work)
    {
        operation = null;
        work.Dispose();
        UpdateActions();
        if (closeAfterWork) Close();
    }

    private void UpdateActions()
    {
        bool busy = operation != null;
        bool isPdf = sourcePath != null && Converter.IsPdf(sourcePath);
        bool review = !busy && showingDocument;
        ChooseButton.IsEnabled = !busy;
        FinePrint.IsEnabled = !busy && (sourcePath == null || isPdf);
        ReprocessButton.IsEnabled = !busy && sourcePath != null;
        CancelButton.IsEnabled = busy;
        TextButton.IsEnabled = WordButton.IsEnabled = JpegButton.IsEnabled = JoinLines.IsEnabled = review;
        PrintButton.IsEnabled = review && isPdf;
        PreviousButton.IsEnabled = review && currentPage > 0;
        NextButton.IsEnabled = review && currentPage < Pages.Count - 1;
        GoToButton.IsEnabled = review && Pages.Count > 1;
        Recognised.IsReadOnly = !review;
        Zoom.IsEnabled = bitmap != null;
    }

    private void CancelWork(object sender, RoutedEventArgs args) => operation?.Cancel();

    private async Task<bool> ConfirmDiscard() => !unsavedEdits || await Confirm("Discard unsaved text edits?",
        "Continuing will discard the edits in the recognised text pane.", "Discard edits");

    private async void OnClosing(object sender, WindowClosingEventArgs args)
    {
        if (operation != null)
        {
            args.Cancel = true;
            closeAfterWork = true;
            operation.Cancel();
        }
        else if (unsavedEdits && !confirmingEditDiscard)
        {
            args.Cancel = true;
            if (await ConfirmDiscard())
            {
                confirmingEditDiscard = true;
                Close();
            }
        }
    }

    private void ShowPage(int index)
    {
        if (index < 0 || index >= Pages.Count) return;
        var page = Pages[index];
        using (var stream = File.OpenRead(page.PreviewPath)) SetImage(new Bitmap(stream));
        currentPage = index;
        SetText(page.GetText(Join));
        showingDocument = true;
        wheelDelta = 0;
        PageNumber.Text = $"Page {index + 1} of {Pages.Count}";
        UpdateActions();
    }

    private void Previous(object sender, RoutedEventArgs args) => ShowPage(currentPage - 1);
    private void Next(object sender, RoutedEventArgs args) => ShowPage(currentPage + 1);

    private async void GoTo(object sender, RoutedEventArgs args)
    {
        var value = PagePicker(currentPage + 1);
        var panel = new StackPanel { Spacing = 8 };
        panel.Children.Add(new TextBlock { Text = $"Page number (1 to {Pages.Count})" });
        panel.Children.Add(value);
        if (await Dialog("Go to page", panel, "Go", "Cancel") && value.Value is { } number)
            ShowPage((int)number - 1);
    }

    private void SetText(string text)
    {
        displayedText = text;
        Recognised.Text = text;
        Recognised.CaretIndex = 0;
    }

    private void TextEdited(object sender, TextChangedEventArgs args)
    {
        string text = Recognised.Text ?? string.Empty;
        if (operation != null || !showingDocument || text == displayedText) return;
        displayedText = text;
        Pages[currentPage].Edit(text, Join);
        unsavedEdits = true;
    }

    private void JoinChanged(object sender, RoutedEventArgs args)
    {
        if (operation == null && showingDocument) SetText(Pages[currentPage].GetText(Join));
    }

    private void WrapChanged(object sender, RoutedEventArgs args)
    {
        if (Recognised != null) Recognised.TextWrapping = WrapLines.IsChecked == true ? TextWrapping.Wrap : TextWrapping.NoWrap;
    }

    private void SetImage(Bitmap next)
    {
        EndPan();
        var old = bitmap;
        bitmap = next;
        PageImage.Source = bitmap;
        old?.Dispose();
        PreviewScroll.Offset = default;
        UpdateZoom();
    }

    private void UpdateZoom()
    {
        EndPan();
        ZoomLevel.Text = Fit ? "Fit" : $"{Math.Round(Zoom.Value)}%";
        PageImage.Cursor = bitmap != null && !Fit ? openHand : null;
        PreviewScroll.HorizontalScrollBarVisibility = PreviewScroll.VerticalScrollBarVisibility =
            bitmap == null || Fit ? ScrollBarVisibility.Disabled : ScrollBarVisibility.Auto;
        if (bitmap == null)
        {
            PageImage.Width = PageImage.Height = 0;
            return;
        }
        if (Fit) PreviewScroll.Offset = default;
        else wheelDelta = 0;
        var size = bitmap.PixelSize;
        var viewport = PreviewScroll.Bounds.Size;
        double scale = Math.Min(viewport.Width / size.Width, viewport.Height / size.Height) * Zoom.Value / Zoom.Minimum;
        PageImage.Width = size.Width * scale;
        PageImage.Height = size.Height * scale;
    }

    private void PageWheel(object sender, PointerWheelEventArgs e)
    {
        if (!Fit || !showingDocument || operation != null || Pages.Count < 2 || !Converter.IsPdf(sourcePath)) return;
        wheelDelta += e.Delta.Y;
        int steps = (int)wheelDelta;
        double remainder = wheelDelta - steps;
        int target = Math.Clamp(currentPage - steps, 0, Pages.Count - 1);
        if (target != currentPage) ShowPage(target);
        wheelDelta = remainder;
        e.Handled = true;
    }

    private void StartPan(object sender, PointerPressedEventArgs e)
    {
        if (Fit || bitmap == null || !e.GetCurrentPoint(Preview).Properties.IsLeftButtonPressed) return;
        panPointer = e.Pointer;
        panStart = e.GetPosition(Preview);
        panOffset = PreviewScroll.Offset;
        PageImage.Cursor = closedHand;
        panPointer.Capture(PageImage);
        e.Handled = true;
    }

    private void MovePan(object sender, PointerEventArgs e)
    {
        if (e.Pointer != panPointer) return;
        PreviewScroll.Offset = panOffset - (e.GetPosition(Preview) - panStart);
        e.Handled = true;
    }

    private void EndPan()
    {
        if (panPointer == null) return;
        var pointer = panPointer;
        panPointer = null;
        PageImage.Cursor = bitmap != null && !Fit ? openHand : null;
        if (pointer.Captured == PageImage) pointer.Capture(null);
    }
}
