using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Runtime.InteropServices;
using System.Windows.Forms;

internal class WindowShell : Form
{
    [DllImport("user32.dll")] private static extern bool ReleaseCapture();
    [DllImport("user32.dll")] private static extern IntPtr SendMessage(IntPtr window, uint message, IntPtr wParam, IntPtr lParam);
    internal WindowShell() { FormBorderStyle = FormBorderStyle.None; }
    protected override CreateParams CreateParams
    {
        get { var value = base.CreateParams; value.Style |= 0x00020000 | 0x00010000; return value; }
    }
    internal void BindResizeGrip(Control grip)
    {
        bool resizing = false; Point origin = Point.Empty; int height = 0;
        grip.MouseDown += delegate(object sender, MouseEventArgs args) { if (args.Button == MouseButtons.Left) { origin = Cursor.Position; height = Height; resizing = true; grip.Capture = true; } };
        grip.MouseMove += delegate { if (resizing) Height = Math.Max(MinimumSize.Height, height + Cursor.Position.Y - origin.Y); };
        grip.MouseUp += delegate { resizing = false; grip.Capture = false; };
        grip.MouseCaptureChanged += delegate { if (!grip.Capture) resizing = false; };
    }
    internal void MoveWindow(MouseEventArgs args)
    { if (args.Button == MouseButtons.Left) { ReleaseCapture(); SendMessage(Handle, 0x00A1, new IntPtr(2), IntPtr.Zero); } }
}

internal sealed class RailButton : Button
{
    private readonly string symbol;
    private bool hover, active;
    internal bool Active { get { return active; } set { active = value; Invalidate(); } }
    internal RailButton(string icon, string label)
    {
        symbol = icon; Text = label; AccessibleName = label; Size = new Size(42, 42); FlatStyle = FlatStyle.Flat;
        FlatAppearance.BorderSize = 0; Cursor = Cursors.Hand; TabStop = true;
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
    }
    protected override void OnMouseEnter(EventArgs args) { hover = true; Invalidate(); base.OnMouseEnter(args); }
    protected override void OnMouseLeave(EventArgs args) { hover = false; Invalidate(); base.OnMouseLeave(args); }
    protected override void OnPaint(PaintEventArgs args)
    {
        var graphics = args.Graphics; graphics.Clear(Parent == null ? Color.White : Parent.BackColor); graphics.SmoothingMode = SmoothingMode.AntiAlias;
        if (active || hover)
        {
            Color fill = symbol == "close" && hover ? Color.FromArgb(255, 233, 231) : active ? Color.FromArgb(255, 236, 225) : UiTheme.Canvas;
            using (var path = UiTheme.Round(new Rectangle(1, 1, Width - 3, Height - 3), 12)) using (var brush = new SolidBrush(fill)) graphics.FillPath(brush, path);
        }
        Color ink = !Enabled ? Color.FromArgb(199, 205, 214) : active ? UiTheme.Accent : symbol == "stop" || (symbol == "close" && hover) ? Color.FromArgb(209, 78, 71) : UiTheme.Ink;
        graphics.TranslateTransform(Width / 2f - 12, Height / 2f - 12);
        using (var pen = new Pen(ink, 1.65f))
        {
            pen.StartCap = pen.EndCap = LineCap.Round; pen.LineJoin = LineJoin.Round;
            if (symbol == "chat") { using (var path = UiTheme.Round(new Rectangle(3, 3, 18, 15), 5)) graphics.DrawPath(pen, path); graphics.DrawLines(pen, new[] { new Point(7, 18), new Point(7, 22), new Point(12, 18) }); graphics.DrawLine(pen, 8, 9, 16, 9); graphics.DrawLine(pen, 8, 13, 13, 13); }
            else if (symbol == "reconnect") { graphics.DrawArc(pen, 4, 4, 16, 16, 35, 285); graphics.DrawLines(pen, new[] { new Point(20, 3), new Point(20, 9), new Point(14, 9) }); }
            else if (symbol == "settings") { graphics.DrawLine(pen, 4, 7, 20, 7); graphics.DrawLine(pen, 4, 17, 20, 17); using (var brush = new SolidBrush(hover ? UiTheme.Canvas : Color.White)) { graphics.FillEllipse(brush, 7, 4, 5, 6); graphics.FillEllipse(brush, 13, 14, 5, 6); } graphics.DrawEllipse(pen, 7, 4, 5, 6); graphics.DrawEllipse(pen, 13, 14, 5, 6); }
            else if (symbol == "stop") { using (var path = UiTheme.Round(new Rectangle(6, 6, 12, 12), 3)) graphics.DrawPath(pen, path); }
            else if (symbol == "minimize") graphics.DrawLine(pen, 6, 16, 18, 16);
            else if (symbol == "maximize") { using (var path = UiTheme.Round(new Rectangle(5, 5, 14, 14), 2)) graphics.DrawPath(pen, path); }
            else if (symbol == "close") { graphics.DrawLine(pen, 7, 7, 17, 17); graphics.DrawLine(pen, 17, 7, 7, 17); }
            else if (symbol == "resize") { graphics.DrawLine(pen, 9, 19, 19, 9); graphics.DrawLine(pen, 15, 19, 19, 15); }
        }
        graphics.ResetTransform();
        if (Focused && ShowFocusCues) ControlPaint.DrawFocusRectangle(graphics, new Rectangle(5, 5, Width - 10, Height - 10));
    }
}
