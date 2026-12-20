using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

namespace CopyTextFromPictures;

internal sealed class SelectionOverlay : Form
{
    private readonly Action<Bitmap> _onCaptured;
    private readonly Action _onCancelled;
    private readonly Rectangle _virtualScreen;
    private Point _start;
    private Point _current;
    private bool _selecting;
    private bool _completed;

    public SelectionOverlay(Action<Bitmap> onCaptured, Action onCancelled)
    {
        _onCaptured = onCaptured;
        _onCancelled = onCancelled;
        _virtualScreen = SystemInformation.VirtualScreen;

        FormBorderStyle = FormBorderStyle.None;
        StartPosition = FormStartPosition.Manual;
        Bounds = _virtualScreen;
        ShowInTaskbar = false;
        TopMost = true;
        KeyPreview = true;
        BackColor = Color.Black;
        DoubleBuffered = true;
        Cursor = Cursors.Cross;

        SetStyle(
            ControlStyles.AllPaintingInWmPaint |
            ControlStyles.OptimizedDoubleBuffer |
            ControlStyles.UserPaint,
            true);
    }

    protected override void OnShown(EventArgs e)
    {
        base.OnShown(e);
        Capture = true;
    }

    protected override void OnMouseDown(MouseEventArgs e)
    {
        base.OnMouseDown(e);
        if (e.Button != MouseButtons.Left)
            return;

        _start = e.Location;
        _current = e.Location;
        _selecting = true;
        Invalidate();
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        base.OnMouseMove(e);
        if (!_selecting)
            return;

        _current = e.Location;
        Invalidate();
    }

    protected override void OnMouseUp(MouseEventArgs e)
    {
        base.OnMouseUp(e);
        if (!_selecting || e.Button != MouseButtons.Left)
            return;

        _current = e.Location;
        _selecting = false;
        var selection = Normalize(_start, _current);

        if (selection.Width < 4 || selection.Height < 4)
        {
            CancelCapture();
            return;
        }

        try
        {
            var bitmap = new Bitmap(selection.Width, selection.Height);
            using (var graphics = Graphics.FromImage(bitmap))
            {
                graphics.CopyFromScreen(
                    _virtualScreen.Left + selection.Left,
                    _virtualScreen.Top + selection.Top,
                    0,
                    0,
                    selection.Size,
                    CopyPixelOperation.SourceCopy);
            }

            _completed = true;
            Close();
            _onCaptured(bitmap);
        }
        catch
        {
            CancelCapture();
            throw;
        }
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        base.OnPaint(e);

        using (var dim = new SolidBrush(Color.FromArgb(125, 0, 0, 0)))
            e.Graphics.FillRectangle(dim, ClientRectangle);

        if (!_selecting)
        {
            using var hintBrush = new SolidBrush(Color.White);
            using var hintFont = new Font("Segoe UI", 18, FontStyle.Semibold);
            const string hint = "Drag to select text   •   Esc to cancel";
            var size = e.Graphics.MeasureString(hint, hintFont);
            e.Graphics.DrawString(
                hint,
                hintFont,
                hintBrush,
                Math.Max(12, (ClientSize.Width - size.Width) / 2),
                Math.Max(12, ClientSize.Height * 0.12f));
            return;
        }

        var rect = Normalize(_start, _current);
        using (var fill = new SolidBrush(Color.FromArgb(35, 40, 160, 240)))
            e.Graphics.FillRectangle(fill, rect);
        using (var outline = new Pen(Color.DeepSkyBlue, 2))
        {
            outline.Alignment = PenAlignment.Inset;
            e.Graphics.DrawRectangle(outline, rect);
        }
        using var labelFont = new Font("Segoe UI", 9, FontStyle.Bold);
        using var labelBrush = new SolidBrush(Color.White);
        e.Graphics.DrawString($"{rect.Width} × {rect.Height}", labelFont, labelBrush, rect.Left + 6, rect.Top + 5);
    }

    protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
    {
        if (keyData == Keys.Escape)
        {
            CancelCapture();
            return true;
        }

        return base.ProcessCmdKey(ref msg, keyData);
    }

    protected override void OnFormClosed(FormClosedEventArgs e)
    {
        base.OnFormClosed(e);
        if (!_completed)
            _onCancelled();
    }

    private void CancelCapture()
    {
        if (_completed)
            return;

        _completed = true;
        _onCancelled();
        Close();
    }

    private static Rectangle Normalize(Point a, Point b)
    {
        return Rectangle.FromLTRB(
            Math.Min(a.X, b.X),
            Math.Min(a.Y, b.Y),
            Math.Max(a.X, b.X),
            Math.Max(a.Y, b.Y));
    }
}