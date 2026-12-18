using System;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;

internal static class ClipboardInput
{
    [DllImport("user32.dll")] private static extern IntPtr GetForegroundWindow();
    [DllImport("user32.dll")] private static extern uint GetClipboardSequenceNumber();
    [DllImport("user32.dll")] private static extern short GetAsyncKeyState(int key);
    [DllImport("user32.dll", SetLastError = true)] private static extern uint SendInput(uint count, INPUT[] inputs, int size);
    [StructLayout(LayoutKind.Sequential)] private struct INPUT { public uint type; public UNION data; }
    [StructLayout(LayoutKind.Explicit)] private struct UNION
    { [FieldOffset(0)] public KEYBOARD key; [FieldOffset(0)] public MOUSE mouse; }
    [StructLayout(LayoutKind.Sequential)] private struct KEYBOARD
    { public ushort vk, scan; public uint flags, time; public UIntPtr extra; }
    [StructLayout(LayoutKind.Sequential)] private struct MOUSE
    { public int x, y; public uint mouseData, flags, time; public UIntPtr extra; }
    private static INPUT Stroke(ushort key, bool up)
    { return new INPUT { type = 1, data = new UNION { key = new KEYBOARD { vk = key, flags = up ? 2u : 0u } } }; }
    // Call on the UI STA thread. Text is never passed to a shell or written to disk.
    internal static async Task Paste(Form owner, string text, CancellationToken token, IntPtr embeddedWindow)
    {
        IntPtr window = embeddedWindow;
        if (window == IntPtr.Zero || !MirrorWindow.IsWindow(window)) throw new Exception("手机画面已断开，请先点击侧边“重连”。");
        token.ThrowIfCancellationRequested();
        if (new[] { 0x10, 0x11, 0x12 }.Any(k => (GetAsyncKeyState(k) & 0x8000) != 0))
            throw new Exception("检测到键盘修饰键仍被按住，请松开 Ctrl / Shift / Alt 后重试。");
        uint initial = GetClipboardSequenceNumber();
        var previous = Clipboard.GetDataObject();
        if (previous != null && previous.GetFormats(false).Any(f =>
            f != DataFormats.Text && f != DataFormats.UnicodeText && f != DataFormats.OemText && f != DataFormats.Locale && f != DataFormats.StringFormat))
            throw new Exception("电脑剪贴板包含图片、文件或富文本。为保留原内容，本次未粘贴。请先复制一段纯文本再试。");
        string oldText = Clipboard.ContainsText() ? Clipboard.GetText() : null;
        bool copied = false;
        uint sequence = 0;
        try
        {
            owner.Activate();
            if (!MirrorWindow.Focus(owner.Handle, window)) throw new Exception("手机画面未能获得输入焦点，未输入文字，请重试。");
            await Task.Delay(180, token);
            if (!MirrorWindow.HasFocus(owner.Handle, window)) throw new Exception("手机画面的输入焦点发生变化，未输入文字，请重试。");
            token.ThrowIfCancellationRequested();
            if (GetClipboardSequenceNumber() != initial) throw new Exception("剪贴板已变化，本次未覆盖或粘贴。");
            Clipboard.SetText(text); copied = true;
            sequence = GetClipboardSequenceNumber();
            token.ThrowIfCancellationRequested();
            if (!MirrorWindow.HasFocus(owner.Handle, window) || Clipboard.GetText() != text)
                throw new Exception("输入焦点或剪贴板已变化，本次未粘贴。");
            INPUT[] keys = { Stroke(0xA4, false), Stroke(0x56, false), Stroke(0x56, true), Stroke(0xA4, true) };
            if (SendInput((uint)keys.Length, keys, Marshal.SizeOf(typeof(INPUT))) != keys.Length)
            {
                SendInput(1, new[] { Stroke(0xA4, true) }, Marshal.SizeOf(typeof(INPUT)));
                throw new Exception("粘贴按键未完整发出，请检查手机输入框后重试。");
            }
            // scrcpy reads the clipboard asynchronously after receiving Alt+V.
            await Task.Delay(650);
            token.ThrowIfCancellationRequested();
        }
        finally
        {
            try
            {
                if (copied && sequence == GetClipboardSequenceNumber() && Clipboard.ContainsText() && Clipboard.GetText() == text)
                { if (oldText != null) Clipboard.SetText(oldText); else Clipboard.Clear(); }
            }
            catch (ExternalException) { }
            if (!owner.IsDisposed && GetForegroundWindow() == owner.Handle) owner.Activate();
        }
    }
}
