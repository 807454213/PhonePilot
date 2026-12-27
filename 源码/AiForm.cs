using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;

internal sealed class AiForm : WindowShell
{
    internal const string Title = "手机智控";
    internal static readonly Color Orange = UiTheme.Accent, Ink = UiTheme.Ink, Muted = UiTheme.Muted;
    private readonly Settings mirrorSettings;
    private ApiSettings api;
    private readonly ChatTimeline transcript;
    private readonly FlowLayoutPanel shortcuts;
    private readonly RoundedPanel composer;
    private readonly TextBox input, approvalText;
    private readonly Label status, modelLabel, placeholder, composerHint, questionTitle;
    private readonly TextBox questionText;
    private readonly RoundedPanel questionCard;
    private readonly FlowLayoutPanel questionChoices;
    private readonly Button send, clear, copyResult;
    internal Action<string> CopyNumber = text => Clipboard.SetText(text);
    private string copyMessage, statusBeforeCopy;
    private readonly RailButton toggleChat, stop, reconnect;
    private readonly ToolStripMenuItem configure, mirrorPreferences, repairView, chooseDevice;
    private readonly Panel approval, mirrorPanel, sidebar, toolRail;
    private readonly MirrorHost mirror;
    private readonly ToolTip tips = new ToolTip();
    private readonly List<string> context = new List<string>();
    private CancellationTokenSource run;
    private readonly CancellationTokenSource lifetime = new CancellationTokenSource();
    private TaskCompletionSource<bool> confirmation;
    private TaskCompletionSource<string> answer;
    private AgentQuestion currentQuestion;
    private bool closeAfterStop;
    private bool fittingMirror;
    private bool changingSidebar;
    private int modelRequests;
    private string conversationSerial;
    private const int SidebarWidth = 390, RailWidth = 60;
    internal MirrorHost Mirror { get { return mirror; } }
    internal bool ChatExpanded { get { return sidebar.Visible; } }
    internal bool WaitingForAnswer { get { return answer != null; } }
    internal Rectangle PhoneViewport { get { return new Rectangle(PointToClient(mirrorPanel.PointToScreen(Point.Empty)), mirrorPanel.ClientSize); } }

    internal static Button Button(string text, bool primary)
    {
        return new ModernButton(text, primary);
    }
    internal AiForm(Settings settings, bool autoConnect = true)
    {
        mirrorSettings = settings;
        string loadError = "";
        try { api = autoConnect ? ApiSettings.Load() : new ApiSettings(); } catch (Exception ex) { api = new ApiSettings(); loadError = ex.Message; }
        Text = Title; Font = new Font("Microsoft YaHei UI", 10); ForeColor = Ink; BackColor = UiTheme.Canvas;
        AutoScaleMode = AutoScaleMode.Dpi; AutoScaleDimensions = new SizeF(96, 96);
        int height = Math.Max(580, Math.Min(900, Screen.PrimaryScreen.WorkingArea.Height - 70));
        ClientSize = new Size(settings.ChatExpanded ? 855 : 465, height); MinimumSize = new Size(200 + RailWidth, 600);
        StartPosition = FormStartPosition.CenterScreen; TopMost = settings.Topmost;
        string icon = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "mirror.ico"); if (File.Exists(icon)) Icon = new Icon(icon);
        toolRail = new Panel { Dock = DockStyle.Left, Width = RailWidth, BackColor = Color.White, AccessibleName = "侧边工具栏" };
        var brandMark = new BrandMark { Location = new Point(16, 22), Cursor = Cursors.SizeAll }; toolRail.Controls.Add(brandMark);
        tips.SetToolTip(brandMark, "手机智控 · 拖动移动窗口"); brandMark.MouseDown += delegate(object sender, MouseEventArgs args) { MoveWindow(args); };
        toolRail.MouseDown += delegate(object sender, MouseEventArgs args) { MoveWindow(args); };
        var connectionDot = new Label { Text = "●", AutoSize = false, Size = new Size(22, 20), Location = new Point(19, 65), TextAlign = ContentAlignment.MiddleCenter, ForeColor = Muted, Font = new Font(Font.FontFamily, 9) };
        toolRail.Controls.Add(connectionDot);
        toggleChat = new RailButton("chat", "AI 指令") { Location = new Point(9, 99) };
        reconnect = new RailButton("reconnect", "重连") { Location = new Point(9, 153) };
        var options = new RailButton("settings", "设置") { Location = new Point(9, 207) };
        stop = new RailButton("stop", "停止任务") { Enabled = false, Location = new Point(9, 0) };
        tips.SetToolTip(toggleChat, "展开 / 收起 AI 对话"); tips.SetToolTip(reconnect, "重新连接手机"); tips.SetToolTip(options, "模型与投屏设置"); tips.SetToolTip(stop, "停止当前任务");
        configure = new ToolStripMenuItem("模型设置"); mirrorPreferences = new ToolStripMenuItem("投屏设置");
        configure.ForeColor = mirrorPreferences.ForeColor = Ink;
        var optionsMenu = new ContextMenuStrip { BackColor = Color.White, Font = new Font(Font.FontFamily, 10), ShowImageMargin = false, ShowCheckMargin = true };
        chooseDevice = new ToolStripMenuItem("选择手机") { ForeColor = Ink };
        optionsMenu.Items.AddRange(new ToolStripItem[] { configure, mirrorPreferences, chooseDevice });
        repairView = new ToolStripMenuItem("重建投屏连接");
        optionsMenu.ShowItemToolTips = true;
        optionsMenu.Items.Add(new ToolStripSeparator()); optionsMenu.Items.Add(repairView);
        var soundOption = new ToolStripMenuItem("模型请求提示音") { CheckOnClick = true, Checked = settings.ModelRequestSound };
        var soundPreview = new ToolStripMenuItem("试听提示音");
        optionsMenu.Items.Add(new ToolStripSeparator()); optionsMenu.Items.Add(soundOption); optionsMenu.Items.Add(soundPreview);
        soundOption.CheckedChanged += delegate {
            mirrorSettings.ModelRequestSound = soundOption.Checked;
            try { mirrorSettings.Save(); } catch (IOException) { status.Text = "提示音已切换，设置暂时未保存。"; } catch (UnauthorizedAccessException) { status.Text = "提示音已切换，设置暂时未保存。"; }
        };
        soundPreview.Click += delegate { RequestCue.Play(); };
        options.Click += delegate { optionsMenu.Show(options, new Point(options.Width + 6, 0)); };
        Disposed += delegate { optionsMenu.Dispose(); };
        var windowTools = new Panel { Dock = DockStyle.Bottom, Height = 224, BackColor = Color.White };
        var minimize = new RailButton("minimize", "最小化") { Location = new Point(9, 48) };
        var maximize = new RailButton("maximize", "放大画面") { Location = new Point(9, 92) };
        var close = new RailButton("close", "关闭") { Location = new Point(9, 136) };
        var resize = new RailButton("resize", "调整窗口大小") { Location = new Point(9, 180), Cursor = Cursors.SizeNWSE, TabStop = false };
        minimize.Click += delegate { WindowState = FormWindowState.Minimized; }; maximize.Click += delegate { WindowState = FormWindowState.Maximized; }; close.Click += delegate { Close(); };
        BindResizeGrip(resize);
        foreach (var item in new[] { minimize, maximize, close, resize }) tips.SetToolTip(item, item.Text);
        windowTools.Controls.AddRange(new Control[] { stop, minimize, maximize, close, resize });
        toolRail.Controls.AddRange(new Control[] { toggleChat, reconnect, options, windowTools });
        toolRail.Paint += delegate(object sender, PaintEventArgs args) { using (var pen = new Pen(UiTheme.Line)) args.Graphics.DrawLine(pen, toolRail.Width - 1, 0, toolRail.Width - 1, toolRail.Height); };
        sidebar = new Panel { Dock = DockStyle.Left, Width = SidebarWidth, Visible = false, BackColor = UiTheme.Canvas, Padding = new Padding(0, 0, 1, 0), AccessibleName = "AI 对话侧栏" };
        status = new Label { Text = "正在准备手机画面…", Dock = DockStyle.Bottom, Height = 36, ForeColor = Muted,
            BackColor = UiTheme.Canvas, Padding = new Padding(22, 8, 12, 0), AutoEllipsis = true, Font = new Font(Font.FontFamily, 8) };
        status.TextChanged += delegate { tips.SetToolTip(connectionDot, status.Text); };
        mirrorPanel = new Panel { Dock = DockStyle.Fill, BackColor = UiTheme.Stage };
        placeholder = new Label { Text = "正在连接手机\n\n保持手机解锁，稍等片刻。", Dock = DockStyle.Fill, ForeColor = Muted,
            TextAlign = ContentAlignment.MiddleCenter, Padding = new Padding(25), BackColor = mirrorPanel.BackColor, Font = new Font(Font.FontFamily, 11) };
        mirrorPanel.Controls.Add(placeholder);
        Controls.Add(mirrorPanel); Controls.Add(sidebar); Controls.Add(toolRail);
        var chat = new TableLayoutPanel { Dock = DockStyle.Fill, RowCount = 7, ColumnCount = 1, BackColor = UiTheme.Canvas, Padding = new Padding(21, 24, 20, 4) };
        chat.RowStyles.Add(new RowStyle(SizeType.Absolute, 92)); chat.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        chat.RowStyles.Add(new RowStyle(SizeType.AutoSize)); chat.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        chat.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        chat.RowStyles.Add(new RowStyle(SizeType.Absolute, 120)); chat.RowStyles.Add(new RowStyle(SizeType.Absolute, 44));
        sidebar.Controls.Add(chat); sidebar.Controls.Add(status);
        var heading = new Panel { Dock = DockStyle.Fill, Margin = new Padding(0) };
        var appName = new Label { Text = "手机智控", AutoSize = true, ForeColor = Muted, Font = new Font(Font.FontFamily, 9), Location = new Point(1, 0), Cursor = Cursors.SizeAll }; heading.Controls.Add(appName);
        var chatTitle = new Label { Text = "AI 助手", AutoSize = true, Font = new Font(Font.FontFamily, 20, FontStyle.Bold), Location = new Point(-2, 22), Cursor = Cursors.SizeAll }; heading.Controls.Add(chatTitle);
        heading.MouseDown += delegate(object sender, MouseEventArgs args) { MoveWindow(args); }; appName.MouseDown += delegate(object sender, MouseEventArgs args) { MoveWindow(args); }; chatTitle.MouseDown += delegate(object sender, MouseEventArgs args) { MoveWindow(args); };
        modelLabel = new Label { AutoSize = true, ForeColor = Muted, Font = new Font(Font.FontFamily, 8.5f), Location = new Point(1, 62) }; heading.Controls.Add(modelLabel);
        clear = Button("新对话", false); clear.MinimumSize = new Size(72, 30); clear.Height = 32; clear.Width = 76; clear.Anchor = AnchorStyles.Top | AnchorStyles.Right;
        heading.Controls.Add(clear); heading.Resize += delegate { clear.Location = new Point(Math.Max(140, heading.Width - clear.Width), 28); };
        chat.Controls.Add(heading, 0, 0);
        transcript = new ChatTimeline { Margin = new Padding(0, 0, 0, 10) };
        chat.Controls.Add(transcript, 0, 1);
        approval = new RoundedPanel { Dock = DockStyle.Fill, Width = SidebarWidth - 34, Height = 164, Visible = false, Fill = Color.FromArgb(255, 244, 231), Border = Color.FromArgb(247, 214, 182), BackColor = Color.FromArgb(255, 244, 231), Margin = new Padding(0, 0, 0, 10) };
        var approvalTitle = new Label { Text = "请核对这一步", AutoSize = true, Font = new Font(Font, FontStyle.Bold), Location = new Point(10, 8) };
        approvalText = new TextBox { ReadOnly = true, Multiline = true, ScrollBars = ScrollBars.Vertical, BorderStyle = BorderStyle.None,
            BackColor = approval.BackColor, Location = new Point(10, 35), Width = 340, Height = 64, Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right };
        var approve = Button("确认这一步", true); approve.Location = new Point(10, 112);
        var decline = Button("取消任务", false); decline.Location = new Point(140, 112);
        approve.Click += delegate { if (confirmation != null) confirmation.TrySetResult(true); };
        decline.Click += delegate { CancelRun(); };
        approval.Controls.AddRange(new Control[] { approvalTitle, approvalText, approve, decline }); chat.Controls.Add(approval, 0, 2);
        questionCard = new RoundedPanel { Dock = DockStyle.Fill, Width = SidebarWidth - 34, Height = 218, Visible = false, Fill = Color.FromArgb(235, 241, 255), Border = Color.FromArgb(204, 217, 248), BackColor = Color.FromArgb(235, 241, 255), Margin = new Padding(0, 0, 0, 12) };
        questionTitle = new Label { Text = "需要你的回答", AutoSize = true, ForeColor = UiTheme.Blue, Font = new Font(Font, FontStyle.Bold), BackColor = questionCard.Fill, Location = new Point(12, 10) };
        questionText = new TextBox { ReadOnly = true, Multiline = true, ScrollBars = ScrollBars.Vertical, BorderStyle = BorderStyle.None, BackColor = questionCard.Fill,
            ForeColor = Ink, Location = new Point(12, 37), Width = questionCard.Width - 24, Height = 90, Anchor = AnchorStyles.Left | AnchorStyles.Right | AnchorStyles.Top, Font = new Font(Font.FontFamily, 10.5f), AccessibleName = "待回答的问题" };
        questionChoices = new FlowLayoutPanel { Location = new Point(12, 137), Width = questionCard.Width - 24, Height = 70, WrapContents = true, AutoScroll = true, Anchor = AnchorStyles.Left | AnchorStyles.Right | AnchorStyles.Top, BackColor = questionCard.Fill };
        questionCard.Controls.AddRange(new Control[] { questionTitle, questionText, questionChoices }); chat.Controls.Add(questionCard, 0, 3);
        shortcuts = new FlowLayoutPanel { Dock = DockStyle.Fill, AutoSize = true, WrapContents = true,
            Margin = new Padding(0, 0, 0, 9), AccessibleName = "快捷指令" };
        AddShortcut("计算示例", "打开计算器，计算 123 × 12。");
        AddShortcut("打开相机", "打开相机，先不要拍照。");
        chat.Controls.Add(shortcuts, 0, 4);
        composer = new RoundedPanel { Dock = DockStyle.Fill, Fill = Color.White, Border = UiTheme.Line, Padding = new Padding(12, 10, 12, 10), Margin = new Padding(0, 0, 0, 10) };
        composerHint = new Label { Text = "描述你想在手机上做什么", Dock = DockStyle.Top, Height = 23, ForeColor = Muted, BackColor = Color.White, Font = new Font(Font.FontFamily, 8.5f) };
        input = new TextBox { Dock = DockStyle.Fill, Multiline = true, ScrollBars = ScrollBars.None, BorderStyle = BorderStyle.None, BackColor = Color.White,
            Font = new Font(Font.FontFamily, 11), AccessibleName = "手机操作指令" };
        composerHint.AutoEllipsis = true;
        input.TextChanged += delegate {
            if (copyMessage != null && status.Text == copyMessage) status.Text = statusBeforeCopy;
            copyMessage = statusBeforeCopy = null;
            input.ScrollBars = input.TextLength > 160 ? ScrollBars.Vertical : ScrollBars.None;
            RefreshComposer();
        };
        input.KeyDown += async delegate(object sender, KeyEventArgs e) { if (e.Control && e.KeyCode == Keys.Enter) { e.SuppressKeyPress = true; await StartTask(); } };
        composer.Controls.Add(input); composer.Controls.Add(composerHint); chat.Controls.Add(composer, 0, 5);
        var commandBar = new FlowLayoutPanel { Dock = DockStyle.Fill, WrapContents = false, Margin = new Padding(0) };
        send = Button("发送指令", true); send.Width = 138;
        copyResult = Button("复制结果", false);
        copyResult.Width = 94;
        copyResult.Visible = false;
        copyResult.AccessibleName = "复制本地试算的数值，不操作手机";
        tips.SetToolTip(copyResult, "仅复制数值到电脑，不发送指令");
        copyResult.Click += delegate { CopyPreview(); };
        commandBar.Controls.AddRange(new Control[] { send, copyResult, new Label { Text = "Ctrl + Enter", AutoSize = true, ForeColor = Muted, Margin = new Padding(9, 10, 0, 0), Font = new Font(Font.FontFamily, 8.5f) } });
        chat.Controls.Add(commandBar, 0, 6);
        mirror = new MirrorHost(mirrorPanel, settings);
        mirror.VideoSizeChanged += delegate { FitMirrorWindow(); };
        mirror.StateChanged += delegate(string text, bool ready) {
            connectionDot.ForeColor = ready ? UiTheme.Green : Muted;
            placeholder.Text = text; placeholder.Visible = !ready;
            if (!ready && run != null) CancelRun();
            if (ready)
            {
                if (conversationSerial != null && conversationSerial != mirror.DeviceSerial)
                    ResetConversation("已切换手机，开始新对话。");
                conversationSerial = mirror.DeviceSerial;
            }
            if (run == null) status.Text = text;
        };
        mirror.ProtectionChanged += delegate(bool secure) {
            placeholder.Text = "此页面受到安全保护\n\n登录与验证码内容只在手机上显示。\n请在手机完成后，回到这里继续。";
            placeholder.Visible = secure || !mirror.Connected; if (secure) placeholder.BringToFront();
            if (run == null) status.Text = secure ? "请在手机完成登录或验证，画面恢复后可继续使用。" : "手机画面已恢复。";
        };
        toggleChat.Click += delegate { SetChatExpanded(!ChatExpanded); };
        reconnect.Click += async delegate { await ReconnectVideo(); };
        repairView.Click += async delegate { await ReconnectVideo(); };
        stop.Click += delegate { CancelRun(); };
        send.Click += async delegate { await StartTask(); };
        configure.Click += delegate {
            using (var form = new ModelForm(api, PlayRequestCue))
            {
                if (form.ShowDialog(this) != DialogResult.OK) return;
                bool reset = !ApiSettings.SameService(api.BaseUrl, form.Value.BaseUrl) ||
                    api.ControlsOnly != form.Value.ControlsOnly || api.Key != form.Value.Key;
                api = form.Value;
                if (reset) ResetConversation("模型连接或隐私选项已变化，开始新对话。");
                UpdateModel();
            }
        };
        mirrorPreferences.Click += delegate {
            using (var form = new SettingsForm(mirrorSettings))
                if (form.ShowDialog(this) == DialogResult.OK && SavePreferences())
                { TopMost = mirrorSettings.Topmost; status.Text = "设置已保存，点击“重连”应用新的投屏设置。"; }
        };
        chooseDevice.Click += async delegate {
            if (run != null || mirror.Connecting) return;
            using (var form = new DeviceForm(mirrorSettings.Serial, Program.ConnectedDevices))
            {
                if (form.ShowDialog(this) != DialogResult.OK) return;
                string previous = mirrorSettings.Serial;
                mirrorSettings.Serial = form.SelectedSerial;
                if (!SavePreferences()) { mirrorSettings.Serial = previous; return; }
            }
            await ReconnectVideo();
        };
        clear.Click += delegate { ResetConversation("新对话已开始。你可以说：打开计算器，算一下 123 × 45。"); };
        UpdateModel();
        Add("助手", "想让手机做什么？\n\n试试：打开计算器，计算 123 × 12。\n\n我会在不确定时先提问。登录与验证码请在手机上完成。");
        if (loadError.Length != 0) Add("提示", loadError);
        Shown += async delegate { SetChatExpanded(settings.ChatExpanded, false); if (autoConnect) await ReconnectVideo(false); };
        SizeChanged += delegate { FitMirrorWindow(); };
        FormClosing += delegate(object sender, FormClosingEventArgs e) {
            if (run != null) { e.Cancel = true; closeAfterStop = true; CancelRun(); }
            else { lifetime.Cancel(); mirror.Dispose(); tips.Dispose(); }
        };
    }
    private Button ShortcutButton(string caption)
    {
        Button button = Button(caption, false);
        button.MinimumSize = new Size(85, 32);
        button.Size = new Size(102, 34);
        button.Font = new Font(Font.FontFamily, 9);
        return button;
    }

    private void AddShortcut(string caption, string example)
    {
        Button button = ShortcutButton(caption);
        tips.SetToolTip(button, "填入示例，发送前可以修改");
        button.Click += delegate {
            if (run != null || answer != null || input.TextLength != 0) return;
            input.Text = example;
            input.SelectionStart = input.TextLength;
            input.Focus();
        };
        shortcuts.Controls.Add(button);
    }

    private void CopyPreview()
    {
        QuickCalculation value;
        if (answer != null || run != null || !QuickCalculation.TryParse(input.Text, out value)) return;
        try
        {
            CopyNumber(value.Result);
            ShowCopyMessage("已复制 " + value.Result + "，未发送指令。");
        }
        catch (System.Runtime.InteropServices.ExternalException)
        {
            ShowCopyMessage("剪贴板正忙，请稍后再试。");
        }
    }

    private void ShowCopyMessage(string message)
    {
        if (copyMessage == null || status.Text != copyMessage) statusBeforeCopy = status.Text;
        status.Text = copyMessage = message;
    }

    private void RefreshComposer()
    {
        bool blank = String.IsNullOrWhiteSpace(input.Text);
        shortcuts.Visible = run == null && answer == null && input.TextLength == 0;
        if (answer != null || run != null) copyResult.Visible = false;
        if (answer != null) return;
        send.Enabled = run == null && !blank && input.TextLength <= 6000;
        if (run != null)
        {
            composerHint.Text = "任务进行中，可在左侧停止";
            composerHint.ForeColor = Muted;
            composer.Border = UiTheme.Line;
            tips.SetToolTip(composerHint, "");
            composer.Invalidate();
            return;
        }
        QuickCalculation preview;
        bool local = QuickCalculation.TryParse(input.Text, out preview);
        copyResult.Visible = local;
        tips.SetToolTip(send, local && !api.ConfirmEach ?
            "先使用手机计算器。若要改用模型，会再征得你的确认。" :
            (blank ? "请先填写指令" : "发送指令给模型，按设置提供当前页面信息"));
        send.Text = local && !api.ConfirmEach ? "在手机上计算" : "发送指令";
        composerHint.ForeColor = local ? Color.FromArgb(25, 112, 82) : Muted;
        if (local)
            composerHint.Text = (api.ConfirmEach ? "试算 · 发送将使用模型   " : "本地试算   ") + preview.Display;
        else if (input.TextLength > 6000)
        {
            composerHint.Text = "超出 " + (input.TextLength - 6000) + " 字，最多可输入 6000 字";
            composerHint.ForeColor = Color.FromArgb(174, 54, 38);
        }
        else if (!blank && String.IsNullOrWhiteSpace(api.Key))
            composerHint.Text = "此指令需要先配置模型";
        else
            composerHint.Text = "描述你想在手机上做什么";
        tips.SetToolTip(composerHint, composerHint.Text);
        composer.Border = local ? Color.FromArgb(147, 202, 181) : UiTheme.Line;
        composer.Invalidate();
    }

    internal void SetChatExpanded(bool expanded, bool resizeWindow = true, bool remember = true)
    {
        bool wasExpanded = ChatExpanded;
        Rectangle area = Screen.FromControl(this).WorkingArea;
        int videoWidth = mirror.Connected && !mirror.VideoSize.IsEmpty ? MirrorHost.WidthForHeight(mirrorPanel.ClientSize.Height, mirror.VideoSize) : mirrorPanel.ClientSize.Width;
        changingSidebar = true;
        SuspendLayout();
        try
        {
            if (expanded)
            {
                MinimumSize = new Size(200 + toolRail.Width + sidebar.Width, 600);
                sidebar.Visible = true;
                toggleChat.Active = true;
            }
            else
            {
                sidebar.Visible = false; MinimumSize = new Size(200 + toolRail.Width, 600);
                toggleChat.Active = false;
            }
            if (wasExpanded != expanded && resizeWindow && WindowState == FormWindowState.Normal)
                ClientSize = new Size(videoWidth + toolRail.Width + (expanded ? sidebar.Width : 0), ClientSize.Height);
        }
        finally { ResumeLayout(true); changingSidebar = false; }
        if (WindowState == FormWindowState.Normal && Right > area.Right) Left = Math.Max(area.Left, area.Right - Width);
        if (resizeWindow && remember)
        {
            mirrorSettings.ChatExpanded = expanded;
            try { mirrorSettings.Save(); } catch (IOException) { status.Text = "侧栏已切换，偏好暂时未保存。"; } catch (UnauthorizedAccessException) { status.Text = "侧栏已切换，偏好暂时未保存。"; }
        }
        if (expanded && run == null) input.Focus();
        FitMirrorWindow();
        if (mirror.Connected) Program.Log("AI sidebar " + (expanded ? "expanded" : "collapsed") + "; video=" + mirror.VideoSize + ", viewport=" + mirrorPanel.ClientSize);
    }
    private void FitMirrorWindow()
    {
        if (fittingMirror || changingSidebar || mirror == null || !mirror.Connected || mirror.VideoSize.IsEmpty || WindowState == FormWindowState.Minimized || mirrorPanel.Height < 1) return;
        fittingMirror = true;
        try
        {
            Rectangle area = Screen.FromControl(this).WorkingArea;
            int borders = Width - ClientSize.Width;
            if (WindowState == FormWindowState.Maximized) { WindowState = FormWindowState.Normal; Height = area.Height - 8; }
            int side = toolRail.Width + (ChatExpanded ? sidebar.Width : 0);
            int target = MirrorHost.WidthForHeight(mirrorPanel.ClientSize.Height, mirror.VideoSize) + side;
            int maximum = Math.Max(200, area.Width - borders - 12);
            if (target > maximum)
            {
                int desiredVideoHeight = (int)Math.Round((double)(maximum - side) * mirror.VideoSize.Height / mirror.VideoSize.Width);
                int chrome = ClientSize.Height - mirrorPanel.ClientSize.Height;
                ClientSize = new Size(maximum, Math.Max(MinimumSize.Height - (Height - ClientSize.Height), desiredVideoHeight + chrome));
                target = MirrorHost.WidthForHeight(mirrorPanel.ClientSize.Height, mirror.VideoSize) + side;
            }
            if (ClientSize.Width != target) ClientSize = new Size(target, ClientSize.Height);
            if (Right > area.Right) Left = Math.Max(area.Left, area.Right - Width);
            if (Bottom > area.Bottom) Top = Math.Max(area.Top, area.Bottom - Height);
        }
        finally { fittingMirror = false; }
    }
    private void ResetConversation(string message)
    {
        context.Clear(); transcript.ClearMessages(); input.Clear(); modelRequests = 0;
        UpdateModel(); Add("助手", message);
    }
    private bool SavePreferences()
    {
        try { mirrorSettings.Save(); return true; }
        catch (Exception ex)
        {
            if (!(ex is IOException) && !(ex is UnauthorizedAccessException)) throw;
            MessageBox.Show(this, "无法保存投屏设置。请检查应用配置目录的写入权限。", Title);
            return false;
        }
    }
    private void UpdateModel()
    {
        string name = String.IsNullOrWhiteSpace(api.Key) ? "待配置模型" : api.Model;
        if (name.Length > 23) name = name.Substring(0, 20) + "…";
        RefreshComposer();
        modelLabel.Text = name + (api.ControlsOnly ? " · 仅控件" : "") +
            (modelRequests == 0 ? "" : " · 请求 " + modelRequests + "/" + api.MaxRequests);
    }
    private void PlayRequestCue() { if (mirrorSettings.ModelRequestSound) RequestCue.Play(); }
    private void UI(Action action)
    {
        if (IsDisposed || Disposing) return;
        if (InvokeRequired) { try { BeginInvoke(action); } catch (InvalidOperationException) { } }
        else action();
    }
    private void Add(string who, string text)
    {
        UI(delegate {
            if (who == "请求开始") { modelRequests++; status.Text = text; UpdateModel(); PlayRequestCue(); return; }
            if (who == "请求结束") return;
            if (who == "状态") { status.Text = text; return; }
            transcript.Append(who, text);
            if (!ChatExpanded && IsHandleCreated && who != "操作") tips.SetToolTip(toggleChat, "有新消息，展开 AI 对话查看");
        });
    }
    private void Busy(bool value)
    {
        send.Enabled = input.Enabled = configure.Enabled = clear.Enabled = reconnect.Enabled = mirrorPreferences.Enabled = repairView.Enabled = chooseDevice.Enabled = !value;
        stop.Enabled = value;
        RefreshComposer();
    }
    private async Task ReconnectVideo(bool restart = true)
    {
        if (run != null || mirror.Connecting) return;
        chooseDevice.Enabled = reconnect.Enabled = repairView.Enabled = false;
        try
        {
            await mirror.Connect(lifetime.Token, restart);
        }
        finally { if (!IsDisposed) chooseDevice.Enabled = reconnect.Enabled = repairView.Enabled = run == null; }
    }
    private void CancelRun()
    { if (run != null) { run.Cancel(); status.Text = "正在停止，等待当前操作结束…"; } if (confirmation != null) confirmation.TrySetCanceled(); if (answer != null) answer.TrySetCanceled(); }
    private async Task<bool> Confirm(PhoneAction action, CancellationToken token)
    {
        var wait = new TaskCompletionSource<bool>();
        UI(delegate { SetChatExpanded(true, true, false); if (run != null) run.CancelAfter(Timeout.Infinite); confirmation = wait; approvalText.Text = action.Summary; approval.Visible = true; PlayRequestCue(); });
        using (token.Register(delegate { wait.TrySetCanceled(); }))
        {
            try { return await wait.Task.ConfigureAwait(false); }
            finally { UI(delegate { if (!Object.ReferenceEquals(confirmation, wait)) return; approval.Visible = false; confirmation = null; if (run != null) run.CancelAfter(TimeSpan.FromMinutes(10)); }); }
        }
    }
    internal async Task<string> Ask(AgentQuestion question, CancellationToken token)
    {
        var wait = new TaskCompletionSource<string>();
        UI(delegate {
            SetChatExpanded(true, true, false); if (run != null) run.CancelAfter(Timeout.Infinite);
            MinimumSize = new Size(200 + toolRail.Width + sidebar.Width, 720);
            answer = wait; currentQuestion = question; questionTitle.Text = question.Manual ? "请在手机上完成" : "需要你的回答"; questionText.Text = question.Text;
            questionText.ScrollBars = TextRenderer.MeasureText(question.Text, questionText.Font, new Size(Math.Max(100, questionText.Width - 8), 10000), TextFormatFlags.WordBreak | TextFormatFlags.TextBoxControl).Height > questionText.Height ? ScrollBars.Vertical : ScrollBars.None;
            questionChoices.Enabled = true;
            while (questionChoices.Controls.Count != 0) { var item = questionChoices.Controls[0]; questionChoices.Controls.Remove(item); item.Dispose(); }
            foreach (string choice in question.Choices)
            {
                string selected = choice; var button = Button(choice, false); button.AutoSize = false; button.MinimumSize = new Size(80, 30); button.Height = 32;
                button.Width = Math.Min(320, Math.Max(90, TextRenderer.MeasureText(choice, button.Font).Width + 22)); button.Margin = new Padding(0, 0, 6, 6);
                tips.SetToolTip(button, choice);
                button.Click += delegate { Respond(selected); }; questionChoices.Controls.Add(button);
            }
            shortcuts.Visible = false;
            questionCard.Visible = true; input.Enabled = send.Enabled = !question.Manual; input.Clear();
            composerHint.ForeColor = Muted;
            composer.Border = UiTheme.Line;
            tips.SetToolTip(composerHint, "");
            send.Text = question.Manual ? "请用上方按钮" : "回复并继续";
            PlayRequestCue();
            composerHint.Text = question.Manual ? "请直接在手机操作，完成后点击上方按钮" : "回答将发送给模型；请勿填写密码或验证码"; status.Text = question.Manual ? "等待你在手机完成，任务保持暂停。" : "等待你的回答，任务保持暂停。"; if (input.Enabled) input.Focus();
        });
        using (token.Register(delegate { wait.TrySetCanceled(); }))
        {
            try { return await wait.Task.ConfigureAwait(false); }
            finally { UI(delegate { if (!Object.ReferenceEquals(answer, wait)) return; questionCard.Visible = false; answer = null; currentQuestion = null; send.Text = "发送指令"; composerHint.Text = "描述你想在手机上做什么"; MinimumSize = new Size(200 + toolRail.Width + (ChatExpanded ? sidebar.Width : 0), 600); if (run != null) run.CancelAfter(TimeSpan.FromMinutes(10)); Busy(run != null); }); }
        }
    }
    internal void Respond(string response)
    {
        if (answer == null || String.IsNullOrWhiteSpace(response)) return;
        if (AgentQuestion.IsCancel(response)) { CancelRun(); return; }
        if (currentQuestion != null && currentQuestion.Manual && response.Trim() != AgentQuestion.Continue)
        { status.Text = "请在手机上完成后点击继续，不要在此处输入凭证。"; return; }
        input.Enabled = send.Enabled = false; questionChoices.Enabled = false; answer.TrySetResult(response.Trim()); input.Clear();
    }
    private async Task Paste(string text, CancellationToken token)
    {
        var wait = new TaskCompletionSource<bool>();
        UI(async delegate {
            try { token.ThrowIfCancellationRequested(); await ClipboardInput.Paste(this, text, token, mirror.Window); wait.TrySetResult(true); }
            catch (OperationCanceledException) { wait.TrySetCanceled(); }
            catch (Exception ex) { wait.TrySetException(ex); }
        });
        await wait.Task.ConfigureAwait(false);
    }
    private async Task StartTask()
    {
        string instruction = input.Text.Trim(); if (instruction.Length == 0) return;
        if (answer != null) { Respond(instruction); return; }
        if (run != null) return;
        if (input.TextLength > 6000) { Add("提示", "指令请控制在 6000 字以内。"); return; }
        if (!mirror.Connected || mirror.Connecting) { Add("提示", "手机画面尚未连接，请先点击侧边“重连”。"); return; }
        if (mirror.Protected) { Add("提示", "请先在手机上完成登录或验证，等投屏恢复后再发指令。"); return; }
        QuickCalculation quick;
        bool localTask = !api.ConfirmEach && QuickCalculation.TryParse(instruction, out quick);
        if (!localTask) try { api.Validate(); } catch (Exception ex) { Add("提示", ex.Message + " 请先打开“设置 → 模型设置”。"); return; }
        run = new CancellationTokenSource(TimeSpan.FromMinutes(10)); modelRequests = 0; UpdateModel(); Busy(true); Add("你", instruction); input.Clear();
        string outcome = "任务未完成";
        try
        {
            var agent = new Agent();
            outcome = await agent.Run(instruction, String.Join("\n", context), api, new PhoneBridge(mirror.DeviceSerial, api.PreferUi, detail => Add("状态", detail), api.ControlsOnly), Add, delegate { }, Confirm, Paste, run.Token, null, Ask);
            status.Text = "本次指令已结束。";
        }
        catch (OperationCanceledException)
        {
            outcome = "已停止，未确认任务完成";
            if (run.IsCancellationRequested) { Add("记录", "已停止。已经发出的手机操作无法撤销；未执行的操作已取消。"); status.Text = "已停止。"; }
            else { Add("提示", "模型请求超时，本次已停止，请检查网络后手动重试。"); status.Text = "请求超时。"; }
        }
        catch (HttpRequestException) { Add("提示", "无法连接模型服务，请检查网络、API 地址和代理设置。本次已停止。"); status.Text = "网络连接失败。"; }
        catch (Exception ex)
        {
            string message = ex.Message; if (api.Key.Length != 0) message = message.Replace(api.Key, "[已隐藏]");
            Add("提示", message); status.Text = "任务已停止。";
        }
        finally
        {
            if (modelRequests > 0) context.Add("用户：" + instruction + "\n结果：" + (outcome.Length > 1200 ? outcome.Substring(0, 1200) : outcome));
            while (context.Count > 4) context.RemoveAt(0);
            run.Dispose(); run = null; Busy(false); if (ChatExpanded) input.Focus();
            if (closeAfterStop) Close();
        }
    }
}
