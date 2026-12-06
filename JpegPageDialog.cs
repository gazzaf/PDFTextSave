using System;
using System.Drawing;
using System.Windows.Forms;

internal sealed class JpegPageDialog : Form
{
    private readonly RadioButton all = new RadioButton { Text = "All pages", AutoSize = true };
    private readonly RadioButton range = new RadioButton { Text = "Page range", AutoSize = true };
    private readonly NumericUpDown from = new NumericUpDown { Width = 72, TextAlign = HorizontalAlignment.Right, AccessibleName = "First page" };
    private readonly NumericUpDown to = new NumericUpDown { Width = 72, TextAlign = HorizontalAlignment.Right, AccessibleName = "Last page" };
    private readonly ToolTip tips = new ToolTip();
    private readonly int current;
    private readonly int total;

    public int FirstPage { get { return all.Checked ? 1 : range.Checked ? (int)from.Value : current; } }
    public int LastPage { get { return all.Checked ? total : range.Checked ? (int)to.Value : current; } }

    public JpegPageDialog(int current, int total)
    {
        this.current = current;
        this.total = total;
        Text = "Save JPEG files";
        Font = new Font("Segoe UI", 10);
        StartPosition = FormStartPosition.CenterParent;
        FormBorderStyle = FormBorderStyle.FixedDialog;
        AutoSize = true;
        AutoSizeMode = AutoSizeMode.GrowAndShrink;
        MinimizeBox = MaximizeBox = ShowInTaskbar = false;

        from.Minimum = to.Minimum = 1;
        from.Maximum = to.Maximum = total;
        from.Value = current;
        to.Value = total;
        var page = new RadioButton { Text = String.Format("Current page ({0})", current), Checked = true, AutoSize = true };
        var proceed = new Button { Text = "Continue", DialogResult = DialogResult.OK, AutoSize = true };
        var close = new Button { Text = "Cancel", DialogResult = DialogResult.Cancel, AutoSize = true };
        AcceptButton = proceed;
        CancelButton = close;

        var layout = new TableLayoutPanel { AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, ColumnCount = 1, Padding = new Padding(14) };
        layout.Controls.Add(page);
        layout.Controls.Add(all);
        layout.Controls.Add(range);
        var bounds = new FlowLayoutPanel { AutoSize = true, WrapContents = false, Margin = new Padding(18, 2, 0, 6) };
        bounds.Controls.Add(new Label { Text = "From", AutoSize = true, Margin = new Padding(3, 6, 4, 0) });
        bounds.Controls.Add(from);
        bounds.Controls.Add(new Label { Text = "To", AutoSize = true, Margin = new Padding(8, 6, 4, 0) });
        bounds.Controls.Add(to);
        layout.Controls.Add(bounds);
        var actions = new FlowLayoutPanel { AutoSize = true, WrapContents = false, Anchor = AnchorStyles.Right, Margin = Padding.Empty };
        actions.Controls.AddRange(new Control[] { proceed, close });
        layout.Controls.Add(actions);
        Controls.Add(layout);
        tips.SetToolTip(page, "Save the page currently shown in the review pane.");
        tips.SetToolTip(all, "Save every page as a separate JPEG.");
        tips.SetToolTip(range, "Save an inclusive range of pages.");
        tips.SetToolTip(proceed, "Choose where to save the selected pages.");
        tips.SetToolTip(close, "Close this dialog without saving images.");

        EventHandler update = (sender, e) => {
            bounds.Enabled = range.Checked;
            proceed.Enabled = !range.Checked || from.Value <= to.Value;
        };
        range.CheckedChanged += update;
        from.ValueChanged += update;
        to.ValueChanged += update;
        update(this, EventArgs.Empty);
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing) tips.Dispose();
        base.Dispose(disposing);
    }
}
