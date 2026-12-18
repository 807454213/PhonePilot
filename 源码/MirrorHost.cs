using System;
using System.Diagnostics;
using System.Drawing;
using System.Runtime.InteropServices;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;

internal static class MirrorWindow
{
    [DllImport("user32.dll", SetLastError = true)] private static extern IntPtr SetParent(IntPtr child, IntPtr parent);
    [DllImport("user32.dll")] internal static extern IntPtr GetParent(IntPtr child);
    [DllImport("user32.dll")] internal static extern bool IsWindow(IntPtr window);
    [DllImport("user32.dll")] internal static extern bool IsWindowVisible(IntPtr window);
    [DllImport("user32.dll")] internal static extern IntPtr GetAncestor(IntPtr window, uint flag);
    [DllImport("user32.dll")] internal static extern IntPtr GetForegroundWindow();
    [DllImport("user32.dll")] private static extern bool SetForegroundWindow(IntPtr window);
    [DllImport("user32.dll")] private static extern IntPtr SetFocus(IntPtr window);
    [DllImport("user32.dll")] private static extern bool ShowWindow(IntPtr window, int command);
    [DllImport("user32.dll")] private static extern bool SetWindowPos(IntPtr window, IntPtr insertAfter, int x, int y, int width, int height, uint flags);
    [DllImport("user32.dll")] private static extern bool PostMessage(IntPtr window, uint message, IntPtr wParam, IntPtr lParam);
    [DllImport("user32.dll", EntryPoint = "GetWindowLong")] private static extern int GetStyle32(IntPtr window, int index);
    [DllImport("user32.dll", EntryPoint = "GetWindowLongPtr")] private static extern IntPtr GetStyle64(IntPtr window, int index);
    [DllImport("user32.dll", EntryPoint = "SetWindowLong")] private static extern int SetStyle32(IntPtr window, int index, int value);
    [DllImport("user32.dll", EntryPoint = "SetWindowLongPtr")] private static extern IntPtr SetStyle64(IntPtr window, int index, IntPtr value);
    [DllImport("user32.dll")] private static extern uint GetWindowThreadProcessId(IntPtr window, IntPtr processId);
    [DllImport("kernel32.dll")] private static extern uint GetCurrentThreadId();
    [DllImport("user32.dll")] private static extern bool AttachThreadInput(uint current, uint target, bool attach);
    [DllImport("user32.dll")] private static extern bool GetGUIThreadInfo(uint thread, ref GUIINFO info);
    [DllImport("user32.dll")] private static extern bool GetClientRect(IntPtr window, out RECT rect);
    [StructLayout(LayoutKind.Sequential)] private struct RECT { public int left, top, right, bottom; }
    [StructLayout(LayoutKind.Sequential)] private struct GUIINFO
    { public int size, flags; public IntPtr active, focus, capture, menuOwner, moveSize, caret; public RECT caretRect; }
    internal static long Style(IntPtr window, int index)
    { return IntPtr.Size == 8 ? GetStyle64(window, index).ToInt64() : (uint)GetStyle32(window, index); }
    private static void SetStyle(IntPtr window, int index, long value)
    { if (IntPtr.Size == 8) SetStyle64(window, index, new IntPtr(value)); else SetStyle32(window, index, unchecked((int)value)); }
    internal static void Embed(IntPtr window, IntPtr container, Size size)
    {
        if (!IsWindow(window)) throw new Exception("投屏画面已关闭，请点击“重连”。");
        ShowWindow(window, 0);
        long style = Style(window, -16);
        style &= ~(0x80000000L | 0x00C00000L | 0x00040000L | 0x00080000L | 0x00020000L | 0x00010000L);
        SetStyle(window, -16, style | 0x40000000L);
        SetStyle(window, -20, Style(window, -20) & ~(0x00040000L | 0x00000008L));
        SetParent(window, container);
        if (GetParent(window) != container) throw new Exception("未能把投屏嵌入主窗口，请点击“重连”。");
        SetWindowPos(window, new IntPtr(-2), 0, 0, Math.Max(1, size.Width), Math.Max(1, size.Height), 0x0020 | 0x0010 | 0x0040);
        ShowWindow(window, 4);
    }
    internal static void Resize(IntPtr window, Size size)
    { if (IsWindow(window)) SetWindowPos(window, IntPtr.Zero, 0, 0, Math.Max(1, size.Width), Math.Max(1, size.Height), 0x0004 | 0x0010); }
    internal static Size ClientSize(IntPtr window) { RECT rect; return GetClientRect(window, out rect) ? new Size(rect.right - rect.left, rect.bottom - rect.top) : Size.Empty; }
    internal static void Close(IntPtr window) { if (IsWindow(window)) PostMessage(window, 0x0010, IntPtr.Zero, IntPtr.Zero); }
    internal static void Visible(IntPtr window, bool visible) { if (IsWindow(window)) ShowWindow(window, visible ? 4 : 0); }
    internal static bool HasFocus(IntPtr root, IntPtr child)
    {
        if (GetForegroundWindow() != root) return false;
        var info = new GUIINFO { size = Marshal.SizeOf(typeof(GUIINFO)) };
        return GetGUIThreadInfo(0, ref info) && info.focus == child;
    }
    internal static bool Focus(IntPtr root, IntPtr child)
    {
        if (!IsWindow(child) || GetAncestor(child, 2) != root) return false;
        SetForegroundWindow(root);
        uint current = GetCurrentThreadId(), target = GetWindowThreadProcessId(child, IntPtr.Zero);
        bool attached = current != target && AttachThreadInput(current, target, true);
        try { SetFocus(child); }
        finally { if (attached) AttachThreadInput(current, target, false); }
        return HasFocus(root, child);
    }
}

internal sealed class MirrorHost : IDisposable
{
    private readonly Panel container;
    private readonly Settings settings;
    private Process process;
    private bool starting, disposed;
    private bool checkingProtection, watchProtection;
    private DateTime lastProtectionCheck;
    private PhoneBridge bridge;
    internal string DeviceSerial { get; private set; }
    internal bool Connecting { get { return starting; } }
    private readonly CancellationTokenSource lifetime = new CancellationTokenSource();
    private readonly System.Windows.Forms.Timer monitor;
    internal IntPtr Window { get; private set; }
    internal Size DisplaySize { get { return container.ClientSize; } }
    internal Size VideoSize { get; private set; }
    internal bool Connected { get { return Window != IntPtr.Zero && MirrorWindow.IsWindow(Window); } }
    internal bool Protected { get; private set; }
    internal event Action<string, bool> StateChanged;
    internal event Action<bool> ProtectionChanged;
    internal event Action<Size> VideoSizeChanged;
    internal MirrorHost(Panel panel, Settings value)
    {
        container = panel; settings = value;
        container.SizeChanged += delegate { Fit(); };
        monitor = new System.Windows.Forms.Timer { Interval = 350 };
        monitor.Tick += async delegate {
            if (Window != IntPtr.Zero && !MirrorWindow.IsWindow(Window))
            { Window = IntPtr.Zero; VideoSize = Size.Empty; Protected = false; ReleaseProcess(); State("手机连接已断开，点击“重连”恢复。", false); }
            else Fit();
            if (!Connected || !watchProtection || checkingProtection || DateTime.UtcNow - lastProtectionCheck < TimeSpan.FromSeconds(2)) return;
            checkingProtection = true; lastProtectionCheck = DateTime.UtcNow;
            try
            {
                if (bridge == null) bridge = new PhoneBridge(DeviceSerial);
                var current = bridge;
                var state = await current.ReadWindowState(lifetime.Token);
                if (!disposed && Connected && current == bridge) SetProtected(state.Protected);
            }
            catch (OperationCanceledException) { }
            catch { /* Metadata failure does not imply a broken video stream. Keep the last known protection state. */ }
            finally { checkingProtection = false; }
        };
        monitor.Start();
    }
    private void State(string text, bool ready) { if (StateChanged != null && !disposed) StateChanged(text, ready); }
    internal void Attach(Process candidate, IntPtr handle)
    {
        Size initial = MirrorWindow.ClientSize(handle);
        Program.Log("Embedding video window; initial=" + initial + ", viewport=" + container.ClientSize);
        MirrorWindow.Embed(handle, container.Handle, container.ClientSize);
        Program.Log("Video window embedded");
        process = candidate; Window = handle;
        if (VideoSize.IsEmpty && initial.Width > 0 && initial.Height > 0) VideoSize = initial;
        if (VideoSizeChanged != null && !VideoSize.IsEmpty) VideoSizeChanged(VideoSize);
        Program.Log("Video layout ready; video=" + VideoSize + ", viewport=" + container.ClientSize);
        State("已连接 · 手机画面", true);
    }
    internal static Size TextureSize(string line)
    {
        Match match = Regex.Match(line, @"\bTexture(?:\s*\([^)]*\))?:\s*(\d+)x(\d+)");
        int width, height;
        return match.Success && Int32.TryParse(match.Groups[1].Value, out width) && Int32.TryParse(match.Groups[2].Value, out height) &&
            width > 0 && height > 0 && width <= 10000 && height <= 10000 ? new Size(width, height) : Size.Empty;
    }
    internal static int WidthForHeight(int height, Size video)
    { return video.Width > 0 && video.Height > 0 ? Math.Max(1, (int)Math.Round((double)height * video.Width / video.Height)) : 0; }
    internal void Output(Process source, string line)
    {
        if (line == null) return; Size size = TextureSize(line);
        if (size.IsEmpty || disposed) return;
        try { container.BeginInvoke(new Action(delegate { if (!disposed && source == process && size != VideoSize) { VideoSize = size; if (VideoSizeChanged != null) VideoSizeChanged(size); } })); }
        catch (InvalidOperationException) { }
    }
    internal async Task Connect(CancellationToken token, bool restart = false)
    {
        if (starting || disposed) return;
        if (Connected && !restart) return;
        starting = true;
        watchProtection = true;
        Process candidate = null;
        try
        {
            if (restart) { Stop(); await Task.Delay(450, token); }
            State("正在连接手机…", false);
            // A matching window title cannot prove which device an existing scrcpy process controls.
            string serial = null;
            ProcessStartInfo start = await Task.Run(() => Program.MirrorStartInfo(settings, true, out serial), token);
            token.ThrowIfCancellationRequested();
            candidate = new Process { StartInfo = start };
            candidate.OutputDataReceived += delegate(object sender, DataReceivedEventArgs e) { Output((Process)sender, e.Data); };
            candidate.ErrorDataReceived += delegate(object sender, DataReceivedEventArgs e) { Output((Process)sender, e.Data); };
            DeviceSerial = serial; bridge = null;
            process = candidate;
            candidate.Start(); candidate.BeginOutputReadLine(); candidate.BeginErrorReadLine();
            var timer = Stopwatch.StartNew(); IntPtr handle = IntPtr.Zero;
            while (timer.ElapsedMilliseconds < 16000)
            {
                token.ThrowIfCancellationRequested();
                candidate.Refresh();
                if (candidate.HasExited) throw new Exception("投屏组件已退出，请检查手机连接后重连。");
                handle = candidate.MainWindowHandle;
                if (handle != IntPtr.Zero) break;
                await Task.Delay(100, token);
            }
            token.ThrowIfCancellationRequested();
            if (handle == IntPtr.Zero) throw new Exception("等待手机画面超时，请检查 USB 连接后重连。");
            Attach(candidate, handle); candidate = null;
        }
        catch (OperationCanceledException) { }
        catch (Exception ex) { State(ex.Message, false); }
        finally
        {
            if (candidate != null) { try { if (!candidate.HasExited) candidate.Kill(); } catch (InvalidOperationException) { } if (Object.ReferenceEquals(process, candidate)) { DeviceSerial = null; process = null; } candidate.Dispose(); }
            starting = false;
        }
    }
    internal void SetProtected(bool value)
    {
        if (Protected == value) return;
        Protected = value; MirrorWindow.Visible(Window, !value);
        if (ProtectionChanged != null) ProtectionChanged(value);
    }
    private void Fit()
    {
        if (Connected && container.ClientSize != MirrorWindow.ClientSize(Window))
            MirrorWindow.Resize(Window, container.ClientSize);
    }
    private void ReleaseProcess()
    { bridge = null; DeviceSerial = null; if (process != null) { process.Dispose(); process = null; } }
    internal void Stop()
    {
        MirrorWindow.Close(Window); Window = IntPtr.Zero;
        VideoSize = Size.Empty;
        Protected = false;
        if (process != null)
        {
            try { if (!process.HasExited && !process.WaitForExit(800)) process.Kill(); }
            catch (InvalidOperationException) { }
            ReleaseProcess();
        }
    }
    public void Dispose() { if (disposed) return; disposed = true; lifetime.Cancel(); monitor.Stop(); monitor.Dispose(); Stop(); }
}
