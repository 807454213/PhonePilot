using System;
using System.Globalization;
using System.Text.RegularExpressions;

internal sealed class PhoneWindowState
{
    internal string Package = "";
    internal bool Protected, Locked;
    internal static PhoneWindowState Parse(string dump)
    {
        var state = new PhoneWindowState();
        state.Locked = Regex.IsMatch(dump, @"mShowingLockscreen=true|isStatusBarKeyguard=true|mDreamingLockscreen=true");
        var focus = Regex.Match(dump, @"mCurrentFocus=Window\{([A-Za-z0-9]+)\s+u\d+\s+([A-Za-z0-9_.]+)/");
        if (!focus.Success) return state;
        state.Package = focus.Groups[2].Value;
        string block = Regex.Match(dump, @"(?ms)^\s*Window #\d+ Window\{" + Regex.Escape(focus.Groups[1].Value) + @"\b.*?(?=^\s*Window #|\z)").Value;
        // mAttrs may contain nested braces, so read the actual flags line rather than the first closing brace.
        var flags = Regex.Match(block, @"(?m)(?:^|[\s{])fl=([^\r\n]*)").Groups[1].Value.Trim();
        state.Protected = Regex.IsMatch(flags, @"\bSECURE\b");
        long bits;
        string hex = Regex.Match(flags, @"^(?:0x)?([A-Fa-f0-9]+)(?:\s|$)").Groups[1].Value;
        if (hex.Length != 0 && Int64.TryParse(hex, NumberStyles.HexNumber, CultureInfo.InvariantCulture, out bits)) state.Protected |= (bits & 0x2000) != 0;
        return state;
    }
}

internal sealed class ProtectedScreenException : Exception
{ internal ProtectedScreenException() : base("当前页面启用了安全显示保护，截图和投屏会隐藏内容。请在手机上完成登录或验证，再继续任务。") { } }

internal sealed class ScreenUnavailableException : Exception
{ internal ScreenUnavailableException(string message = "当前手机画面暂时无法读取。请在手机上确认页面已准备好，再继续任务。") : base(message) { } }
