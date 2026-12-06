using System;
using System.Drawing;
using System.Globalization;
using System.Windows.Forms;

internal sealed class GoToPageDialog : Form
{
    private readonly TextBox page = new TextBox { Width = 96, TextAlign = HorizontalAlignment.Right, AccessibleName = "Page number" };
    private readonly ToolTip tips = new ToolTip();
    private readonly int total;

    public int PageNumber { get { return Int32.Parse(page.Text, CultureInfo.CurrentCulture); } }

    public GoToPageDialog(int current, int total)
    {
        this.total = total;
        Text = "Go to page";
        Font = new Font("Segoe UI", 10);
        StartPosition = FormStartPosition.CenterParent;
        FormBorderStyle = FormBorderStyle.FixedDialog;
        AutoSize = true;
        AutoSizeMode = AutoSizeMode.GrowAndShrink;
        MinimizeBox = MaximizeBox = ShowInTaskbar = false;
        page.Text = current.ToString(CultureInfo.CurrentCulture);

        var go = new Button { Text = "Go", AutoSize = true, DialogResult = DialogResult.OK };
        var cancel = new Button { Text = "Cancel", AutoSize = true, DialogResult = DialogResult.Cancel };
        AcceptButton = go;
        CancelButton = cancel;

        var layout = new TableLayoutPanel { AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, ColumnCount = 1, Padding = new Padding(14) };
        var input = new FlowLayoutPanel { AutoSize = true, WrapContents = false, Margin = new Padding(0, 0, 0, 8) };
        input.Controls.Add(new Label { Text = String.Format("Page (1 to {0})", total), AutoSize = true, Margin = new Padding(0, 6, 6, 0) });
        input.Controls.Add(page);
        layout.Controls.Add(input);
        var actions = new FlowLayoutPanel { AutoSize = true, WrapContents = false, Anchor = AnchorStyles.Right, Margin = Padding.Empty };
        actions.Controls.AddRange(new Control[] { go, cancel });
        layout.Controls.Add(actions);
        Controls.Add(layout);

        tips.SetToolTip(go, "Show the requested page in both panes.");
        tips.SetToolTip(cancel, "Keep the current page selected.");
        page.TextChanged += (sender, e) => go.Enabled = IsValidPage();
        FormClosing += (sender, e) => {
            if (DialogResult == DialogResult.OK && !IsValidPage()) e.Cancel = true;
        };
        Shown += (sender, e) => {
            page.Focus();
            page.SelectAll();
        };
    }

    private bool IsValidPage()
    {
        int number;
        return Int32.TryParse(page.Text, out number) && number >= 1 && number <= total;
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing) tips.Dispose();
        base.Dispose(disposing);
    }
}
