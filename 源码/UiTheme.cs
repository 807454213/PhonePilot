using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

internal static class UiTheme
{
    internal static readonly Color Ink = Color.FromArgb(29, 40, 61), Muted = Color.FromArgb(116, 128, 148), Accent = Color.FromArgb(237, 112, 59),
        Canvas = Color.FromArgb(247, 248, 250), Line = Color.FromArgb(231, 234, 239), Stage = Color.FromArgb(243, 245, 248),
        Blue = Color.FromArgb(66, 104, 201), Green = Color.FromArgb(45, 152, 117);
    internal static GraphicsPath Round(Rectangle rect, int radius)
    {
        var path = new GraphicsPath(); int diameter = Math.Min(radius * 2, Math.Min(rect.Width, rect.Height));
        if (diameter <= 1) { path.AddRectangle(rect); return path; }
        path.AddArc(rect.X, rect.Y, diameter, diameter, 180, 90); path.AddArc(rect.Right - diameter, rect.Y, diameter, diameter, 270, 90);
        path.AddArc(rect.Right - diameter, rect.Bottom - diameter, diameter, diameter, 0, 90); path.AddArc(rect.X, rect.Bottom - diameter, diameter, diameter, 90, 90); path.CloseFigure(); return path;
    }
}

internal class RoundedPanel : Panel
{
    internal Color Fill = Color.White, Border = Color.Transparent;
    internal int Radius = 12;
    internal RoundedPanel() { DoubleBuffered = true; SetStyle(ControlStyles.ResizeRedraw, true); }
    protected override void OnPaintBackground(PaintEventArgs e)
    {
        e.Graphics.Clear(Parent == null ? BackColor : Parent.BackColor);
        e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
        using (var shape = UiTheme.Round(new Rectangle(0, 0, Width - 1, Height - 1), Radius))
        using (var brush = new SolidBrush(Fill))
        { e.Graphics.FillPath(brush, shape); if (Border != Color.Transparent) using (var pen = new Pen(Border)) e.Graphics.DrawPath(pen, shape); }
    }
}

internal sealed class ModernButton : Button
{
    internal bool Primary;
    private bool hover;
    internal ModernButton(string text, bool primary)
    {
        Text = text; Primary = primary; FlatStyle = FlatStyle.Flat; FlatAppearance.BorderSize = 0; Cursor = Cursors.Hand;
        MinimumSize = new Size(88, 38); Size = new Size(110, 38); Margin = new Padding(0, 0, 8, 0);
        Font = new Font("Microsoft YaHei UI", 10, FontStyle.Bold); ForeColor = primary ? Color.White : UiTheme.Ink;
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
    }
    protected override void OnMouseEnter(EventArgs e) { hover = true; Invalidate(); base.OnMouseEnter(e); }
    protected override void OnMouseLeave(EventArgs e) { hover = false; Invalidate(); base.OnMouseLeave(e); }
    protected override void OnPaint(PaintEventArgs e)
    {
        e.Graphics.Clear(Parent == null ? Color.White : Parent.BackColor); e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
        Color fill = !Enabled ? Color.FromArgb(231, 235, 242) : Primary ? (hover ? Color.FromArgb(218, 93, 41) : UiTheme.Accent) : (hover ? Color.FromArgb(233, 238, 247) : Color.White);
        using (var shape = UiTheme.Round(new Rectangle(0, 0, Width - 1, Height - 1), 9))
        using (var brush = new SolidBrush(fill))
        { e.Graphics.FillPath(brush, shape); if (!Primary) using (var pen = new Pen(UiTheme.Line)) e.Graphics.DrawPath(pen, shape); }
        TextRenderer.DrawText(e.Graphics, Text, Font, ClientRectangle, !Enabled ? UiTheme.Muted : Primary ? Color.White : UiTheme.Ink, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.SingleLine);
        if (Focused && ShowFocusCues) ControlPaint.DrawFocusRectangle(e.Graphics, new Rectangle(5, 5, Width - 10, Height - 10));
    }
}

internal sealed class BrandMark : Control
{
    internal BrandMark() { Size = new Size(32, 36); DoubleBuffered = true; }
    protected override void OnPaint(PaintEventArgs e)
    {
        e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
        using (var path = UiTheme.Round(new Rectangle(2, 1, 25, 33), 7)) using (var brush = new SolidBrush(UiTheme.Accent)) e.Graphics.FillPath(brush, path);
        using (var pen = new Pen(Color.White, 2.2f)) { e.Graphics.DrawLine(pen, 10, 8, 19, 8); e.Graphics.DrawLine(pen, 12, 27, 17, 27); }
    }
}

internal sealed class ChatTimeline : FlowLayoutPanel
{
    internal ChatTimeline()
    {
        Dock = DockStyle.Fill; AutoScroll = true; FlowDirection = FlowDirection.TopDown; WrapContents = false; BackColor = UiTheme.Canvas;
        Padding = new Padding(0, 4, 2, 4); AccessibleName = "AI 执行记录";
        SizeChanged += delegate { Reflow(); };
        VisibleChanged += delegate { if (Visible) Reflow(); };
    }
    internal void ClearMessages() { while (Controls.Count != 0) { var item = Controls[0]; Controls.Remove(item); item.Dispose(); } }
    internal void Append(string role, string text)
    {
        if (Controls.Count >= 150) { var old = Controls[0]; Controls.Remove(old); old.Dispose(); }
        var entry = new MessageCard(role, text); Controls.Add(entry); Reflow();
        if (Visible) ScrollControlIntoView(entry);
    }
    private void Reflow()
    {
        int available = Math.Max(200, ClientSize.Width - SystemInformation.VerticalScrollBarWidth - 9);
        foreach (Control item in Controls) { var card = item as MessageCard; if (card != null) card.Fit(available); }
    }
    private sealed class MessageCard : RoundedPanel
    {
        private readonly TextBox body;
        private readonly Label caption;
        private readonly string text;
        private readonly bool compact, human;
        internal MessageCard(string role, string content)
        {
            text = content.Replace("\r\n", "\n").Replace("\n", "\r\n"); human = role == "你"; compact = role == "记录" || role == "操作";
            Fill = human ? Color.FromArgb(255, 239, 229) : compact ? Color.FromArgb(233, 238, 246) : Color.White;
            Border = human ? Color.FromArgb(250, 215, 196) : compact ? Color.Transparent : UiTheme.Line;
            Margin = new Padding(human ? 22 : 0, 0, 0, 11); Padding = new Padding(12);
            caption = new Label { Text = role + "  ·  " + DateTime.Now.ToString("HH:mm"), AutoSize = true, ForeColor = human ? UiTheme.Accent : UiTheme.Muted,
                Font = new Font("Microsoft YaHei UI", 8.5f, FontStyle.Bold), BackColor = Fill, Location = new Point(12, 10) };
            body = new TextBox { Text = text, ReadOnly = true, Multiline = true, BorderStyle = BorderStyle.None, BackColor = Fill, ForeColor = compact ? UiTheme.Muted : UiTheme.Ink,
                Font = new Font("Microsoft YaHei UI", compact ? 9f : 10.5f), Location = new Point(12, 32), TabStop = false };
            Controls.Add(caption); Controls.Add(body); Fit(340);
        }
        internal void Fit(int available)
        {
            int width = Math.Max(180, available - (human ? 22 : 0)); if (Width != width) Width = width;
            int bodyWidth = Math.Max(140, Width - 26);
            Size measured = TextRenderer.MeasureText(text.Length == 0 ? " " : text, body.Font, new Size(bodyWidth, 20000), TextFormatFlags.WordBreak | TextFormatFlags.TextBoxControl | TextFormatFlags.NoPadding);
            body.Size = new Size(bodyWidth, Math.Min(440, Math.Max(body.Font.Height + 4, measured.Height + 7)));
            body.ScrollBars = measured.Height > 430 ? ScrollBars.Vertical : ScrollBars.None;
            Height = body.Bottom + 12;
        }
    }
}
