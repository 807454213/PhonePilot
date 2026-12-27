using System;
using System.Collections.Generic;
using System.IO;
using System.Diagnostics;
using System.Drawing;
using System.Reflection;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;

internal static class Tests
{
    private static int passed;
    private static void Check(string name, Action action)
    {
        try { action(); }
        catch (Exception error) { throw new Exception("FAILED " + name, error); }
        passed++; Console.WriteLine("PASS " + name);
    }
    private static void Assert(bool value) { if (!value) throw new Exception("Assertion failed"); }
    private static void Reject(Action action) { try { action(); } catch { return; } throw new Exception("Expected rejection"); }
    private static ApiSettings Config() { return new ApiSettings { Key = "fake-test-key-not-real" }; }
    private static Dictionary<string, object> Call(string id, string kind, params object[] extra)
    {
        var a = J.Obj("action", kind, "observation_id", id, "reason", "打开计算器", "risk", "normal");
        for (int i = 0; i < extra.Length; i += 2) a[(string)extra[i]] = extra[i + 1];
        return J.Obj("id", "call-1", "type", "function", "function", J.Obj("name", "phone_action", "arguments", J.Encode(a)));
    }
    private sealed class Handler : HttpMessageHandler
    {
        internal int Count;
        internal Func<Dictionary<string, object>, Dictionary<string, object>> Reply;
        internal HttpStatusCode Status = HttpStatusCode.OK;
        internal string Request;
        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken token)
        {
            Count++; Request = await request.Content.ReadAsStringAsync();
            Assert(request.Headers.Authorization.Parameter == "fake-test-key-not-real");
            return new HttpResponseMessage(Status) { Content = new StringContent(Status == HttpStatusCode.OK ? J.Encode(J.Obj("choices", new object[] { J.Obj("finish_reason", "stop", "message", Reply(J.Decode(Request))) })) : "sensitive raw error must never be shown") };
        }
    }
    private sealed class SlowHandler : HttpMessageHandler
    {
        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken token)
        { await Task.Delay(10000, token); return new HttpResponseMessage(HttpStatusCode.OK); }
    }
    private sealed class FakePhone : IPhoneBridge
    {
        internal int Captures, Executes, Inventories;
        internal bool Changed;
        internal Func<int, byte[]> Frame;
        internal int ProtectedCaptures, ProtectedExecutions;
        internal List<UiElement> Elements = new List<UiElement>();
        public Task<string> InstalledApps(CancellationToken t) { Inventories++; return Task.FromResult("test.inventory.only"); }
        public Task<PhoneSnapshot> Capture(CancellationToken t)
        { Captures++; if (ProtectedCaptures > 0) { ProtectedCaptures--; throw new ProtectedScreenException(); } return Task.FromResult(new PhoneSnapshot { Package = "test.app", Width = 1200, Height = 2670, ImageBase64 = "TEST_IMAGE", Thumbnail = Frame == null ? new byte[6] : Frame(Captures), Elements = Elements }); }
        public Task Execute(PhoneAction a, PhoneSnapshot s, Func<string, CancellationToken, Task> paste, CancellationToken t)
        { t.ThrowIfCancellationRequested(); if (ProtectedExecutions > 0) { ProtectedExecutions--; throw new ProtectedScreenException(); } if (Changed) throw new SceneChangedException(); Assert(a.Observation == s.Id); Executes++; return Task.FromResult(0); }
    }
    private static string SceneId(Dictionary<string, object> body)
    {
        var messages = (object[])body["messages"];
        var current = messages.Cast<Dictionary<string, object>>().Last(d => d.ContainsKey("content") && d["content"] is object[]);
        var blocks = (object[])current["content"];
        string text = J.Str((Dictionary<string, object>)blocks[0], "text");
        return System.Text.RegularExpressions.Regex.Match(text, "observation_id=([a-f0-9]{32})").Groups[1].Value;
    }
    private static UiTree CalculatorTree(string result)
    {
        var tree = new UiTree();
        for (int i = 0; i <= 9; i++) tree.Elements.Add(new UiElement { Id = "n" + i, Text = i.ToString(), Description = "", Package = "com.miui.calculator", ResourceId = "com.miui.calculator:id/digit_" + i, Clickable = true, Bounds = new Rectangle(i * 20, 20, 10, 10) });
        foreach (string item in new[] { "op_add", "op_sub", "op_mul", "op_div", "dec_point", "clear", "equal" })
            tree.Elements.Add(new UiElement { Id = "n" + tree.Elements.Count, Text = "", Description = item == "clear" ? "清除" : item == "equal" ? "等于" : "", Package = "com.miui.calculator", ResourceId = "com.miui.calculator:id/" + item, Clickable = true, Bounds = new Rectangle(20, 40, 10, 10) });
        tree.Elements.Add(new UiElement { Id = "n99", Text = result, Description = result, Package = "com.miui.calculator", ResourceId = "com.miui.calculator:id/expression", Clickable = true, Bounds = new Rectangle(0, 0, 200, 15) });
        return tree;
    }
    private sealed class FastPhone : IPhoneBridge, IFastPhone
    {
        internal readonly List<string> Taps = new List<string>();
        internal bool WrongResult, MissingControls;
        public Task<string> InstalledApps(CancellationToken token) { throw new Exception("Local calculation must not scan the app inventory"); }
        public Task<PhoneSnapshot> Capture(CancellationToken token) { throw new Exception("Local calculator must not capture screenshots"); }
        public Task Execute(PhoneAction a, PhoneSnapshot s, Func<string, CancellationToken, Task> p, CancellationToken t) { throw new Exception("Local calculator must not call generic actions"); }
        public Task<string> CurrentPackage(CancellationToken token) { return Task.FromResult("com.miui.calculator"); }
        public Task<UiTree> ReadUi(CancellationToken token) { return Task.FromResult(MissingControls ? new UiTree() : CalculatorTree(Taps.Count == 0 ? "0" : WrongResult ? "999" : "1476")); }
        public Task OpenCalculator(CancellationToken token) { return Task.FromResult(0); }
        public Task Tap(UiElement element, CancellationToken token) { token.ThrowIfCancellationRequested(); Taps.Add(element.ResourceId); return Task.FromResult(0); }
    }
    private static string Run(FakePhone phone, Handler h, bool approve, int limit, CancellationToken token, Func<AgentQuestion, CancellationToken, Task<string>> ask = null)
    {
        var config = Config(); config.ConfirmEach = true; config.MaxSteps = limit;
        return new Agent().Run("测试任务", "", config, phone, delegate { }, delegate { },
            (a, t) => Task.FromResult(approve), (text, t) => Task.FromResult(0), token, () => new ModelClient(config, h), ask).GetAwaiter().GetResult();
    }
    private static IEnumerable<Control> Children(Control parent)
    {
        foreach (Control child in parent.Controls)
        {
            yield return child;
            foreach (Control nested in Children(child)) yield return nested;
        }
    }
    private static void Render(Form form, string name)
    {
        string folder = Environment.GetEnvironmentVariable("PHONEPILOT_TEST_PREVIEW");
        if (String.IsNullOrEmpty(folder)) return;
        using (var bitmap = new Bitmap(form.Width, form.Height))
        {
            form.DrawToBitmap(bitmap, new Rectangle(Point.Empty, bitmap.Size));
            bitmap.Save(Path.Combine(folder, name));
        }
    }
    private static async Task SettingsWindows(Form owner)
    {
        using (var model = new ModelForm(Config()))
        {
            model.ShowInTaskbar = false; model.StartPosition = FormStartPosition.Manual;
            model.Location = owner.Location; model.Show(owner); await Task.Delay(70);
            var controls = Children(model).ToList();
            var only = controls.OfType<CheckBox>().Single(c => c.Text.StartsWith("仅控件模式"));
            var prefer = controls.OfType<CheckBox>().Single(c => c.Text.StartsWith("优先使用"));
            var limit = controls.OfType<NumericUpDown>().Single(c => c.AccessibleName == "模型请求上限");
            var url = controls.OfType<TextBox>().Single(c => c.AccessibleName == "API 地址");
            var key = controls.OfType<TextBox>().Single(c => c.AccessibleName == "API Key");
            prefer.Checked = false; only.Checked = true; limit.Value = 8;
            Check("controls only mode forces readable controls", () => Assert(prefer.Checked && !prefer.Enabled));
            model.ActiveControl = only;
            Render(model, "model.png");
            url.Text += "/";
            Check("cosmetic address edit keeps key", () => Assert(key.TextLength != 0));
            url.Text = "https://example.com/v1";
            Check("switching service clears credential field", () => Assert(key.TextLength == 0));
            only.Checked = false;
            Check("turning off controls only unlocks preference", () => Assert(prefer.Enabled));
            model.Close();
        }
        using (var picker = new DeviceForm("", () => AdbDevice.Parse("mock-1 device model:Demo_A\nmock-2 unauthorized\nmock-3 device model:Demo_B")))
        {
            picker.ShowInTaskbar = false; picker.StartPosition = FormStartPosition.Manual;
            picker.Location = owner.Location; picker.Show(owner);
            var list = picker.Controls.OfType<ComboBox>().Single();
            var apply = picker.Controls.OfType<Button>().Single(c => c.Text == "保存并重连");
            for (int i = 0; i < 50 && !list.Enabled; i++) await Task.Delay(25);
            Check("device chooser prevents implicit multi-device selection", () => Assert(list.Items.Count == 4 && !apply.Enabled));
            list.SelectedIndex = 2;
            Check("cannot select an unauthorized phone", () => Assert(!apply.Enabled));
            list.SelectedIndex = 3;
            Render(picker, "devices.png");
            apply.PerformClick();
            Check("device chooser returns the selected serial", () => Assert(picker.SelectedSerial == "mock-3"));
            picker.Close();
        }
    }
    private static void WindowTests()
    {
        Exception failure = null; IntPtr native = IntPtr.Zero;
        using (var form = new AiForm(new Settings { ModelRequestSound = false }, false))
        {
            form.StartPosition = FormStartPosition.Manual; form.Location = new Point(-30000, -30000); form.ShowInTaskbar = false;
            form.Shown += async delegate {
                Process child = null;
                try
                {
                    Check("sidebar starts collapsed", () => Assert(!form.ChatExpanded));
                    int narrow = form.Width;
                    form.SetChatExpanded(true, true, false); await Task.Delay(50);
                    Check("sidebar expands within same form", () => Assert(form.ChatExpanded && form.ClientSize.Width > narrow));
                    var editor = Children(form).OfType<TextBox>().Single(c => c.AccessibleName == "手机操作指令");
                    var example = Children(form).OfType<Button>().Single(c => c.Text == "计算示例");
                    var camera = Children(form).OfType<Button>().Single(c => c.Text == "打开相机");
                    example.PerformClick();
                    await Task.Delay(40);
                    Check("example only fills draft without sending", () => Assert(editor.Enabled && editor.Text.Contains("123 × 12") && !example.Visible));
                    Check("offline calculator preview precedes sending", () => Assert(Children(form).OfType<Label>().Any(c => c.Visible && c.Text.Contains("本地试算") && c.Text.Contains("1476"))));
                    Render(form, "calculation.png");
                    Button copy = Children(form).OfType<Button>().SingleOrDefault(c => c.Text == "复制结果");
                    Check("calculator offers copy before connecting", () => Assert(copy != null && copy.Visible && copy.Enabled));
                    string copied = null;
                    form.CopyNumber = text => copied = text;
                    copy.PerformClick();
                    Check("local copy does not send or overwrite the draft", () => Assert(copied == "1476" &&
                        editor.Text.Contains("123 × 12") && !form.Mirror.Connected));
                    Render(form, "copied.png");
                    editor.Text = "打开计算器，计算 1 ÷ 8。";
                    copy.PerformClick();
                    Check("copy always uses the latest result", () => Assert(copied == "0.125"));
                    form.CopyNumber = text => { throw new System.Runtime.InteropServices.ExternalException("clipboard busy"); };
                    copy.PerformClick();
                    Check("clipboard contention keeps the draft", () => Assert(editor.Text.Contains("1 ÷ 8") &&
                        Children(form).OfType<Label>().Any(c => c.Text.Contains("剪贴板"))));
                    editor.Text = new string('A', 6001);
                    Check("long draft blocks submit and old result", () => Assert(!copy.Visible &&
                        !Children(form).OfType<Button>().Single(b=>b.Text=="发送指令").Enabled));
                    Check("editing clears obsolete clipboard feedback", () => Assert(!Children(form).OfType<Label>().Any(c => c.Text.Contains("剪贴板正忙"))));
                    Render(form, "over-limit.png");
                    editor.Text = "计算器算 1 / 0";
                    Check("invalid calculation clears local preview", () => Assert(!Children(form).OfType<Label>().Any(c => c.Text.Contains("本地试算"))));
                    Check("invalid expression cannot copy earlier result", () => Assert(!copy.Visible));
                    editor.Clear(); camera.PerformClick();
                    Check("camera shortcut stays a draft", () => Assert(editor.Text == "打开相机，先不要拍照。" && !form.Mirror.Connected));
                    Check("valid non-math draft restores send", () => Assert(Children(form).OfType<Button>().Single(b=>b.Text=="发送指令").Enabled));
                    editor.Clear();
                    Check("empty draft cannot be submitted", () => Assert(!Children(form).OfType<Button>().Single(b=>b.Text=="发送指令").Enabled));
                    form.SetChatExpanded(false, true, false);
                    Check("sidebar can collapse again", () => Assert(!form.ChatExpanded));
                    Check("sidebar toggle preserves phone window width", () => Assert(Math.Abs(form.Width - narrow) <= 2));
                    var question = form.Ask(new AgentQuestion("请选择目标", new[] { "第一项", "第二项" }), CancellationToken.None);
                    await Task.Delay(50); Check("question UI stays open while awaiting answer", () => Assert(!question.IsCompleted && form.ChatExpanded));
                    form.Respond("第一项"); string response = await question;
                    Check("question UI returns reply to active task", () => Assert(response == "第一项"));
                    var manual = form.Ask(new AgentQuestion("请在手机完成登录", new[] { "已完成，继续", "取消任务" }, true), CancellationToken.None);
                    await Task.Delay(50); Check("consecutive question keeps the new reply target", () => Assert(form.WaitingForAnswer)); form.Respond("123456");
                    Check("manual handoff does not accept OTP as answer", () => Assert(!manual.IsCompleted));
                    Render(form, "manual.png");
                    form.Respond("a-mixed-passcode");
                    Check("manual handoff blocks arbitrary text", () => Assert(!manual.IsCompleted));
                    form.Respond("已完成，继续"); Assert(await manual == "已完成，继续");
                    await SettingsWindows(form);
                    form.SetChatExpanded(false, true, false);
                    child = Process.Start(new ProcessStartInfo(Application.ExecutablePath, "--fake-mirror") { UseShellExecute = false, CreateNoWindow = true });
                    var timer = Stopwatch.StartNew();
                    while (timer.ElapsedMilliseconds < 5000) { child.Refresh(); native = child.MainWindowHandle; if (native != IntPtr.Zero) break; await Task.Delay(80); }
                    Assert(native != IntPtr.Zero);
                    form.Mirror.Attach(child, native); child = null;
                    Check("native window becomes an embedded child", () => Assert(form.Mirror.Connected && MirrorWindow.GetAncestor(native, 2) == form.Handle));
                    Check("embedded window has no native caption", () => Assert((MirrorWindow.Style(native, -16) & 0x40000000L) != 0 && (MirrorWindow.Style(native, -16) & 0x00C00000L) == 0));
                    await Task.Delay(800);
                    Check("native view fills container after startup settles", () => Assert(MirrorWindow.ClientSize(native) == form.Mirror.DisplaySize));
                    Check("phone reaches top and bottom with no header or footer band", () => Assert(form.PhoneViewport.Top == 0 && form.PhoneViewport.Height == form.ClientSize.Height));
                    Check("shell has no system caption or frame padding", () => Assert(form.FormBorderStyle == FormBorderStyle.None && form.ClientSize == form.Size));
                    Check("phone viewport matches video ratio without side bars", () => Assert(Math.Abs(form.Mirror.DisplaySize.Width - MirrorHost.WidthForHeight(form.Mirror.DisplaySize.Height, form.Mirror.VideoSize)) <= 1));
                    int fittedWidth = form.Width;
                    form.SetChatExpanded(true, true, false); await Task.Delay(100);
                    Check("expanded sidebar preserves fitted video ratio", () => Assert(form.ChatExpanded && form.Width > fittedWidth && Math.Abs(form.Mirror.DisplaySize.Width - MirrorHost.WidthForHeight(form.Mirror.DisplaySize.Height, form.Mirror.VideoSize)) <= 1));
                    Check("expanded chat leaves phone full height", () => Assert(form.PhoneViewport.Top == 0 && form.PhoneViewport.Height == form.ClientSize.Height));
                    form.SetChatExpanded(false, true, false); await Task.Delay(100);
                    Check("collapsing sidebar restores fitted window width", () => Assert(Math.Abs(form.Width - fittedWidth) <= 1));
                    form.Mirror.SetProtected(true);
                    Check("protected page hides native view and keeps session connected", () => Assert(form.Mirror.Connected && form.Mirror.Protected && !MirrorWindow.IsWindowVisible(native)));
                    form.Mirror.SetProtected(false);
                    Check("leaving protected page restores native view", () => Assert(form.Mirror.Connected && !form.Mirror.Protected && MirrorWindow.IsWindowVisible(native)));
                    Size before = MirrorWindow.ClientSize(native);
                    form.Height -= 50; await Task.Delay(450);
                    Check("embedded view follows host resizing", () => Assert(MirrorWindow.ClientSize(native).Height < before.Height && MirrorWindow.ClientSize(native) == form.Mirror.DisplaySize));
                    Check("resizing keeps viewport fitted to video ratio", () => Assert(Math.Abs(form.Mirror.DisplaySize.Width - MirrorHost.WidthForHeight(form.Mirror.DisplaySize.Height, form.Mirror.VideoSize)) <= 1));
                }
                catch (Exception ex) { failure = ex; }
                finally { if (child != null) { try { if (!child.HasExited) child.Kill(); } catch (InvalidOperationException) { } child.Dispose(); } form.Close(); }
            };
            Application.Run(form);
        }
        if (failure != null) throw new Exception("Window integration tests failed", failure);
        Check("closing host also closes native view", () => Assert(!MirrorWindow.IsWindow(native)));
    }
    private static int Preview(string renderPath = null, bool collapsed = false)
    {
        using (var stop = new CancellationTokenSource())
        using (var form = new AiForm(new Settings { ChatExpanded = !collapsed, ModelRequestSound = false }, false))
        {
            form.Text = "手机智控 · 界面预览";
            form.FormClosing += delegate { stop.Cancel(); };
            form.Shown += async delegate {
                if (renderPath != null)
                {
                    var addMessage = typeof(AiForm).GetMethod("Add", BindingFlags.Instance | BindingFlags.NonPublic);
                    addMessage.Invoke(form, new object[] { "你", "打开淘宝，查看订单。" });
                    form.Mirror.SetProtected(true);
                    var waiting = collapsed ? null : form.Ask(new AgentQuestion("登录页开启了安全显示保护。请在手机上完成登录，完成后告诉我，我会继续查看订单。", new[] { "已完成，继续", "取消任务" }, true), stop.Token);
                    await Task.Delay(150);
                    using (var bitmap = new Bitmap(form.Width, form.Height)) { form.DrawToBitmap(bitmap, new Rectangle(Point.Empty, bitmap.Size)); bitmap.Save(renderPath); }
                    stop.Cancel(); if (waiting != null) try { await waiting; } catch (OperationCanceledException) { }
                    form.Close(); return;
                }
                var child = Process.Start(new ProcessStartInfo(Application.ExecutablePath, "--fake-mirror") { UseShellExecute = false, CreateNoWindow = true });
                var timer = Stopwatch.StartNew(); IntPtr handle = IntPtr.Zero;
                while (timer.ElapsedMilliseconds < 5000) { child.Refresh(); handle = child.MainWindowHandle; if (handle != IntPtr.Zero) break; await Task.Delay(80); }
                if (handle != IntPtr.Zero) form.Mirror.Attach(child, handle); else { child.Kill(); child.Dispose(); }
                var add = typeof(AiForm).GetMethod("Add", BindingFlags.Instance | BindingFlags.NonPublic);
                add.Invoke(form, new object[] { "你", "打开相机，先不要拍照。" });
                add.Invoke(form, new object[] { "记录", "已识别目标应用，等待确认使用的镜头。" });
                try { await form.Ask(new AgentQuestion("你希望使用哪一个镜头？确认后我会继续，先不拍照。", new[] { "后置相机", "前置相机" }), stop.Token); }
                catch (OperationCanceledException) { }
            };
            Application.Run(form);
        }
        return 0;
    }
    private static void CollapseRegression()
    {
        Exception failure = null;
        using (var form = new AiForm(new Settings { ChatExpanded = true, ModelRequestSound = false }, false))
        {
            form.StartPosition = FormStartPosition.Manual; form.Location = new Point(-30000, -30000); form.ShowInTaskbar = false;
            form.Shown += async delegate {
                Process child = null;
                try
                {
                    child = Process.Start(new ProcessStartInfo(Application.ExecutablePath, "--fake-mirror") { UseShellExecute = false, CreateNoWindow = true });
                    var timer = Stopwatch.StartNew(); IntPtr native = IntPtr.Zero;
                    while (timer.ElapsedMilliseconds < 5000) { child.Refresh(); native = child.MainWindowHandle; if (native != IntPtr.Zero) break; await Task.Delay(80); }
                    Assert(native != IntPtr.Zero);
                    var active = child;
                    form.Mirror.Attach(active, native); child = null;
                    form.Mirror.Output(active, "INFO: Texture (D3D11VA): 720x1600");
                    using (var previous = new Process()) form.Mirror.Output(previous, "INFO: Texture: 1600x720");
                    await Task.Delay(400);
                    Check("late video dimensions from a different process are ignored", () => Assert(form.Mirror.VideoSize == new Size(720, 1600)));
                    Size before = form.Mirror.DisplaySize;
                    var viewportChanges = new List<Size>();
                    var viewport = (Panel)typeof(AiForm).GetField("mirrorPanel", BindingFlags.Instance | BindingFlags.NonPublic).GetValue(form);
                    viewport.SizeChanged += delegate { viewportChanges.Add(viewport.ClientSize); };
                    Console.WriteLine("COLLAPSE before: viewport=" + before + ", window=" + form.ClientSize);
                    for (int index = 0; index < 4; index++)
                    {
                        viewportChanges.Clear();
                        form.SetChatExpanded(false, true, false);
                        Console.WriteLine("COLLAPSE immediate: viewport=" + form.Mirror.DisplaySize + ", window=" + form.ClientSize);
                        Console.WriteLine("COLLAPSE transitions: " + String.Join(" -> ", viewportChanges));
                        Check("collapse never distorts intermediate viewport " + index, () => Assert(viewportChanges.All(size => size == before)));
                        Check("collapse preserves portrait width immediately " + index, () => Assert(form.Mirror.DisplaySize == before));
                        await Task.Delay(400);
                        Check("collapse keeps native child full size " + index, () => Assert(MirrorWindow.ClientSize(native) == before));
                        viewportChanges.Clear();
                        form.SetChatExpanded(true, true, false); await Task.Delay(100);
                        Check("expansion never distorts intermediate viewport " + index, () => Assert(viewportChanges.All(size => size == before)));
                        Check("expansion preserves portrait size " + index, () => Assert(form.Mirror.DisplaySize == before));
                    }
                }
                catch (Exception ex) { failure = ex; }
                finally { if (child != null) { try { if (!child.HasExited) child.Kill(); } catch (InvalidOperationException) { } child.Dispose(); } form.Close(); }
            };
            Application.Run(form);
        }
        if (failure != null) throw new Exception("Collapse regression failed", failure);
    }
    private static string RunWith(ApiSettings config, FakePhone phone, Handler handler, Func<AgentQuestion, CancellationToken, Task<string>> ask = null)
    {
        return new Agent().Run("测试任务", "", config, phone, delegate { }, delegate { },
            (a, t) => Task.FromResult(true), (text, t) => Task.FromResult(0), CancellationToken.None,
            () => new ModelClient(config, handler), ask).GetAwaiter().GetResult();
    }
    private static void PrivacyTests()
    {
        Check("no serial in defaults; parse adb inventory and select a unique device", () => {
            var rows = AdbDevice.Parse("List of devices attached\r\nlab-1\tdevice product:x model:Mock_A transport_id:2\r\n\r\n");
            Assert(new Settings().Serial == "" && rows.Count == 1 && rows[0].Model == "Mock A");
            Assert(AdbDevice.Resolve(rows, "") == "lab-1");
            Assert(Program.MirrorArguments(new Settings(), true, "lab-1").StartsWith("--serial lab-1 "));
            Reject(() => AdbDevice.Resolve(rows, "missing"));
        });
        Check("multiple phones require explicit choice and never fall back", () => {
            var rows = AdbDevice.Parse("lab-1 unauthorized\nlab-2 offline\nemulator-5554 device\n192.0.2.1:5555 device");
            Reject(() => AdbDevice.Resolve(rows, ""));
            Reject(() => AdbDevice.Resolve(rows, "lab-1"));
            Reject(() => AdbDevice.Resolve(rows, "lab-2"));
            Assert(AdbDevice.Resolve(rows, "192.0.2.1:5555") == "192.0.2.1:5555");
            Reject(() => AdbDevice.Resolve(AdbDevice.Parse("lab-1 device\nlab-1 device"), "lab-1"));
        });
        Check("no connected phone and malformed serial fail closed", () => {
            Reject(() => AdbDevice.Resolve(AdbDevice.Parse("List of devices attached"), ""));
            foreach (string serial in new[] { "", "--help", "lab-1 --other", "lab-1\n", "foo\"bar" })
                Reject(() => Program.MirrorArguments(new Settings(), true, serial));
        });
        Check("legacy device preference survives upgrade", () => {
            var path = Path.GetTempFileName();
            try {
                File.WriteAllText(path, "serial=test-old\naudio=true\nai_panel_open=true");
                var loaded = Settings.Load(path);
                Assert(loaded.Serial == "test-old" && loaded.ChatExpanded && loaded.Audio);
                loaded.Serial = ""; loaded.Save(path); Assert(Settings.Load(path).Serial == "");
            } finally { File.Delete(path); }
        });
        Check("endpoint-bound secret and request preferences round trip", () => {
            var path = Path.GetTempFileName();
            try {
                var config = Config(); config.MaxRequests = 7; config.ControlsOnly = true; config.Save(path);
                var loaded = ApiSettings.Load(path);
                Assert(loaded.MaxRequests == 7 && loaded.ControlsOnly && loaded.Key == config.Key);
                File.WriteAllText(path, File.ReadAllText(path).Replace("api.deepseek.com", "other.example.com"));
                Reject(() => ApiSettings.Load(path));
            } finally { File.Delete(path); }
        });
        Check("legacy DPAPI config can upgrade without exposing plaintext", () => {
            var path = Path.GetTempFileName();
            try {
                var config = Config();
                byte[] secret = System.Security.Cryptography.ProtectedData.Protect(Encoding.UTF8.GetBytes(config.Key), null,
                    System.Security.Cryptography.DataProtectionScope.CurrentUser);
                File.WriteAllText(path, J.Encode(J.Obj("model", config.Model, "base_url", config.BaseUrl, "key_protected",
                    Convert.ToBase64String(secret), "max_steps", 31)));
                var loaded = ApiSettings.Load(path);
                Assert(loaded.Key == config.Key && loaded.MaxRequests == 31 && !loaded.ControlsOnly);
                loaded.Save(path); Assert(!File.ReadAllText(path).Contains(config.Key) && !File.ReadAllText(path).Contains("key_protected"));
            } finally { File.Delete(path); }
        });
        Check("invalid request limits rejected", () => {
            var config = Config(); config.MaxRequests = 0; Reject(config.Validate);
            config.MaxRequests = 101; Reject(config.Validate);
        });
        Check("correction request respects hard budget", () => {
            var config = Config(); config.MaxRequests = 1;
            var p = new FakePhone(); var h = new Handler { Reply = d => J.Obj("tool_calls", new object[] { Call(SceneId(d), "tap", "x", 1) }) };
            Reject(() => RunWith(config, p, h));
            Assert(h.Count == 1 && p.Executes == 0 && p.Captures == 1);
        });
        Check("question loop cannot bypass budget or capture after limit", () => {
            var config = Config(); config.MaxRequests = 2;
            var p = new FakePhone(); var h = new Handler { Reply = d => J.Obj("content", "选择哪一个？") };
            Reject(() => RunWith(config, p, h, (q,t) => Task.FromResult("第一项")));
            Assert(h.Count == 2 && p.Executes == 0 && p.Captures == 2);
        });
        Check("controls only omits both image and installed apps", () => {
            var config = Config(); config.ControlsOnly = true;
            var p = new FakePhone { Elements = CalculatorTree("0").Elements };
            var h = new Handler { Reply = d => J.Obj("content", "完成") };
            Assert(RunWith(config, p, h) == "完成" && p.Inventories == 0 && h.Count == 1);
            Assert(h.Request.Contains("digit_1") && !h.Request.Contains("image_url") && !h.Request.Contains("TEST_IMAGE") && !h.Request.Contains("test.inventory.only"));
        });
        Check("unreadable controls never silently upload screenshot", () => {
            var config = Config(); config.ControlsOnly = true;
            var p = new FakePhone(); var h = new Handler(); int asks = 0;
            Reject(() => RunWith(config, p, h, (q,t) => { asks++; return Task.FromResult("取消任务"); }));
            Assert(h.Count == 0 && p.Executes == 0 && p.Inventories == 0 && asks == 1);
        });
        Check("explicit inspect_screen cannot override controls only", () => {
            var config = Config(); config.ControlsOnly = true;
            var p = new FakePhone { Elements = CalculatorTree("0").Elements };
            var h = new Handler { Reply = d => J.Obj("tool_calls", new object[] { Call(SceneId(d), "inspect_screen") }) };
            int asks = 0;
            Reject(() => RunWith(config, p, h, (q,t) => { asks++; return Task.FromResult("取消任务"); }));
            Assert(h.Count == 1 && asks == 1 && !h.Request.Contains("image_url") && p.Executes == 0);
        });
        Check("question in finish pauses for a real reply", () => {
            var p = new FakePhone(); int asks = 0;
            var h = new Handler { Reply = d => J.Obj("tool_calls", new object[] { Call(SceneId(d), "finish", "text", asks == 0 ? "请选择哪一个？" : "已完成") }) };
            Assert(RunWith(Config(), p, h, (q,t) => { asks++; return Task.FromResult("第一项"); }) == "已完成");
            Assert(asks == 1 && h.Count == 2 && p.Executes == 0);
        });
        Check("model cannot collect a credential through manual handoff", () => {
            var p = new FakePhone(); int asks = 0;
            var h = new Handler { Reply = d => J.Obj("tool_calls", new object[] { Call(SceneId(d), "ask_user", "question", "验证码是什么？") }) };
            Reject(() => RunWith(Config(), p, h, (q,t) => { if(q.Manual) asks++; return Task.FromResult("test-credential"); }));
            Assert(asks == 1 && h.Count == 1 && !h.Request.Contains("test-credential"));
        });
        Check("password subtrees never leak via enclosing clickable labels", () => {
            var tree = UiTree.Parse("<?xml version=\"1.0\"?><hierarchy><node clickable=\"true\" bounds=\"[0,0][80,80]\"><node password=\"true\"><node text=\"nested-secret\" bounds=\"[0,0][60,60]\"/></node></node></hierarchy>");
            Assert(tree.ContainsPassword && tree.Elements.Count == 1 && !UiTree.Summary(tree.Elements).Contains("nested-secret"));
        });
        Check("send resource requires approval even with no visible label", () => {
            var scene = new PhoneSnapshot(); scene.Elements.Add(new UiElement { Id = "n1", ResourceId = "test:id/btn_send", Clickable = true });
            var action = PhoneAction.Parse(Call(scene.Id, "tap_node", "element_id", "n1", "reason", "点击按钮"));
            action.Bind(scene); Assert(action.NeedsConfirmation && action.Summary.Contains("send"));
        });
        Check("identical sensitive action asks before second submission", () => {
            var p = new FakePhone(); int asks = 0;
            var h = new Handler { Reply = d => J.Obj("tool_calls", new object[] { Call(SceneId(d), "tap", "x", 50, "y", 50, "risk", "sensitive") }) };
            Reject(() => RunWith(Config(), p, h, (q,t) => { if (q.Text.Contains("重复提交")) asks++; return Task.FromResult("取消任务"); }));
            Assert(p.Executes == 1 && h.Count == 2 && asks == 1);
        });
        Check("local calculator fallback needs explicit opt-in", () => {
            var phone = new FastPhone { MissingControls = true }; int asks = 0;
            Reject(() => new Agent().Run("用计算器计算123*12", "", Config(), phone, delegate { }, delegate { },
                (a,t) => Task.FromResult(false), (s,t) => Task.FromResult(0), CancellationToken.None,
                () => { throw new Exception("No model expected"); }, (q,t) => { asks++; return Task.FromResult("取消任务"); }).GetAwaiter().GetResult());
            Assert(asks == 1 && phone.Taps.Count == 0);
        });
    }
    [STAThread]
    private static int Main(string[] args)
    {
        Application.EnableVisualStyles(); Application.SetCompatibleTextRenderingDefault(false);
        if (args.Contains("--sound-test")) { RequestCue.Play(); Thread.Sleep(350); Console.WriteLine("Request cue played (180ms)"); return 0; }
        if (args.Contains("--collapse-regression")) { try { CollapseRegression(); return 0; } catch (Exception ex) { Console.Error.WriteLine(ex); return 1; } }
        if (args.Contains("--preview")) return Preview();
        if (args.Length == 2 && args[0] == "--render-ui") return Preview(args[1]);
        if (args.Length == 2 && args[0] == "--render-collapsed-ui") return Preview(args[1], true);
        if (args.Contains("--fake-mirror"))
        {
            Application.Run(new Form { Text = Program.WindowTitle, StartPosition = FormStartPosition.Manual, Location = new Point(-32000, -32000), ClientSize = new Size(300, 600), BackColor = Color.Teal });
            return 0;
        }
        try
        {
            if (args.Contains("--calculator-smoke"))
            {
                var timer = Stopwatch.StartNew();
                string actual = new Agent().Run("用计算器计算123*12", "", Config(), new PhoneBridge(AdbDevice.Resolve(Program.ConnectedDevices(), Settings.Load().Serial), true),
                    (who, line) => Console.WriteLine(who + ": " + line), delegate { }, (a, t) => Task.FromResult(false),
                    (s, t) => Task.FromResult(0), CancellationToken.None, () => { throw new Exception("Real smoke test must not call the model"); }).GetAwaiter().GetResult();
                Assert(actual.Contains("1476")); Console.WriteLine("CALCULATOR_SMOKE passed, elapsed=" + timer.Elapsed.TotalSeconds.ToString("F2") + "s, model_requests=0"); return 0;
            }
            if (args.Contains("--controls-probe"))
            {
                var timer = Stopwatch.StartNew();
                var snapshot = new PhoneBridge(AdbDevice.Resolve(Program.ConnectedDevices(), Settings.Load().Serial), true).Capture(CancellationToken.None).GetAwaiter().GetResult();
                Assert(snapshot.HasControls && String.IsNullOrEmpty(snapshot.ImageBase64) && !J.Encode(Agent.ImageMessage(snapshot)).Contains("image_url"));
                Console.WriteLine("CONTROLS_PROBE passed, elements=" + snapshot.Elements.Count + ", observation_ms=" + timer.ElapsedMilliseconds + ", image_uploaded=false"); return 0;
            }
            if (args.Contains("--protection-probe"))
            {
                var state = new PhoneBridge(AdbDevice.Resolve(Program.ConnectedDevices(), Settings.Load().Serial)).ReadWindowState(CancellationToken.None).GetAwaiter().GetResult();
                Console.WriteLine("PROTECTION_PROBE protected=" + state.Protected + ", screenshot_taken=false, text_fields_read=false"); return 0;
            }
            PrivacyTests();
            string id = new string('a', 32);
            Check("video startup restores the 2.4.0 rendering baseline", () => {
                string options = Program.MirrorArguments(new Settings(), true, "demo-1");
                Assert(!options.Contains("--hwdec=") && options.Contains("--render-fit=stretched") && options.Contains("--window-borderless") && options.Contains("--max-fps=60"));
                Assert(!Program.MirrorArguments(new Settings(), false, "demo-1").Contains("--render-fit="));
            });
            Check("obsolete decoder setting cannot override restored video baseline", () => {
                string path = Path.Combine(Path.GetTempPath(), "phone-video-settings-" + Guid.NewGuid().ToString("N") + ".ini");
                File.WriteAllLines(path, new[] { "audio=true", "topmost=true", "model_request_sound=false", "ai_panel_open=true", "compatible_video=true" });
                var settings = Settings.Load(path); Assert(settings.Audio && settings.Topmost && !settings.ModelRequestSound && settings.ChatExpanded);
                Assert(!Program.MirrorArguments(settings, true, "demo-1").Contains("--hwdec="));
                settings.Save(path); settings = Settings.Load(path);
                Assert(settings.Audio && settings.Topmost && !settings.ModelRequestSound && settings.ChatExpanded && !File.ReadAllText(path).Contains("compatible_video"));
                File.Delete(path);
            });
            Check("video dimensions parsed from renderer metadata", () => {
                Assert(MirrorHost.TextureSize("INFO: Texture: 720x1600") == new Size(720, 1600));
                Assert(MirrorHost.TextureSize("INFO: Texture (direct3d): 1600x720") == new Size(1600, 720));
                Assert(MirrorHost.TextureSize("INFO: Texture: 0x1600").IsEmpty);
                Assert(MirrorHost.TextureSize("INFO: Renderer: direct3d").IsEmpty);
            });
            Check("fitted width preserves portrait and landscape aspect", () => {
                Assert(MirrorHost.WidthForHeight(800, new Size(720, 1600)) == 360);
                Assert(MirrorHost.WidthForHeight(450, new Size(1600, 720)) == 1000);
            });
            Check("official endpoint and model", () => Assert(Config().Endpoint().AbsoluteUri == "https://api.deepseek.com/chat/completions"));
            Check("compatible v1 endpoint", () => Assert(new ApiSettings { BaseUrl = "https://example.com/v1/" }.Endpoint().AbsoluteUri == "https://example.com/v1/chat/completions"));
            Check("full endpoint not duplicated", () => Assert(new ApiSettings { BaseUrl = "https://example.com/v1/chat/completions" }.Endpoint().AbsoluteUri.EndsWith("/v1/chat/completions")));
            foreach (string url in new[] { "http://example.com", "https://user:pass@example.com", "https://example.com?a=b", "https://example.com/#key" })
                Check("reject unsafe endpoint " + url, () => Reject(() => new ApiSettings { BaseUrl = url }.Endpoint()));
            Check("reject text only model", () => { var s = Config(); s.Model = "deepseek-v4-pro"; Reject(s.Validate); });
            Check("reject header injection", () => { var s = Config(); s.Key = "key\r\nother"; Reject(s.Validate); });
            Check("API key encrypted and settings round trip", () => {
                string path = Path.Combine(Path.GetTempPath(), "mirror-ai-settings-test-" + Guid.NewGuid().ToString("N") + ".json");
                var config = Config(); config.MaxSteps = 7; config.ConfirmEach = true; config.Save(path);
                Assert(!File.ReadAllText(path).Contains(config.Key));
                var restored = ApiSettings.Load(path); Assert(restored.Key == config.Key && restored.MaxSteps == 7 && restored.ConfirmEach);
                restored.MaxSteps = 9; restored.Save(path); Assert(ApiSettings.Load(path).MaxSteps == 9); File.Delete(path);
            });
            Check("tap coordinates validated", () => { var a = PhoneAction.Parse(Call(id, "tap", "x", 500, "y", 700)); Assert(a.X == 500 && a.Y == 700); });
            Check("integral decimal and numeric string coordinates accepted", () => {
                var call = Call(id, "tap", "x", 500, "y", "700.0");
                var function = (Dictionary<string, object>)call["function"];
                function["arguments"] = J.Str(function, "arguments").Replace("\"x\":500", "\"x\":500.0");
                var a = PhoneAction.Parse(call); Assert(a.X == 500 && a.Y == 700);
            });
            Check("reject out of bounds", () => Reject(() => PhoneAction.Parse(Call(id, "tap", "x", 1001, "y", 1))));
            Check("reject fractional coordinates", () => Reject(() => PhoneAction.Parse(Call(id, "tap", "x", 1.5, "y", 1))));
            Check("reject numeric string out of range and booleans", () => { Reject(() => PhoneAction.Parse(Call(id, "tap", "x", "1001", "y", 1))); Reject(() => PhoneAction.Parse(Call(id, "tap", "x", true, "y", 1))); Reject(() => PhoneAction.Parse(Call(id, "tap", "x", "NaN", "y", 1))); });
            Check("missing y rejected without guessing", () => Reject(() => PhoneAction.Parse(Call(id, "tap", "x", 10))));
            Check("protected window parser handles nested attribute braces", () => {
                string dump = "Window #0 Window{abc u0 com.taobao.taobao/.Login}:\n mAttrs={(0,0) sim={state=unspecified adjust=resize}\n fl=LAYOUT_IN_SCREEN SECURE HARDWARE_ACCELERATED\n }\nWindow #1 Window{def u0 normal.app/.Main}:\n fl=HARDWARE_ACCELERATED\nmCurrentFocus=Window{abc u0 com.taobao.taobao/.Login}";
                var state = PhoneWindowState.Parse(dump); Assert(state.Protected && state.Package == "com.taobao.taobao");
                Assert(!PhoneWindowState.Parse(dump.Replace("mCurrentFocus=Window{abc u0 com.taobao.taobao/.Login}", "mCurrentFocus=Window{def u0 normal.app/.Main}")).Protected);
            });
            Check("protected window parser accepts numeric flag and ignores background", () => {
                Assert(PhoneWindowState.Parse("Window #0 Window{aaa u0 test.app/.A}:\n fl=0x2000\nmCurrentFocus=Window{aaa u0 test.app/.A}").Protected);
                Assert(!PhoneWindowState.Parse("Window #0 Window{aaa u0 test.app/.A}:\n fl=SECURE").Protected);
            });
            Check("credential questions become manual handoff", () => {
                var q = new AgentQuestion("请告诉我短信验证码"); Assert(q.Manual && q.Choices.Contains("已完成，继续") && !q.Text.Contains("请告诉我"));
            });
            Check("question fallback ignores quoted message punctuation", () => { Assert(AgentQuestion.LooksLikeQuestion("你想选择哪一个？")); Assert(AgentQuestion.LooksLikeQuestion("需要你先手动登录")); Assert(!AgentQuestion.LooksLikeQuestion("已输入“你好吗？”")); });
            Check("UI controls omit password values", () => {
                var tree = UiTree.Parse("<?xml version=\"1.0\"?><hierarchy><node package=\"test\" password=\"true\" text=\"secret\" clickable=\"true\" bounds=\"[0,0][50,50]\"/><node package=\"test\" text=\"公开按钮\" clickable=\"true\" bounds=\"[0,50][50,100]\"/></hierarchy>");
                Assert(tree.Elements.Count == 1 && !UiTree.Summary(tree.Elements).Contains("secret"));
            });
            Check("node selector binds critical label to confirmation", () => {
                var scene = new PhoneSnapshot(); scene.Elements.Add(new UiElement { Id = "n3", Text = "发送", Description = "", Clickable = true });
                var action = PhoneAction.Parse(Call(id, "tap_node", "element_id", "n3", "reason", "点击绿色按钮")); action.Bind(scene); Assert(action.NeedsConfirmation);
                Reject(() => PhoneAction.Parse(Call(id, "tap_node", "element_id", "n4")).Bind(scene));
            });
            Check("structured observations do not upload image bytes", () => {
                var scene = new PhoneSnapshot { Package = "com.miui.calculator", ImageBase64 = "IMAGE_NOT_TO_UPLOAD", Elements = CalculatorTree("0").Elements };
                string body = J.Encode(Agent.ImageMessage(scene)); Assert(body.Contains("digit_1") && !body.Contains("image_url") && !body.Contains("IMAGE_NOT_TO_UPLOAD"));
            });
            Check("calculator command parser only accepts focused simple tasks", () => {
                QuickCalculation q; Assert(QuickCalculation.TryParse("用计算器计算123*12", out q) && q.Result == "1476");
                Assert(QuickCalculation.TryParse("打开计算器，算一下 123 × 45。", out q) && q.Result == "5535");
                Assert(!QuickCalculation.TryParse("用计算器计算123*12然后发给朋友", out q)); Assert(!QuickCalculation.TryParse("用计算器计算1/0", out q));
            });
            Check("calculator verification ignores history and wrong results", () => { Assert(QuickCalculation.Verified(CalculatorTree("1,476"), "1476")); Assert(!QuickCalculation.Verified(CalculatorTree("999"), "1476")); });
            Check("local calculator executes without screenshot or model", () => {
                var phone = new FastPhone();
                var result = new Agent().Run("用计算器计算123*12", "", Config(), phone, delegate { }, delegate { }, (a, t) => Task.FromResult(false),
                    (s, t) => Task.FromResult(0), CancellationToken.None, () => { throw new Exception("Model must not be called"); }).GetAwaiter().GetResult();
                Assert(result.Contains("1476") && phone.Taps.Count == 8 && phone.Taps.First().EndsWith("/clear") && phone.Taps.Last().EndsWith("/equal"));
            });
            Check("local calculator cannot claim unverified result", () => {
                QuickCalculation q; QuickCalculation.TryParse("用计算器计算123*12", out q);
                Reject(() => q.Run(new FastPhone { WrongResult = true }, delegate { }, CancellationToken.None).GetAwaiter().GetResult());
            });
            Check("reject shell tool", () => Reject(() => PhoneAction.Parse(Call(id, "shell", "text", "rm -rf"))));
            Check("reject unknown arguments", () => Reject(() => PhoneAction.Parse(Call(id, "key", "key", "home", "command", "anything"))));
            Check("reject shell metacharacters in package", () => Reject(() => PhoneAction.Parse(Call(id, "open_app", "package", "com.example;reboot"))));
            Check("reject unsupported keys", () => Reject(() => PhoneAction.Parse(Call(id, "key", "key", "power"))));
            Check("enter always requires confirmation", () => Assert(PhoneAction.Parse(Call(id, "key", "key", "enter")).NeedsConfirmation));
            Check("critical labels require confirmation", () => Assert(PhoneAction.Parse(Call(id, "tap", "x", 10, "y", 20, "reason", "点击发送给张三：你好")).NeedsConfirmation));
            Check("risk flag requires confirmation", () => Assert(PhoneAction.Parse(Call(id, "tap", "x", 10, "y", 20, "risk", "sensitive")).NeedsConfirmation));
            Check("Chinese text preserved", () => Assert(PhoneAction.Parse(Call(id, "input_text", "text", "你好，测试中文 😊")).Text == "你好，测试中文 😊"));
            Check("reject newline input", () => Reject(() => PhoneAction.Parse(Call(id, "input_text", "text", "hello\nworld"))));
            Check("reject long gesture", () => Reject(() => PhoneAction.Parse(Call(id, "swipe", "x", 1, "y", 1, "x2", 2, "y2", 2, "duration_ms", 999999))));
            Check("pixel edges stay inside display", () => Assert(PhoneBridge.Pixel(1000, 1200) == 1199 && PhoneBridge.Pixel(0, 2670) == 0 && PhoneBridge.Pixel(500, 1200) == 600));
            Check("scene guard detects package and rotation", () => {
                var a = new PhoneSnapshot { Package = "a", Width = 100, Height = 200, Thumbnail = new byte[6] };
                var b = new PhoneSnapshot { Package = "a", Width = 100, Height = 200, Thumbnail = new byte[6] };
                Assert(PhoneBridge.SameScene(a, b)); b.Package = "b"; Assert(!PhoneBridge.SameScene(a, b)); b.Package = "a"; b.Width = 200; Assert(!PhoneBridge.SameScene(a, b));
            });
            Check("scene guard detects visual changes", () => Assert(!PhoneBridge.SameScene(new PhoneSnapshot { Package = "a", Thumbnail = new byte[6] }, new PhoneSnapshot { Package = "a", Thumbnail = new byte[] { 255, 255, 255, 255, 255, 255 } })));
            Check("confirmed actions tolerate imperceptible rendering noise", () => {
                var a = new PhoneSnapshot { Package = "a", Width = 1, Height = 1, Thumbnail = new byte[300] };
                var b = new PhoneSnapshot { Package = "a", Width = 1, Height = 1, Thumbnail = new byte[300] }; b.Thumbnail[0] = 1;
                Assert(PhoneBridge.ActionSceneValid(a, b, false) && PhoneBridge.ActionSceneValid(a, b, true));
            });
            Check("confirmed actions still reject visible local changes", () => {
                var a = new PhoneSnapshot { Package = "a", Width = 100, Height = 200, Thumbnail = new byte[300] };
                var b = new PhoneSnapshot { Package = "a", Width = 100, Height = 200, Thumbnail = new byte[300] }; b.Thumbnail[6] = 80;
                Assert(PhoneBridge.SameScene(a, b) && !PhoneBridge.ActionSceneValid(a, b, true));
            });
            Check("confirmed control target detects text and position changes", () => {
                var a = new PhoneSnapshot { Package = "a", Width = 100, Height = 200, Thumbnail = new byte[300], Elements = CalculatorTree("1476").Elements };
                var b = new PhoneSnapshot { Package = "a", Width = 100, Height = 200, Thumbnail = new byte[300], Elements = CalculatorTree("1476").Elements };
                b.Elements.Reverse(); Assert(PhoneBridge.ActionSceneValid(a, b, true));
                b.Elements.First(e => e.Id == "n99").Text = "999"; Assert(!PhoneBridge.ActionSceneValid(a, b, true));
                b.Elements.First(e => e.Id == "n99").Text = "1476"; b.Elements[0].Bounds = new Rectangle(5, 5, 20, 20); Assert(!PhoneBridge.ActionSceneValid(a, b, true));
            });
            Check("blinking difference resolves locally before any phone action", () => {
                var a = new PhoneSnapshot { Package = "a", Width = 100, Height = 200, Thumbnail = new byte[300] };
                var flicker = new PhoneSnapshot { Package = "a", Width = 100, Height = 200, Thumbnail = new byte[300] }; flicker.Thumbnail[0] = 160;
                int captures = 0, checks = 0;
                PhoneBridge.VerifyBeforeAction(a, true, t => Task.FromResult(++captures == 1 ? flicker : a), CancellationToken.None, s => checks++).GetAwaiter().GetResult();
                Assert(captures == 2 && checks == 1);
            });
            Check("persistent target difference remains blocked after bounded local checks", () => {
                var a = new PhoneSnapshot { Package = "a", Width = 100, Height = 200, Thumbnail = new byte[300] };
                var changed = new PhoneSnapshot { Package = "a", Width = 100, Height = 200, Thumbnail = new byte[300] }; changed.Thumbnail[0] = 160;
                int captures = 0;
                Reject(() => PhoneBridge.VerifyBeforeAction(a, true, t => { captures++; return Task.FromResult(changed); }, CancellationToken.None).GetAwaiter().GetResult()); Assert(captures == 3);
            });
            Check("app switches fail immediately without local retry", () => {
                var a = new PhoneSnapshot { Package = "a", Thumbnail = new byte[300] }; var b = new PhoneSnapshot { Package = "b", Thumbnail = new byte[300] }; int captures = 0;
                Reject(() => PhoneBridge.VerifyBeforeAction(a, true, t => { captures++; return Task.FromResult(b); }, CancellationToken.None).GetAwaiter().GetResult()); Assert(captures == 1);
            });
            Check("cancel stops local recheck before taking another frame", () => {
                var a = new PhoneSnapshot { Package = "a", Thumbnail = new byte[300] }; var b = new PhoneSnapshot { Package = "a", Thumbnail = new byte[300] }; b.Thumbnail[0] = 160; int captures = 0;
                using (var source = new CancellationTokenSource()) {
                    Reject(() => PhoneBridge.VerifyBeforeAction(a, true, t => { captures++; return Task.FromResult(b); }, source.Token, s => source.Cancel()).GetAwaiter().GetResult());
                }
                Assert(captures == 1);
            });
            Check("request cue is short PCM audio with a valid wave header", () => {
                byte[] wave = RequestCue.Wave(); Assert(Encoding.ASCII.GetString(wave, 0, 4) == "RIFF" && Encoding.ASCII.GetString(wave, 8, 4) == "WAVE" && wave.Length == 5804 && BitConverter.ToInt32(wave, 24) == 16000);
                for (int i = 44; i < wave.Length; i += 2) Assert(Math.Abs((int)BitConverter.ToInt16(wave, i)) <= 3900);
            });
            Check("old screenshots removed from requests", () => {
                var messages = new List<object> { Agent.ImageMessage(new PhoneSnapshot { ImageBase64 = "SECRET_IMAGE" }) };
                Agent.DropOldImages(messages); Assert(!J.Encode(messages).Contains("SECRET_IMAGE"));
            });
            Check("tool reasoning preserved", () => Assert(J.Str(Agent.AssistantMessage(J.Obj("reasoning_content", "preserved", "content", "text")), "reasoning_content") == "preserved"));
            Check("HTTP request vision and tool schema", () => {
                var h = new Handler { Reply = d => J.Obj("role", "assistant", "content", "ok") };
                using (var c = new ModelClient(Config(), h)) c.Complete(new List<object> { Agent.ImageMessage(new PhoneSnapshot { ImageBase64 = "img" }) }, CancellationToken.None, true).GetAwaiter().GetResult();
                Assert(h.Count == 1 && h.Request.Contains("image_url") && h.Request.Contains("phone_action") && h.Request.Contains("disabled") && !h.Request.Contains("fake-test-key"));
            });
            Check("HTTP errors hide response and do not retry", () => {
                var h = new Handler { Status = (HttpStatusCode)429 };
                try { using (var c = new ModelClient(Config(), h)) c.Complete(new List<object>(), CancellationToken.None, true).GetAwaiter().GetResult(); throw new Exception("expected"); }
                catch (Exception ex) { Assert(ex.Message.Contains("429") && !ex.Message.Contains("sensitive raw")); }
                Assert(h.Count == 1);
            });
            Check("model request signals fire once per HTTP request", () => {
                var h = new Handler { Reply = d => J.Obj("content", "ok") }; int starts = 0, finishes = 0;
                using (var client = new ModelClient(Config(), h)) {
                    client.RequestStarted += delegate { starts++; }; client.RequestFinished += delegate { finishes++; };
                    client.Complete(new List<object>(), CancellationToken.None, false).GetAwaiter().GetResult();
                }
                Assert(h.Count == 1 && starts == 1 && finishes == 1);
            });
            Check("canceled requests do not signal or reach the model", () => {
                var h = new Handler(); int starts = 0, finishes = 0;
                using (var client = new ModelClient(Config(), h)) using (var cancellation = new CancellationTokenSource()) {
                    client.RequestStarted += delegate { starts++; }; client.RequestFinished += delegate { finishes++; }; cancellation.Cancel();
                    Reject(() => client.Complete(new List<object>(), cancellation.Token, false).GetAwaiter().GetResult());
                }
                Assert(h.Count == 0 && starts == 0 && finishes == 0);
            });
            Check("cancel interrupts model request", () => {
                using (var source = new CancellationTokenSource(100)) using (var c = new ModelClient(Config(), new SlowHandler()))
                    Reject(() => c.Complete(new List<object>(), source.Token, true).GetAwaiter().GetResult());
            });
            Check("agent observe act observe finish", () => {
                var p = new FakePhone(); var h = new Handler();
                h.Reply = d => p.Executes == 0 ? J.Obj("role", "assistant", "content", "", "tool_calls", new object[] { Call(SceneId(d), "tap", "x", 500, "y", 500) }) : J.Obj("role", "assistant", "content", "已完成");
                Assert(Run(p, h, true, 5, CancellationToken.None) == "已完成" && p.Executes == 1 && p.Captures == 2 && h.Count == 2);
                Assert(!h.Request.Contains("历史截图已释放，仅使用最新画面定位）\"},{\"type\":\"image_url"));
            });
            Check("invalid argument corrected once before any execution", () => {
                var p = new FakePhone(); var h = new Handler();
                h.Reply = d => p.Executes != 0 ? J.Obj("role", "assistant", "content", "已完成") : J.Obj("tool_calls", new object[] { h.Count == 1 ? Call(SceneId(d), "tap", "x", 500) : Call(SceneId(d), "tap", "x", 500, "y", 500) });
                Assert(Run(p, h, true, 5, CancellationToken.None) == "已完成" && h.Count == 3 && p.Executes == 1 && p.Captures == 2);
            });
            Check("invalid argument stops after one correction attempt", () => {
                var p = new FakePhone(); var h = new Handler { Reply = d => J.Obj("tool_calls", new object[] { Call(SceneId(d), "tap", "x", 500) }) };
                Reject(() => Run(p, h, true, 5, CancellationToken.None)); Assert(h.Count == 2 && p.Executes == 0);
            });
            Check("model asks then resumes after user answer", () => {
                var p = new FakePhone(); var h = new Handler(); int asked = 0;
                h.Reply = d => asked == 0 ? J.Obj("tool_calls", new object[] { Call(SceneId(d), "ask_user", "question", "选择哪一个联系人？", "choices", new[] { "第一个", "第二个" }) }) : p.Executes == 0 ? J.Obj("tool_calls", new object[] { Call(SceneId(d), "tap", "x", 500, "y", 500) }) : J.Obj("tool_calls", new object[] { Call(SceneId(d), "finish", "text", "已完成") });
                string result = Run(p, h, true, 3, CancellationToken.None, (q, t) => { Assert(p.Executes == 0); asked++; return Task.FromResult("第一个"); });
                Assert(result == "已完成" && asked == 1 && p.Executes == 1 && p.Captures == 3 && h.Request.Contains("第一个"));
            });
            Check("plain text uncertainty waits instead of completing", () => {
                var p = new FakePhone(); var h = new Handler(); int asked = 0;
                h.Reply = d => J.Obj("content", asked == 0 ? "你是想选哪一个？" : "已完成");
                Assert(Run(p, h, true, 1, CancellationToken.None, (q, t) => { asked++; return Task.FromResult("第一项"); }) == "已完成" && asked == 1 && p.Executes == 0 && h.Count == 2);
            });
            Check("protected capture waits without model request or operation", () => {
                var p = new FakePhone { ProtectedCaptures = 1 }; var h = new Handler { Reply = d => J.Obj("content", "已完成") }; int asked = 0;
                Assert(Run(p, h, true, 1, CancellationToken.None, (q, t) => { Assert(q.Manual && h.Count == 0 && p.Executes == 0); asked++; return Task.FromResult("已完成，继续"); }) == "已完成" && asked == 1 && p.Captures == 2);
            });
            Check("protected page during action waits and never claims execution", () => {
                var p = new FakePhone { ProtectedExecutions = 1 }; var h = new Handler(); int asked = 0;
                h.Reply = d => p.Executes == 0 ? J.Obj("tool_calls", new object[] { Call(SceneId(d), "key", "key", "home") }) : J.Obj("content", "已完成");
                Assert(Run(p, h, true, 3, CancellationToken.None, (q, t) => { Assert(p.Executes == 0 && q.Manual); asked++; return Task.FromResult("已完成，继续"); }) == "已完成" && asked == 1 && p.Executes == 1);
            });
            Check("cancel while awaiting answer prevents further model calls", () => {
                var p = new FakePhone(); var h = new Handler { Reply = d => J.Obj("content", "你想选择哪一个？") };
                using (var source = new CancellationTokenSource()) {
                    Reject(() => Run(p, h, true, 3, source.Token, async (q, t) => { source.CancelAfter(30); await Task.Delay(5000, t); return "ignored"; }));
                    Assert(h.Count == 1 && p.Executes == 0);
                }
            });
            Check("structured agent uses element ids without coordinates", () => {
                var p = new FakePhone { Elements = CalculatorTree("0").Elements }; var h = new Handler();
                h.Reply = d => p.Executes != 0 ? J.Obj("content", "已完成") : J.Obj("tool_calls", new object[] { Call(SceneId(d), "tap_node", "element_id", "n1") });
                Assert(Run(p, h, true, 5, CancellationToken.None) == "已完成" && p.Executes == 1 && !h.Request.Contains("image_url"));
            });
            Check("coordinate guessing in control mode requests screenshot first", () => {
                var p = new FakePhone { Elements = CalculatorTree("0").Elements }; var h = new Handler();
                bool usedScreenshot = false;
                h.Reply = d => { if (h.Count == 3) usedScreenshot = J.Encode(d).Contains("image_url"); return h.Count == 4 ? J.Obj("content", "已完成") : J.Obj("tool_calls", new object[] { h.Count == 2 ? Call(SceneId(d), "inspect_screen") : Call(SceneId(d), "tap", "x", 500, "y", 500) }); };
                Assert(Run(p, h, true, 6, CancellationToken.None) == "已完成" && p.Executes == 1 && h.Count == 4 && p.Captures == 3 && usedScreenshot);
            });
            Check("declined confirmation never executes", () => {
                var p = new FakePhone(); var h = new Handler { Reply = d => J.Obj("tool_calls", new object[] { Call(SceneId(d), "tap", "x", 1, "y", 2) }) };
                Reject(() => Run(p, h, false, 5, CancellationToken.None)); Assert(p.Executes == 0);
            });
            Check("multiple tool calls never execute", () => {
                var p = new FakePhone(); var h = new Handler { Reply = d => J.Obj("tool_calls", new object[] { Call(SceneId(d), "key", "key", "home"), Call(SceneId(d), "key", "key", "back") }) };
                Reject(() => Run(p, h, true, 5, CancellationToken.None)); Assert(p.Executes == 0);
            });
            Check("stale observation never executes", () => {
                var p = new FakePhone(); var h = new Handler { Reply = d => J.Obj("tool_calls", new object[] { Call(new string('b', 32), "key", "key", "home") }) };
                Reject(() => Run(p, h, true, 5, CancellationToken.None)); Assert(p.Executes == 0);
            });
            Check("confirmed scene mismatch does not repeat model requests", () => {
                var p = new FakePhone { Changed = true }; int index = 0;
                var h = new Handler { Reply = d => J.Obj("tool_calls", new object[] { Call(SceneId(d), "tap", "x", index++, "y", 2) }) };
                Reject(() => Run(p, h, true, 10, CancellationToken.None)); Assert(p.Executes == 0 && p.Captures == 1 && h.Count == 1);
            });
            Check("confirmed mismatch asks once and waits without model calls", () => {
                var p = new FakePhone { Changed = true }; var h = new Handler { Reply = d => J.Obj("tool_calls", new object[] { Call(SceneId(d), "tap", "x", 50, "y", 50) }) }; int asked = 0;
                using (var source = new CancellationTokenSource()) {
                    Reject(() => Run(p, h, true, 10, source.Token, async (q, t) => { asked++; Assert(h.Count == 1 && !q.Text.Contains("持续变化")); source.CancelAfter(30); await Task.Delay(5000, t); return "ignored"; }));
                }
                Assert(asked == 1 && h.Count == 1 && p.Executes == 0);
            });
            Check("tiny image noise does not reset repeated-action guard", () => {
                var p = new FakePhone { Frame = count => Enumerable.Repeat((byte)count, 6).ToArray() };
                var h = new Handler { Reply = d => J.Obj("tool_calls", new object[] { Call(SceneId(d), "tap", "x", 50, "y", 50) }) };
                Reject(() => Run(p, h, true, 6, CancellationToken.None)); Assert(p.Executes == 2 && h.Count == 3);
            });
            Check("step budget enforced", () => {
                var p = new FakePhone(); int index = 0;
                var h = new Handler { Reply = d => J.Obj("tool_calls", new object[] { Call(SceneId(d), "tap", "x", index++, "y", 2) }) };
                Reject(() => Run(p, h, true, 2, CancellationToken.None)); Assert(p.Executes == 2);
            });
            Check("canceled task never captures or executes", () => {
                var p = new FakePhone(); using (var cts = new CancellationTokenSource()) { cts.Cancel(); Reject(() => Run(p, new Handler(), true, 5, cts.Token)); Assert(p.Captures == 0 && p.Executes == 0); }
            });
            if (args.Contains("--device-readonly")) Check("real phone screenshot and app inventory (read only)", () => {
                var p = new PhoneBridge(AdbDevice.Resolve(Program.ConnectedDevices(), Settings.Load().Serial)); var s = p.Capture(CancellationToken.None).GetAwaiter().GetResult();
                Assert(s.Width > 0 && s.ImageBase64.Length > 100 && s.Thumbnail.Length == 40 * 72 * 3);
                Assert(p.InstalledApps(CancellationToken.None).GetAwaiter().GetResult().Contains("com.miui.calculator"));
                Console.WriteLine("DEVICE " + s.Width + "x" + s.Height + " capture succeeded");
            });
            if (args.Contains("--windows")) { WindowTests(); CollapseRegression(); }
            Console.WriteLine("TOTAL " + passed + " passed"); return 0;
        }
        catch (Exception ex) { Console.Error.WriteLine(ex); return 1; }
    }
}
