using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Reflection;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;

[assembly: AssemblyTitle("PDFTextSave")]
[assembly: AssemblyProduct("PDFTextSave")]

internal static class Program
{
    internal const string AppName = "PDFTextSave";

    [STAThread]
    private static void Main(string[] args)
    {
        Application.EnableVisualStyles();
        Application.SetCompatibleTextRenderingDefault(false);
        Application.Run(new MainWindow(args.Length == 1 && File.Exists(args[0]) ? Path.GetFullPath(args[0]) : null));
    }
}

internal sealed class MainWindow : Form, IMessageFilter
{
    private const int MouseWheelMessage = 0x020A;
    private const int WheelDeltaPerNotch = 120;
    private const int FitZoom = 100;
    private const int MaxZoom = 600;

    private readonly Button open = new Button { Text = "Choose file", AutoSize = true };
    private readonly TextBox path = new TextBox { ReadOnly = true, Dock = DockStyle.Fill, AccessibleName = "Source file" };
    private readonly CheckBox finePrint = new CheckBox { Text = "Fine print (600 DPI)", AutoSize = true, Margin = new Padding(0, 8, 6, 0) };
    private readonly ComboBox engineChoice = new ComboBox {
        AccessibleName = "OCR engine", DropDownStyle = ComboBoxStyle.DropDownList,
        Width = 150, Margin = new Padding(0, 5, 8, 0)
    };
    private readonly Button convert = new Button { Text = "Reprocess PDF", AutoSize = true, Enabled = false };
    private readonly Button cancel = new Button { Text = "Cancel", AutoSize = true, Enabled = false };
    private readonly Button saveWord = new Button { Text = "Save Word document", AutoSize = true, Enabled = false };
    private readonly Button saveText = new Button { Text = "Save Text File", AutoSize = true, Enabled = false };
    private readonly Button saveJpeg = new Button { Text = "Save JPEG...", AutoSize = true, Enabled = false };
    private readonly Button printPdf = new Button { Text = "Print PDF...", AutoSize = true, Enabled = false };
    private readonly Button previous = new Button { Text = "< Previous", AutoSize = true, Enabled = false };
    private readonly Button next = new Button { Text = "Next >", AutoSize = true, Enabled = false };
    private readonly Button goToPage = new Button { Text = "Go to page...", AutoSize = true, Enabled = false };
    private readonly TrackBar zoom = new TrackBar {
        AccessibleName = "Source page zoom", Minimum = FitZoom, Maximum = MaxZoom, Value = FitZoom,
        SmallChange = 25, LargeChange = 50, TickStyle = TickStyle.None, AutoSize = false,
        Size = new Size(130, 28), Margin = new Padding(2, 3, 0, 0), Enabled = false
    };
    private readonly Label zoomLevel = new Label { Text = "Fit", AutoSize = true, Margin = new Padding(4, 9, 0, 0) };
    private readonly CheckBox joinLines = new CheckBox { Text = "Remove hard wrap", AutoSize = true, Margin = new Padding(0, 0, 12, 2) };
    private readonly CheckBox wordWrap = new CheckBox { Text = "Virtual line wrap", AutoSize = true, Checked = true, Margin = new Padding(0, 0, 0, 2) };
    private readonly Label pageNumber = new Label { Text = "No pages", AutoSize = true, Margin = new Padding(8, 9, 8, 0) };
    private readonly Label status = new Label { Text = "Drop a PDF or page image here, or choose a file.", Dock = DockStyle.Fill, TextAlign = ContentAlignment.MiddleLeft, AutoEllipsis = true };
    private readonly ProgressBar progress = new ProgressBar { Dock = DockStyle.Fill, Height = 6, Margin = Padding.Empty };
    private readonly TableLayoutPanel reviewOptions = new TableLayoutPanel {
        AutoSize = true, Dock = DockStyle.Fill, ColumnCount = 2,
        Margin = new Padding(0, 0, 0, 8), Enabled = false
    };
    private readonly ToolTip tips = new ToolTip { ShowAlways = true };
    private readonly Panel canvas = new Panel { Dock = DockStyle.Fill, AutoScroll = true, BackColor = Color.FromArgb(231, 235, 240) };
    private readonly PictureBox picture = new PictureBox { AccessibleName = "Source page image", Dock = DockStyle.Fill, SizeMode = PictureBoxSizeMode.Zoom };
    private readonly TextBox recognized = new TextBox {
        AccessibleName = "Editable recognized text", Dock = DockStyle.Fill, Multiline = true,
        ScrollBars = ScrollBars.Vertical, WordWrap = true, AcceptsReturn = true, Enabled = false
    };
    private OcrDocument document;
    private IList<Page> Pages { get { return document == null ? (IList<Page>)Array.Empty<Page>() : document.Pages; } }
    private CancellationTokenSource conversion;
    private int currentPage;
    private bool updatingPage;
    private bool unsavedEdits;
    private bool closeAfterConversion;
    private readonly Cursor openHandCursor;
    private readonly Cursor closedHandCursor;
    private Control panControl;
    private Point panStart;
    private Point panOffset;
    private int pageWheelDelta;

    public MainWindow(string initialFile)
    {
        Text = Program.AppName;
        var resources = Assembly.GetExecutingAssembly();
        using (var iconData = resources.GetManifestResourceStream("PDFTextSave.ico"))
            Icon = new Icon(iconData);
        using (var cursorData = resources.GetManifestResourceStream("OpenHand.cur"))
            openHandCursor = new Cursor(cursorData);
        using (var cursorData = resources.GetManifestResourceStream("ClosedHand.cur"))
            closedHandCursor = new Cursor(cursorData);
        Font = new Font("Segoe UI", 10);
        BackColor = Color.FromArgb(248, 250, 252);
        ForeColor = Color.FromArgb(29, 43, 60);
        ClientSize = new Size(1050, 720);
        MinimumSize = new Size(760, 500);
        StartPosition = FormStartPosition.CenterScreen;
        AutoScaleMode = AutoScaleMode.Font;

        var layout = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 5, Padding = new Padding(18) };
        layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 30));
        layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 6));
        layout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        Controls.Add(layout);

        var header = new TableLayoutPanel { Dock = DockStyle.Fill, AutoSize = true, ColumnCount = 2, Margin = new Padding(0, 0, 0, 12) };
        header.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        header.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        var heading = new Label { Text = Program.AppName, AutoSize = true, Font = new Font(Font.FontFamily, 22, FontStyle.Bold), Margin = Padding.Empty };
        var about = new Button { Text = "About", AutoSize = true, Anchor = AnchorStyles.Right, Margin = Padding.Empty };
        header.Controls.Add(heading, 0, 0);
        header.Controls.Add(about, 1, 0);
        layout.Controls.Add(header, 0, 0);
        var loadGroup = new GroupBox {
            Text = "Load file", Dock = DockStyle.Fill, AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink,
            Padding = new Padding(10, 8, 10, 8), Margin = Padding.Empty
        };
        var source = new TableLayoutPanel { Dock = DockStyle.Fill, AutoSize = true, ColumnCount = 6, RowCount = 1, Margin = Padding.Empty };
        source.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        source.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        source.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        source.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        source.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        source.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        path.Margin = new Padding(8, 6, 8, 0);
        source.Controls.Add(open, 0, 0);
        source.Controls.Add(path, 1, 0);
        source.Controls.Add(finePrint, 2, 0);
        engineChoice.Items.AddRange(new[] { "Tesseract (English)", "Windows OCR" });
        engineChoice.SelectedIndex = 0;
        source.Controls.Add(engineChoice, 3, 0);
        source.Controls.Add(convert, 4, 0);
        source.Controls.Add(cancel, 5, 0);
        loadGroup.Controls.Add(source);
        layout.Controls.Add(loadGroup, 0, 1);
        status.Font = new Font(Font, FontStyle.Bold);
        layout.Controls.Add(status, 0, 2);
        layout.Controls.Add(progress, 0, 3);

        var reviewGroup = new GroupBox { Text = "Review and export", Dock = DockStyle.Fill, Padding = new Padding(10, 0, 10, 8), Margin = new Padding(0, 8, 0, 0) };
        var review = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 4, Margin = Padding.Empty };
        review.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        review.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        review.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        review.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        reviewGroup.Controls.Add(review);
        layout.Controls.Add(reviewGroup, 0, 4);

        reviewOptions.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        reviewOptions.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        var formatting = new FlowLayoutPanel { AutoSize = true, WrapContents = false, Margin = Padding.Empty };
        formatting.Controls.AddRange(new Control[] { joinLines, wordWrap });
        reviewOptions.Controls.Add(formatting, 1, 0);
        review.Controls.Add(reviewOptions, 0, 0);

        var labels = new TableLayoutPanel { Dock = DockStyle.Fill, AutoSize = true, ColumnCount = 2, Margin = Padding.Empty };
        labels.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50));
        labels.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50));
        labels.Controls.Add(new Label { Text = "Source page", Font = status.Font, AutoSize = true, Margin = new Padding(0, 0, 0, 4) }, 0, 0);
        labels.Controls.Add(new Label { Text = "Recognised Text", Font = status.Font, AutoSize = true, Margin = new Padding(5, 0, 0, 4) }, 1, 0);
        review.Controls.Add(labels, 0, 1);

        var compare = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 2, RowCount = 1, Margin = Padding.Empty };
        compare.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50));
        compare.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50));
        compare.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        canvas.Margin = new Padding(0, 0, 5, 0);
        recognized.Margin = new Padding(5, 0, 0, 0);
        canvas.Controls.Add(picture);
        compare.Controls.Add(canvas, 0, 0);
        compare.Controls.Add(recognized, 1, 0);
        review.Controls.Add(compare, 0, 2);
        var bottomActions = new TableLayoutPanel { AutoSize = true, Dock = DockStyle.Fill, ColumnCount = 2, RowCount = 2, Margin = new Padding(0, 8, 0, 0) };
        bottomActions.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        bottomActions.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        var navigation = new FlowLayoutPanel { AutoSize = true, WrapContents = false, Margin = Padding.Empty };
        var zoomLabel = new Label { Text = "Zoom", AutoSize = true, Margin = new Padding(12, 9, 0, 0) };
        navigation.Controls.AddRange(new Control[] { previous, pageNumber, next, goToPage, zoomLabel, zoom, zoomLevel });
        bottomActions.Controls.Add(navigation, 0, 0);
        bottomActions.SetColumnSpan(navigation, 2);
        var textButtons = new FlowLayoutPanel { AutoSize = true, WrapContents = false, Margin = Padding.Empty, Anchor = AnchorStyles.Right };
        textButtons.Controls.AddRange(new Control[] { saveText, saveWord });
        var imageButtons = new FlowLayoutPanel { AutoSize = true, WrapContents = false, Margin = Padding.Empty, Anchor = AnchorStyles.Left };
        imageButtons.Controls.AddRange(new Control[] { saveJpeg, printPdf });
        bottomActions.Controls.Add(imageButtons, 0, 1);
        bottomActions.Controls.Add(textButtons, 1, 1);
        review.Controls.Add(bottomActions, 0, 3);

        tips.SetToolTip(open, "Open a PDF or page image and start OCR.");
        tips.SetToolTip(about, "View features, library credits, and license information.");
        tips.SetToolTip(finePrint, "Render PDF pages at 600 DPI for small print. Standard is 300 DPI.");
        tips.SetToolTip(engineChoice, "Choose the engine used to recognize text.");
        tips.SetToolTip(convert, "Run OCR again on the current file with the selected settings.");
        tips.SetToolTip(cancel, "Stop the current OCR or JPEG export.");
        tips.SetToolTip(saveText, "Save the reviewed text from all pages as a UTF-8 text file.");
        tips.SetToolTip(saveWord, "Save the reviewed text from all pages as an editable Word document.");
        tips.SetToolTip(saveJpeg, "Save the current page, all pages, or a page range as JPEG images.");
        tips.SetToolTip(printPdf, "Open the Windows print dialog for all rendered PDF pages.");
        tips.SetToolTip(previous, "Show the previous page.");
        tips.SetToolTip(next, "Show the next page.");
        tips.SetToolTip(goToPage, "Jump to a page by number (Ctrl+G).");
        tips.SetToolTip(zoom, "Fit the page to the preview pane or enlarge it up to " + MaxZoom +
            "% of the fitted size. Drag with the left mouse button to pan. At Fit, use the wheel to change PDF pages.");
        tips.SetToolTip(joinLines, "Join lines that continue the same sentence. This also affects exports.");
        tips.SetToolTip(wordWrap, "Wrap long lines to fit the text pane. This affects the display only.");

        open.Click += async (sender, e) => await ChooseFile();
        about.Click += (sender, e) => ShowAbout();
        convert.Click += async (sender, e) => await Recognize();
        cancel.Click += (sender, e) => conversion.Cancel();
        saveWord.Click += (sender, e) => Export(false);
        saveText.Click += (sender, e) => Export(true);
        saveJpeg.Click += async (sender, e) => await SaveJpeg();
        printPdf.Click += (sender, e) => PrintPdf();
        previous.Click += (sender, e) => ShowPage(currentPage - 1);
        next.Click += (sender, e) => ShowPage(currentPage + 1);
        goToPage.Click += (sender, e) => GoToPage();
        zoom.ValueChanged += (sender, e) => UpdateZoom(false);
        canvas.SizeChanged += (sender, e) => UpdateZoom(false);
        EnablePagePanning(picture);
        EnablePagePanning(canvas);
        wordWrap.CheckedChanged += (sender, e) => {
            recognized.WordWrap = wordWrap.Checked;
            recognized.ScrollBars = wordWrap.Checked ? ScrollBars.Vertical : ScrollBars.Both;
        };
        joinLines.CheckedChanged += (sender, e) => {
            if (conversion == null && Pages.Count > 0)
                SetReviewText(Pages[currentPage].GetText(joinLines.Checked));
        };
        recognized.TextChanged += (sender, e) => {
            if (!updatingPage && conversion == null && Pages.Count > 0 &&
                Pages[currentPage].GetText(joinLines.Checked) != recognized.Text)
            {
                Pages[currentPage].Edit(recognized.Text, joinLines.Checked);
                unsavedEdits = true;
            }
        };
        FormClosing += (sender, e) => {
            if (conversion == null) return;
            e.Cancel = true;
            closeAfterConversion = true;
            conversion.Cancel();
        };
        FormClosed += (sender, e) => {
            Application.RemoveMessageFilter(this);
            ReleaseDocument();
            openHandCursor.Dispose();
            closedHandCursor.Dispose();
            tips.Dispose();
            Icon.Dispose();
        };
        EnableFileDrop(this);
        Shown += async (sender, e) => {
            Application.AddMessageFilter(this);
            if (initialFile != null) await OpenSource(initialFile);
        };
    }

    private void ShowAbout()
    {
        MessageBox.Show(this,
            Program.AppName + " can recover copyable text and print pages even when the PDF's permissions restrict copying or printing. It uses offline OCR to recognise text and renders page images for printing. The app must be able to open the PDF for viewing.\n\n" +
            "• Open or drop a PDF or page image to start OCR automatically.\n" +
            "• Compare and edit recognised text beside the source page.\n" +
            "• Save text as TXT or Word (.docx).\n" +
            "• Export selected pages as JPEGs or print rendered PDF pages.\n\n" +
            "Open-source credits: PdfPig, SkiaSharp and HarfBuzz for PDF rendering, and Tesseract and Leptonica for OCR. Windows OCR is available as an alternative.\n\n" +
            Program.AppName + " is released under the MIT License. See LICENSE.txt for the full terms.",
            "About " + Program.AppName, MessageBoxButtons.OK, MessageBoxIcon.Information);
    }

    private void EnableFileDrop(Control control)
    {
        control.AllowDrop = true;
        control.DragEnter += (sender, e) => {
            e.Effect = conversion == null && GetDroppedFile(e.Data) != null
                ? e.AllowedEffect & DragDropEffects.Copy : DragDropEffects.None;
        };
        control.DragDrop += async (sender, e) => {
            string file = GetDroppedFile(e.Data);
            if (file != null) await OpenSource(file);
        };
        foreach (Control child in control.Controls) EnableFileDrop(child);
    }

    private static string GetDroppedFile(IDataObject data)
    {
        var files = data == null ? null : data.GetData(DataFormats.FileDrop, false) as string[];
        if (files == null || files.Length != 1) return null;
        var extension = Path.GetExtension(files[0]).ToLowerInvariant();
        switch (extension)
        {
            case ".pdf":
            case ".png":
            case ".jpg":
            case ".jpeg":
            case ".bmp":
                return File.Exists(files[0]) ? files[0] : null;
            default:
                return null;
        }
    }

    private async Task ChooseFile()
    {
        string selected;
        using (var picker = new OpenFileDialog {
            Title = "Choose a PDF or page image",
            Filter = "PDF or image|*.pdf;*.png;*.jpg;*.jpeg;*.bmp|PDF files|*.pdf|Page images|*.png;*.jpg;*.jpeg;*.bmp",
            RestoreDirectory = true
        })
        {
            if (picker.ShowDialog(this) != DialogResult.OK) return;
            selected = picker.FileName;
        }
        await OpenSource(selected);
    }

    private async Task OpenSource(string source)
    {
        if (conversion != null || !ConfirmReplaceEdits()) return;
        path.Text = source;
        ResetReview();
        await Recognize();
    }

    private async Task Recognize()
    {
        if (!ConfirmReplaceEdits()) return;
        var operation = new CancellationTokenSource();
        conversion = operation;
        UpdateActions();
        ClearReviewDisplay();
        progress.Value = 0;
        status.Text = "Opening file...";
        string source = path.Text;
        bool useFinePrint = Converter.IsPdf(source) && finePrint.Checked;
        var engine = engineChoice.SelectedIndex == 0 ? OcrEngine.Tesseract : OcrEngine.Windows;
        bool firstVisible = false;
        bool completed = false;
        IProgress<Tuple<int, int>> updates = new Progress<Tuple<int, int>>(value => {
            if (conversion != operation || operation.IsCancellationRequested) return;
            progress.Maximum = Math.Max(value.Item2, 1);
            progress.Value = Math.Max(progress.Value, Math.Min(value.Item1, progress.Maximum));
            ShowProcessingStatus(firstVisible);
        });
        IProgress<Tuple<byte[], string, int>> firstPage = new Progress<Tuple<byte[], string, int>>(value => {
            if (conversion != operation || operation.IsCancellationRequested || value.Item3 < 2) return;
            firstVisible = true;
            progress.Maximum = value.Item3;
            progress.Value = Math.Max(progress.Value, 1);
            ShowProcessingStatus(firstVisible);
            using (var stream = new MemoryStream(value.Item1))
                SetPageImage(stream);
            SetReviewText(joinLines.Checked ? SentenceLines.Join(value.Item2) : value.Item2);
            recognized.Enabled = true;
            pageNumber.Text = String.Format("Page 1 of {0}", value.Item3);
        });
        try
        {
            var token = operation.Token;
            var result = await Task.Run(() => Converter.Read(source, useFinePrint, engine, token,
                (done, total) => updates.Report(Tuple.Create(done, total)),
                (image, text, total) => firstPage.Report(Tuple.Create(image, text, total))), token);
            if (token.IsCancellationRequested)
            {
                result.Dispose();
                token.ThrowIfCancellationRequested();
            }
            ReleaseDocument();
            document = result;
            unsavedEdits = false;
            recognized.Enabled = true;
            ShowPage(0);
            progress.Maximum = Pages.Count;
            progress.Value = Pages.Count;
            completed = true;
            int blanks = result.Pages.FindAll(page => String.IsNullOrWhiteSpace(page.Text)).Count;
            status.Text = blanks == 0 ? "Review the text before saving."
                : String.Format("No text recognized on {0} of {1} page(s). Review before saving.", blanks, Pages.Count);
        }
        catch (OperationCanceledException)
        {
            status.Text = "Recognition cancelled.";
        }
        catch (Exception error)
        {
            status.Text = "Unable to recognize this file.";
            if (!closeAfterConversion)
                MessageBox.Show(this, error.Message, Text, MessageBoxButtons.OK, MessageBoxIcon.Warning);
        }
        finally
        {
            conversion = null;
            operation.Dispose();
            if (!completed && !closeAfterConversion)
            {
                ClearReviewDisplay();
                if (Pages.Count > 0) ShowPage(currentPage);
                progress.Value = 0;
            }
            UpdateActions();
            if (closeAfterConversion) Close();
        }
    }

    private void UpdateActions()
    {
        bool busy = conversion != null;
        bool hasSource = path.Text.Length > 0;
        bool isPdf = hasSource && Converter.IsPdf(path.Text);
        bool ready = !busy && Pages.Count > 0;
        open.Enabled = engineChoice.Enabled = !busy;
        finePrint.Enabled = !busy && (!hasSource || isPdf);
        convert.Enabled = !busy && hasSource;
        cancel.Enabled = busy;
        reviewOptions.Enabled = saveWord.Enabled = saveText.Enabled = saveJpeg.Enabled = ready;
        printPdf.Enabled = ready && isPdf;
        goToPage.Enabled = ready && Pages.Count > 1;
        recognized.ReadOnly = busy;
    }

    private void ShowProcessingStatus(bool firstVisible)
    {
        string message = firstVisible ? "Please wait, processing all pages..." : "Processing pages...";
        status.Text = String.Format("{0} {1}/{2} pages", message, progress.Value, progress.Maximum);
    }

    private bool ConfirmReplaceEdits()
    {
        return !unsavedEdits || MessageBox.Show(this,
            "You have unsaved text edits. Continue and replace them?",
            Text, MessageBoxButtons.YesNo, MessageBoxIcon.Question, MessageBoxDefaultButton.Button2) == DialogResult.Yes;
    }

    private void ResetReview()
    {
        ReleaseDocument();
        unsavedEdits = false;
        ClearReviewDisplay();
        UpdateActions();
        zoom.Value = FitZoom;
        progress.Value = 0;
    }

    private void ClearReviewDisplay()
    {
        ClearPicture();
        SetReviewText(String.Empty);
        recognized.Enabled = previous.Enabled = next.Enabled = zoom.Enabled = false;
        pageNumber.Text = "No pages";
    }

    private void ClearPicture()
    {
        EndPan();
        var oldImage = picture.Image;
        picture.Image = null;
        if (oldImage != null) oldImage.Dispose();
        UpdateZoom(true);
    }

    private void ReleaseDocument()
    {
        pageWheelDelta = 0;
        ClearPicture();
        if (document == null) return;
        document.Dispose();
        document = null;
    }

    private void ShowPage(int index)
    {
        currentPage = index;
        var page = Pages[index];
        using (var stream = File.OpenRead(page.PreviewPath))
            SetPageImage(stream);
        SetReviewText(page.GetText(joinLines.Checked));
        recognized.Enabled = true;
        previous.Enabled = index > 0;
        next.Enabled = index < Pages.Count - 1;
        pageNumber.Text = String.Format("Page {0} of {1}", index + 1, Pages.Count);
    }

    protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
    {
        if (keyData == (Keys.Control | Keys.G) && goToPage.Enabled)
        {
            GoToPage();
            return true;
        }
        return base.ProcessCmdKey(ref msg, keyData);
    }

    bool IMessageFilter.PreFilterMessage(ref Message message)
    {
        if (message.Msg != MouseWheelMessage || zoom.Value != FitZoom ||
            (!previous.Enabled && !next.Enabled) || !Converter.IsPdf(path.Text)) return false;

        // Wheel messages can be sent to the focused control. Navigate based on the pointer location.
        var recipient = Control.FromChildHandle(message.HWnd);
        if (recipient == null || recipient.FindForm() != this) return false;
        long position = message.LParam.ToInt64();
        var pointer = new Point(unchecked((short)position), unchecked((short)(position >> 16)));
        if (!canvas.ClientRectangle.Contains(canvas.PointToClient(pointer))) return false;

        pageWheelDelta += unchecked((short)(message.WParam.ToInt64() >> 16));
        int steps = pageWheelDelta / WheelDeltaPerNotch;
        pageWheelDelta %= WheelDeltaPerNotch;
        int target = Math.Max(0, Math.Min(Pages.Count - 1, currentPage - steps));
        if (target != currentPage) ShowPage(target);
        return true;
    }

    private void GoToPage()
    {
        using (var picker = new GoToPageDialog(currentPage + 1, Pages.Count))
        {
            if (picker.ShowDialog(this) != DialogResult.OK) return;
            int index = picker.PageNumber - 1;
            if (index != currentPage) ShowPage(index);
        }
    }

    private void SetPageImage(Stream stream)
    {
        ClearPicture();
        using (var source = Image.FromStream(stream))
            picture.Image = new Bitmap(source);
        zoom.Enabled = true;
        UpdateZoom(true);
    }

    private void SetReviewText(string text)
    {
        updatingPage = true;
        recognized.Text = text;
        recognized.Select(0, 0);
        updatingPage = false;
    }

    private void UpdateZoom(bool resetScroll)
    {
        EndPan();
        bool enlarged = zoom.Value > FitZoom && picture.Image != null;
        zoomLevel.Text = zoom.Value == FitZoom ? "Fit" : zoom.Value + "%";
        // The picture inherits the pane cursor. Its unclipped bounds can extend over the slider.
        canvas.Cursor = enlarged ? openHandCursor : Cursors.Default;
        if (resetScroll || !enlarged) canvas.AutoScrollPosition = Point.Empty;
        if (enlarged)
        {
            pageWheelDelta = 0;
            picture.Dock = DockStyle.None;
            // Use the pane's outer size so an existing scrollbar does not alter the fitted scale.
            var image = picture.Image;
            double fit = Math.Min((double)canvas.Width / image.Width, (double)canvas.Height / image.Height);
            double scale = fit * zoom.Value / FitZoom;
            picture.Size = new Size(Math.Max(1, (int)Math.Round(image.Width * scale)),
                Math.Max(1, (int)Math.Round(image.Height * scale)));
        }
        else picture.Dock = DockStyle.Fill;
    }

    private void EnablePagePanning(Control surface)
    {
        surface.MouseDown += (sender, e) => {
            if (e.Button != MouseButtons.Left || zoom.Value == FitZoom || picture.Image == null) return;
            EndPan();
            panControl = surface;
            panStart = surface.PointToScreen(e.Location);
            panOffset = canvas.AutoScrollPosition;
            canvas.Cursor = closedHandCursor;
            surface.Capture = true;
        };
        surface.MouseMove += (sender, e) => {
            if (panControl != surface) return;
            var position = surface.PointToScreen(e.Location);
            canvas.AutoScrollPosition = new Point(
                Math.Max(0, panStart.X - position.X - panOffset.X),
                Math.Max(0, panStart.Y - position.Y - panOffset.Y));
        };
        surface.MouseUp += (sender, e) => {
            if (e.Button == MouseButtons.Left && panControl == surface) EndPan();
        };
        surface.MouseCaptureChanged += (sender, e) => {
            if (panControl == surface && !surface.Capture) EndPan();
        };
    }

    private void EndPan()
    {
        if (panControl == null) return;
        var surface = panControl;
        panControl = null;
        canvas.Cursor = openHandCursor;
        surface.Capture = false;
    }

    private void Export(bool asText)
    {
        string extension = asText ? ".txt" : ".docx";
        using (var picker = new SaveFileDialog {
            Title = asText ? "Save text file" : "Save editable Word document",
            Filter = asText ? "Text files|*.txt" : "Word documents|*.docx",
            DefaultExt = extension.Substring(1),
            FileName = Path.GetFileNameWithoutExtension(path.Text) + " - editable" + extension,
            InitialDirectory = Path.GetDirectoryName(path.Text), RestoreDirectory = true
        })
        {
            if (picker.ShowDialog(this) != DialogResult.OK) return;
            try
            {
                if (asText) ExportFile.SaveText(picker.FileName, Pages, joinLines.Checked);
                else WordDocument.Save(picker.FileName, Pages, joinLines.Checked);
                unsavedEdits = false;
                status.Text = "Saved " + Path.GetFileName(picker.FileName);
            }
            catch (Exception error)
            {
                MessageBox.Show(this, error.Message, "Unable to save the file",
                    MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
        }
    }

    private async Task SaveJpeg()
    {
        int first;
        int last;
        using (var options = new JpegPageDialog(currentPage + 1, Pages.Count))
        {
            if (options.ShowDialog(this) != DialogResult.OK) return;
            first = options.FirstPage;
            last = options.LastPage;
        }

        var destinations = new List<string>();
        bool single = first == last;
        if (single)
        {
            using (var picker = new SaveFileDialog {
                Title = "Save JPEG image", Filter = "JPEG images|*.jpg;*.jpeg", DefaultExt = "jpg",
                FileName = RasterOutput.JpegName(path.Text, first, Pages.Count),
                InitialDirectory = Path.GetDirectoryName(path.Text), RestoreDirectory = true
            })
            {
                if (picker.ShowDialog(this) != DialogResult.OK) return;
                if (String.Equals(Path.GetFullPath(picker.FileName), Path.GetFullPath(path.Text), StringComparison.OrdinalIgnoreCase))
                {
                    MessageBox.Show(this, "Choose a different name or folder to keep the source image.", Text);
                    return;
                }
                destinations.Add(picker.FileName);
            }
        }
        else
        {
            using (var picker = new FolderBrowserDialog {
                Description = "Choose a folder for the numbered JPEG files.",
                SelectedPath = Path.GetDirectoryName(path.Text)
            })
            {
                if (picker.ShowDialog(this) != DialogResult.OK) return;
                for (int number = first; number <= last; number++)
                    destinations.Add(Path.Combine(picker.SelectedPath, RasterOutput.JpegName(path.Text, number, Pages.Count)));
            }
            if (destinations.Exists(file => File.Exists(file) || Directory.Exists(file)))
            {
                MessageBox.Show(this, "That folder already contains one or more matching file names. Choose another folder.", Text);
                return;
            }
        }

        var pages = Pages;
        var operation = new CancellationTokenSource();
        conversion = operation;
        UpdateActions();
        progress.Value = 0;
        progress.Maximum = destinations.Count;
        status.Text = String.Format("Saving JPEG files... 0/{0} pages", destinations.Count);
        int saved = 0;
        IProgress<int> updates = new Progress<int>(count => {
            if (conversion != operation || operation.IsCancellationRequested) return;
            progress.Value = count;
            status.Text = String.Format("Saving JPEG files... {0}/{1} pages", count, destinations.Count);
        });
        try
        {
            await Task.Run(() => {
                for (int index = 0; index < destinations.Count; index++)
                {
                    operation.Token.ThrowIfCancellationRequested();
                    RasterOutput.SaveJpeg(pages[first - 1 + index], destinations[index], single);
                    updates.Report(++saved);
                }
            }, operation.Token);
            progress.Value = destinations.Count;
            status.Text = saved == 1 ? "Saved " + Path.GetFileName(destinations[0]) :
                String.Format("Saved {0} JPEG files.", saved);
        }
        catch (OperationCanceledException)
        {
            status.Text = String.Format("JPEG export cancelled. Saved {0} of {1} files.", saved, destinations.Count);
        }
        catch (Exception error)
        {
            status.Text = String.Format("Saved {0} of {1} JPEG files.", saved, destinations.Count);
            if (!closeAfterConversion)
                MessageBox.Show(this, error.Message, "Unable to save JPEG files", MessageBoxButtons.OK, MessageBoxIcon.Error);
        }
        finally
        {
            conversion = null;
            operation.Dispose();
            UpdateActions();
            if (closeAfterConversion) Close();
        }
    }

    private void PrintPdf()
    {
        try
        {
            using (var job = RasterOutput.CreatePrintDocument(Path.GetFileName(path.Text), Pages))
            using (var picker = new PrintDialog { Document = job, UseEXDialog = true })
            {
                if (picker.ShowDialog(this) != DialogResult.OK) return;
                bool cancelled = false;
                job.EndPrint += (sender, e) => cancelled = e.Cancel;
                job.Print();
                status.Text = cancelled ? "Printing cancelled." : "Print job submitted.";
            }
        }
        catch (Exception error)
        {
            status.Text = "Unable to print the page images.";
            MessageBox.Show(this, error.Message, "Unable to print", MessageBoxButtons.OK, MessageBoxIcon.Error);
        }
    }
}
