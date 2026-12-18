using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.IO;
using System.Globalization;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;

internal sealed class PhoneSnapshot
{
    internal string Id = Guid.NewGuid().ToString("N"), Package, ImageBase64;
    internal int Width, Height;
    internal byte[] Thumbnail;
    internal List<UiElement> Elements = new List<UiElement>();
    internal bool HasControls { get { return Elements.Count >= 4 && Elements.Any(e => e.Clickable); } }
}

internal sealed class PhoneAction
{
    internal string Kind, Observation, Reason, Risk, Text, Package, Key, ElementId, Question, TargetLabel = "";
    internal string[] Choices = new string[0];
    internal int X, Y, X2, Y2, Duration;
    internal bool Confirmed;
    private static int Number(Dictionary<string, object> d, string name, int min, int max)
    {
        object v;
        decimal number;
        bool exists = d.TryGetValue(name, out v);
        bool numeric = v is int || v is long || v is decimal || v is double || v is float || v is string;
        if (!exists || !numeric || !Decimal.TryParse(Convert.ToString(v, CultureInfo.InvariantCulture), NumberStyles.Float, CultureInfo.InvariantCulture, out number) ||
            Decimal.Truncate(number) != number || number < min || number > max)
            throw new ActionParameterException(name, "需要 " + min + ".." + max + " 范围的整数；不能缺失、带小数部分或越界。坐标使用 0..1000，不能使用设备像素。");
        return (int)number;
    }
    internal static PhoneAction Parse(Dictionary<string, object> call)
    {
        object f;
        if (call == null || !call.TryGetValue("function", out f) || !(f is Dictionary<string, object>)) throw new Exception("工具调用格式无效。");
        var function = (Dictionary<string, object>)f;
        if (J.Str(function, "name") != "phone_action") throw new Exception("模型请求了未开放的工具，已停止。");
        var d = J.Decode(J.Str(function, "arguments"));
        if (d == null) throw new Exception("模型操作参数为空。");
        string[] allowed = { "action", "observation_id", "reason", "risk", "x", "y", "x2", "y2", "duration_ms", "text", "package", "key", "element_id", "question", "choices" };
        if (d.Keys.Any(k => !allowed.Contains(k))) throw new Exception("模型操作包含未开放的参数。");
        var a = new PhoneAction { Kind = J.Str(d, "action"), Observation = J.Str(d, "observation_id"), Reason = J.Str(d, "reason"),
            Risk = J.Str(d, "risk"), Text = J.Str(d, "text"), Package = J.Str(d, "package"), Key = J.Str(d, "key"), ElementId = J.Str(d, "element_id"), Question = J.Str(d, "question") };
        if (!new[] { "tap", "tap_node", "inspect_screen", "long_press", "swipe", "key", "input_text", "open_app", "wait", "ask_user", "finish" }.Contains(a.Kind) ||
            !new[] { "normal", "sensitive" }.Contains(a.Risk) || !Regex.IsMatch(a.Observation, "^[a-f0-9]{32}$") ||
            String.IsNullOrWhiteSpace(a.Reason) || a.Reason.Length > 300) throw new Exception("模型操作类型、画面编号或说明无效。");
        if (a.Kind == "tap" || a.Kind == "long_press" || a.Kind == "swipe")
        { a.X = Number(d, "x", 0, 1000); a.Y = Number(d, "y", 0, 1000); }
        if (a.Kind == "swipe")
        { a.X2 = Number(d, "x2", 0, 1000); a.Y2 = Number(d, "y2", 0, 1000); a.Duration = Number(d, "duration_ms", 200, 1500); }
        if (a.Kind == "wait") a.Duration = Number(d, "duration_ms", 200, 3000);
        if (a.Kind == "tap_node" && !Regex.IsMatch(a.ElementId, "^n[0-9]{1,3}$")) throw new ActionParameterException("element_id", "需要当前观察中的控件编号，例如 n3。");
        if (a.Kind == "ask_user")
        {
            if (String.IsNullOrWhiteSpace(a.Question) || a.Question.Length > 1500) throw new ActionParameterException("question", "需要一句明确的问题，最多1500字。");
            var choices = J.Array(d, "choices");
            if (choices.Length > 4 || choices.Any(c => !(c is string) || ((string)c).Length > 80 || String.IsNullOrWhiteSpace((string)c))) throw new ActionParameterException("choices", "最多4个简短文字选项。");
            a.Choices = choices.Cast<string>().ToArray();
        }
        if (a.Kind == "finish" && (String.IsNullOrWhiteSpace(a.Text) || a.Text.Length > 4000)) throw new ActionParameterException("text", "需要填写已核对的任务结果，最多4000字。");
        if (a.Kind == "key" && !new[] { "home", "back", "recents", "enter" }.Contains(a.Key)) throw new Exception("该按键未开放。");
        if (a.Kind == "input_text" && (a.Text.Length == 0 || a.Text.Length > 2000 || a.Text.Any(Char.IsControl)))
            throw new Exception("输入文字应为 1 到 2000 个字符，且不能包含换行或控制字符。");
        if (a.Kind == "open_app" && !Regex.IsMatch(a.Package, @"^[A-Za-z][A-Za-z0-9_]*(\.[A-Za-z0-9_]+)+$"))
            throw new Exception("应用包名无效。");
        return a;
    }
    internal void Bind(PhoneSnapshot scene)
    {
        if (Kind != "tap_node") return;
        var node = scene.Elements.SingleOrDefault(e => e.Id == ElementId);
        if (node == null || !node.Clickable) throw new ActionParameterException("element_id", "当前可点击控件中不存在该编号；需要外观定位时请调用 inspect_screen。");
        string resource = (node.ResourceId ?? "").Split('/').Last().Replace('_', ' ');
        TargetLabel = (node.Text + " " + node.Description + " " + resource).Trim();
    }
    internal bool NeedsConfirmation
    {
        get { return Risk == "sensitive" || Key == "enter" || Regex.IsMatch(Reason + " " + TargetLabel,
            @"发送|提交|付款|支付|转账|下单|购买|删除|清空|卸载|发布|授权|登录|验证码|密码|\b(send|submit|pay|delete|purchase|publish|password)\b", RegexOptions.IgnoreCase); }
    }
    internal string Summary
    {
        get
        {
            if (Kind == "input_text") return Reason + "\n输入：" + Text;
            if (Kind == "open_app") return Reason + "\n应用：" + Package;
            if (Kind == "tap_node") return Reason + "（控件 " + ElementId + "）\n目标：" + TargetLabel;
            if (Kind == "key") return Reason + "（" + Key + "）";
            if (Kind == "tap" || Kind == "long_press") return Reason + "（" + X + ", " + Y + "）";
            return Reason;
        }
    }
}

internal interface IPhoneBridge
{
    Task<string> InstalledApps(CancellationToken token);
    Task<PhoneSnapshot> Capture(CancellationToken token);
    Task Execute(PhoneAction a, PhoneSnapshot scene, Func<string, CancellationToken, Task> paste, CancellationToken token);
}

internal sealed class PhoneBridge : IPhoneBridge, IFastPhone
{
    private readonly string adb, serial;
    private HashSet<string> packages;
    private readonly bool preferUi, controlsOnly;
    private readonly Action<string> checkStatus;
    private static readonly Dictionary<string, DateTime> EmptyUi = new Dictionary<string, DateTime>();
    internal PhoneBridge(string selectedSerial, bool readControls = false, Action<string> validationStatus = null, bool localImagesOnly = false)
    {
        adb = Path.Combine(Path.GetDirectoryName(Program.FindScrcpy()), "adb.exe"); serial = selectedSerial;
        if (!AdbDevice.ValidSerial(serial)) throw new Exception("手机编号无效。");
        controlsOnly = localImagesOnly; preferUi = readControls || controlsOnly; checkStatus = validationStatus;
    }
    private Task<byte[]> Run(string command, CancellationToken token, int timeout)
    {
        return Task.Run(delegate {
            token.ThrowIfCancellationRequested();
            using (var p = new Process())
            {
                p.StartInfo = new ProcessStartInfo(adb, "-s " + serial + " " + command) { UseShellExecute = false, CreateNoWindow = true,
                    RedirectStandardOutput = true, RedirectStandardError = true };
                p.Start();
                using (var memory = new MemoryStream())
                {
                    Task output = p.StandardOutput.BaseStream.CopyToAsync(memory);
                    Task<string> error = p.StandardError.ReadToEndAsync();
                    var timer = Stopwatch.StartNew();
                    while (!p.WaitForExit(60))
                    {
                        if (token.IsCancellationRequested || timer.ElapsedMilliseconds > timeout)
                        {
                            try { p.Kill(); } catch (InvalidOperationException) { }
                            p.WaitForExit(2000); token.ThrowIfCancellationRequested();
                            throw new Exception("手机响应超时，已停止。请检查连接后重试。");
                        }
                    }
                    Task.WaitAll(output, error); token.ThrowIfCancellationRequested();
                    if (p.ExitCode != 0) throw new Exception("手机操作失败。请检查 USB 连接、调试授权和 USB 调试（安全设置）。");
                    if (memory.Length > 16 * 1024 * 1024) throw new Exception("手机返回的数据过大。");
                    return memory.ToArray();
                }
            }
        }, token);
    }
    private async Task<string> Text(string command, CancellationToken token)
    { return Encoding.UTF8.GetString(await Run(command, token, 12000).ConfigureAwait(false)); }
    internal async Task<PhoneWindowState> ReadWindowState(CancellationToken token)
    {
        string value = await Text("shell dumpsys window", token).ConfigureAwait(false);
        var state = PhoneWindowState.Parse(value);
        if (state.Package.Length != 0) return state;
        value = await Text("shell dumpsys activity activities", token).ConfigureAwait(false);
        Match m = Regex.Match(value, @"topResumedActivity=[^\r\n]*?\s([A-Za-z0-9_.]+)/");
        if (!m.Success) throw new Exception("无法确认手机当前页面，请解锁后重新尝试。");
        state.Package = m.Groups[1].Value; return state;
    }
    private async Task<string> Foreground(CancellationToken token)
    {
        var state = await ReadWindowState(token).ConfigureAwait(false);
        if (state.Locked) throw new ScreenUnavailableException();
        if (state.Protected) throw new ProtectedScreenException();
        return state.Package;
    }
    public Task<string> CurrentPackage(CancellationToken token) { return Foreground(token); }
    public async Task<UiTree> ReadUi(CancellationToken token)
    {
        try { return UiTree.Parse(Encoding.UTF8.GetString(await Run("exec-out uiautomator dump --compressed /dev/tty", token, 6500).ConfigureAwait(false))); }
        catch (OperationCanceledException) { throw; }
        catch { return new UiTree(); }
    }
    public async Task Tap(UiElement element, CancellationToken token)
    {
        if (await Foreground(token).ConfigureAwait(false) != "com.miui.calculator") throw new SceneChangedException();
        await Text("shell input tap " + element.Center.X + " " + element.Center.Y, token).ConfigureAwait(false);
    }
    public async Task OpenCalculator(CancellationToken token) { await OpenPackage("com.miui.calculator", token).ConfigureAwait(false); }
    private async Task OpenPackage(string package, CancellationToken token)
    {
        if (packages == null) await LoadPackages(token).ConfigureAwait(false);
        if (!packages.Contains(package)) throw new Exception("手机未安装指定应用。");
        string resolved = await Text("shell cmd package resolve-activity --brief -a android.intent.action.MAIN -c android.intent.category.LAUNCHER " + package, token).ConfigureAwait(false);
        Match component = Regex.Match(resolved, @"(?m)^" + Regex.Escape(package) + @"/[A-Za-z0-9_.$]+\s*$");
        if (!component.Success) throw new Exception("该应用没有可打开的主界面。");
        string output = await Text("shell am start -n '" + component.Value.Trim() + "'", token).ConfigureAwait(false);
        if (output.Contains("Error:") || output.Contains("Exception")) throw new Exception("手机未能打开该应用。");
    }
    private async Task LoadPackages(CancellationToken token)
    {
        string text = await Text("shell pm list packages", token).ConfigureAwait(false);
        packages = new HashSet<string>(Regex.Matches(text, @"package:([A-Za-z0-9_.]+)").Cast<Match>().Select(m => m.Groups[1].Value));
    }
    public async Task<string> InstalledApps(CancellationToken token)
    {
        if (packages == null) await LoadPackages(token).ConfigureAwait(false);
        string third = await Text("shell pm list packages -3", token).ConfigureAwait(false);
        var common = new[] { "com.android.settings", "com.miui.calculator", "com.android.calculator2", "com.android.deskclock", "com.android.camera", "com.miui.notes", "com.android.contacts", "com.android.mms", "com.miui.weather2", "com.android.browser", "com.android.chrome", "com.android.calendar", "com.miui.gallery" };
        return "常用系统应用：" + String.Join(", ", common.Where(packages.Contains)) + "\n第三方应用：" + third.Replace("package:", "").Trim();
    }
    public Task<PhoneSnapshot> Capture(CancellationToken token) { return CaptureCore(token, preferUi, true); }
    internal Task<PhoneSnapshot> CaptureImage(CancellationToken token) { return CaptureCore(token, false, true); }
    private async Task<PhoneSnapshot> CaptureCore(CancellationToken token, bool controls, bool encodeImage)
    {
        string before = await Foreground(token).ConfigureAwait(false);
        bool queryUi = controls;
        if (!controlsOnly) lock (EmptyUi) { DateTime time; if (EmptyUi.TryGetValue(serial + "/" + before, out time) && DateTime.UtcNow - time < TimeSpan.FromMinutes(5)) queryUi = false; }
        Task<byte[]> screenshot = Run("exec-out screencap -p", token, 12000);
        UiTree tree = queryUi ? await ReadUi(token).ConfigureAwait(false) : new UiTree();
        byte[] png = await screenshot.ConfigureAwait(false);
        string after = await Foreground(token).ConfigureAwait(false);
        if (before != after) throw new ScreenUnavailableException("读取期间手机切换了应用，请在目标页面停留后继续。");
        if (tree.ContainsPassword) throw new ScreenUnavailableException("当前页面含有密码输入框。请在手机上完成验证并离开此页，再继续。");
        using (var stream = new MemoryStream(png))
        using (var image = Image.FromStream(stream))
        {
            var result = new PhoneSnapshot { Package = after, Width = image.Width, Height = image.Height };
            if (queryUi)
            {
                result.Elements = tree.Elements.Where(e => e.Package == after && e.Bounds.Right <= image.Width && e.Bounds.Bottom <= image.Height).ToList();
                if (!controlsOnly && !result.HasControls) lock (EmptyUi) { if (EmptyUi.Count > 40) EmptyUi.Clear(); EmptyUi[serial + "/" + before] = DateTime.UtcNow; }
            }
            result.Thumbnail = MakeThumbnail(image);
            if (result.Thumbnail.Count(b => b < 8) > result.Thumbnail.Length * 0.98) throw new ScreenUnavailableException();
            if (controlsOnly || !encodeImage || result.HasControls) return result;
            double ratio = Math.Min(1.0, 1600.0 / Math.Max(image.Width, image.Height));
            using (var scaled = new Bitmap((int)(image.Width * ratio), (int)(image.Height * ratio)))
            using (var g = Graphics.FromImage(scaled))
            using (var encoded = new MemoryStream())
            {
                g.InterpolationMode = InterpolationMode.HighQualityBicubic;
                g.DrawImage(image, 0, 0, scaled.Width, scaled.Height);
                scaled.Save(encoded, ImageFormat.Jpeg);
                result.ImageBase64 = Convert.ToBase64String(encoded.ToArray());
            }
            return result;
        }
    }
    private static byte[] MakeThumbnail(Image source)
    {
        using (var small = new Bitmap(40, 72))
        using (var g = Graphics.FromImage(small))
        {
            // Exclude status and navigation bars; clock changes should not invalidate a step.
            g.InterpolationMode = InterpolationMode.HighQualityBicubic; g.PixelOffsetMode = PixelOffsetMode.HighQuality;
            g.DrawImage(source, new Rectangle(0, 0, 40, 72), new Rectangle(0, source.Height / 20, source.Width, source.Height * 9 / 10), GraphicsUnit.Pixel);
            var bytes = new byte[40 * 72 * 3]; int i = 0;
            for (int y = 0; y < 72; y++) for (int x = 0; x < 40; x++)
            { var c = small.GetPixel(x, y); bytes[i++] = c.R; bytes[i++] = c.G; bytes[i++] = c.B; }
            return bytes;
        }
    }
    internal static bool SameScene(PhoneSnapshot a, PhoneSnapshot b)
    {
        if (a == null || b == null || a.Thumbnail == null || b.Thumbnail == null || a.Thumbnail.Length == 0 || a.Thumbnail.Length % 3 != 0 ||
            a.Package != b.Package || a.Width != b.Width || a.Height != b.Height || a.Thumbnail.Length != b.Thumbnail.Length) return false;
        int changed = 0;
        for (int i = 0; i < a.Thumbnail.Length; i += 3)
            if (Math.Abs(a.Thumbnail[i] - b.Thumbnail[i]) + Math.Abs(a.Thumbnail[i + 1] - b.Thumbnail[i + 1]) + Math.Abs(a.Thumbnail[i + 2] - b.Thumbnail[i + 2]) > 105) changed++;
        return changed < a.Thumbnail.Length / 3 * 0.18;
    }
    internal static bool ActionSceneValid(PhoneSnapshot observed, PhoneSnapshot fresh, bool confirmed)
    {
        if (!SameScene(observed, fresh)) return false;
        if (!confirmed) return true;
        if (observed.HasControls)
            return fresh.HasControls && UiTree.SameControls(observed.Elements, fresh.Elements);
        // Permit only low-amplitude rendering noise; visible local changes still invalidate confirmation.
        for (int i = 0; i < observed.Thumbnail.Length; i++)
            if (Math.Abs(observed.Thumbnail[i] - fresh.Thumbnail[i]) > 8) return false;
        return true;
    }
    internal static string SceneDifference(PhoneSnapshot observed, PhoneSnapshot fresh)
    {
        if (observed.Package != fresh.Package) return "前台应用已切换";
        if (observed.Width != fresh.Width || observed.Height != fresh.Height) return "手机方向或画面尺寸已变化";
        if (observed.HasControls && (!fresh.HasControls || !UiTree.SameControls(observed.Elements, fresh.Elements))) return "页面控件、文字或位置未能核对一致";
        return SameScene(observed, fresh) ? "确认前后存在局部画面差异，可能来自光标或动画" : "主画面内容未能核对一致";
    }
    internal static async Task VerifyBeforeAction(PhoneSnapshot scene, bool confirmed, Func<CancellationToken, Task<PhoneSnapshot>> capture,
        CancellationToken token, Action<string> status = null)
    {
        token.ThrowIfCancellationRequested();
        var fresh = await capture(token).ConfigureAwait(false);
        for (int retry = 0; !ActionSceneValid(scene, fresh, confirmed) && !scene.HasControls && SameScene(scene, fresh) && retry < 2; retry++)
        {
            if (status != null) status("正在本地复核光标或动画差异 · 不请求模型");
            await Task.Delay(retry == 0 ? 180 : 350, token).ConfigureAwait(false);
            fresh = await capture(token).ConfigureAwait(false);
        }
        token.ThrowIfCancellationRequested();
        if (!ActionSceneValid(scene, fresh, confirmed)) throw new SceneChangedException(SceneDifference(scene, fresh));
    }
    internal static int Pixel(int normalized, int extent) { return Math.Min(extent - 1, Math.Max(0, (int)Math.Round(normalized / 1000.0 * (extent - 1)))); }
    public async Task Execute(PhoneAction a, PhoneSnapshot scene, Func<string, CancellationToken, Task> paste, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        if (a.Observation != scene.Id) throw new Exception("操作引用了旧画面，已停止。");
        if (a.Kind == "wait") { await Task.Delay(a.Duration, token).ConfigureAwait(false); return; }
        if (a.NeedsConfirmation && !a.Confirmed) throw new Exception("敏感操作尚未确认，已停止。");
        bool confirmed = a.Confirmed;
        await VerifyBeforeAction(scene, confirmed, t => CaptureCore(t, confirmed && scene.HasControls, false), token, checkStatus).ConfigureAwait(false);
        token.ThrowIfCancellationRequested();
        int x = Pixel(a.X, scene.Width), y = Pixel(a.Y, scene.Height);
        switch (a.Kind)
        {
            case "tap_node":
                a.Bind(scene);
                var node = scene.Elements.Single(e => e.Id == a.ElementId);
                await Text("shell input tap " + node.Center.X + " " + node.Center.Y, token).ConfigureAwait(false); break;
            case "tap": await Text("shell input tap " + x + " " + y, token).ConfigureAwait(false); break;
            case "long_press": await Text("shell input swipe " + x + " " + y + " " + x + " " + y + " 800", token).ConfigureAwait(false); break;
            case "swipe": await Text("shell input swipe " + x + " " + y + " " + Pixel(a.X2, scene.Width) + " " + Pixel(a.Y2, scene.Height) + " " + a.Duration, token).ConfigureAwait(false); break;
            case "key":
                int code = a.Key == "home" ? 3 : a.Key == "back" ? 4 : a.Key == "recents" ? 187 : 66;
                await Text("shell input keyevent " + code, token).ConfigureAwait(false); break;
            case "open_app":
                await OpenPackage(a.Package, token).ConfigureAwait(false);
                break;
            case "input_text": await paste(a.Text, token).ConfigureAwait(false); break;
            default: throw new Exception("该操作未开放。");
        }
        await Task.Delay(a.Kind == "open_app" ? 400 : a.Kind == "swipe" ? 300 : 180, token).ConfigureAwait(false);
    }
}

internal sealed class SceneChangedException : Exception
{
    internal readonly string Detail;
    internal SceneChangedException(string detail = "操作前的页面校验未通过") : base(detail + "。本次没有执行操作。") { Detail = detail; }
}

internal sealed class ActionParameterException : Exception
{ internal ActionParameterException(string name, string detail) : base("模型操作参数无效：" + name + "。未执行操作。" + detail) { } }
