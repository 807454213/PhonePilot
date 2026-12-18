using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;

[assembly: System.Reflection.AssemblyTitle("手机智控")]
[assembly: System.Reflection.AssemblyProduct("手机智控")]
[assembly: System.Reflection.AssemblyDescription("手机智控与 AI 聊天控制")]
[assembly: System.Reflection.AssemblyVersion("2.6.0.0")]

internal static class Program
{
    internal const string WindowTitle = "手机智控 · 手机画面";
    internal static bool IsMirrorTitle(string title) { return title == WindowTitle || title == "小米14 · 手机控制"; }
    internal static readonly string AppFolder = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "XiaomiMirror");
    private static readonly object LogLock = new object();

    [DllImport("user32.dll")] private static extern bool SetForegroundWindow(IntPtr window);
    [DllImport("user32.dll")] private static extern bool ShowWindowAsync(IntPtr window, int command);
    [DllImport("user32.dll")] private static extern bool IsIconic(IntPtr window);

    [STAThread]
    private static int Main(string[] args)
    {
        Application.EnableVisualStyles();
        Application.SetCompatibleTextRenderingDefault(false);
        Directory.CreateDirectory(AppFolder);
        try
        {
            Settings settings = Settings.Load();
            if (args.Contains("--settings") || (Control.ModifierKeys & Keys.Shift) != 0)
            {
                using (SettingsForm form = new SettingsForm(settings))
                    if (form.ShowDialog() == DialogResult.OK) settings.Save();
                return 0;
            }

            if (!args.Contains("--mirror-only"))
            {
                using (Mutex aiLock = new Mutex(false, @"Local\XiaomiMirror.AI"))
                {
                    bool acquired;
                    try { acquired = aiLock.WaitOne(0); }
                    catch (AbandonedMutexException) { acquired = true; }
                    if (!acquired)
                    {
                        foreach (Process existing in Process.GetProcessesByName(Path.GetFileNameWithoutExtension(Application.ExecutablePath)))
                            using (existing)
                                if (existing.Id != Process.GetCurrentProcess().Id && existing.MainWindowTitle == AiForm.Title)
                                { ShowWindowAsync(existing.MainWindowHandle, 9); SetForegroundWindow(existing.MainWindowHandle); break; }
                        return 0;
                    }
                    try { Application.Run(new AiForm(settings)); return 0; }
                    finally { aiLock.ReleaseMutex(); }
                }
            }

            using (Mutex launchLock = new Mutex(false, @"Local\XiaomiMirror.Launch"))
            {
                bool acquired;
                try { acquired = launchLock.WaitOne(0); }
                catch (AbandonedMutexException) { acquired = true; }
                if (!acquired)
                {
                    for (int attempt = 0; attempt < 30; attempt++)
                    {
                        if (FocusExisting()) return 0;
                        Thread.Sleep(100);
                    }
                    Log("Another launcher is checking the connection; duplicate launch ignored.");
                    return 0;
                }
                try
                {
                    if (FocusExisting()) return 0;
                    do
                    {
                        try { return LaunchMirror(settings); }
                        catch (Exception error)
                        {
                            Log("Launcher error: " + error.GetType().Name);
                            if (MessageBox.Show(error.Message + "\n\n处理完成后点击“重试”，或取消后稍后双击桌面图标。", "手机智控 · 连接提示", MessageBoxButtons.RetryCancel, MessageBoxIcon.Information) != DialogResult.Retry)
                                return 1;
                        }
                    } while (true);
                }
                finally { launchLock.ReleaseMutex(); }
            }
        }
        catch (Exception error)
        {
            Log("Launcher error: " + error.GetType().Name);
            MessageBox.Show("投屏暂时未能启动。\n\n" + error.Message, "手机智控", MessageBoxButtons.OK, MessageBoxIcon.Information);
            return 1;
        }
    }

    internal static bool FocusExisting()
    {
        foreach (Process process in Process.GetProcessesByName("scrcpy"))
        {
            using (process)
            {
                try
                {
                    if (!IsMirrorTitle(process.MainWindowTitle) || process.MainWindowHandle == IntPtr.Zero) continue;
                    if (IsIconic(process.MainWindowHandle)) ShowWindowAsync(process.MainWindowHandle, 9);
                    bool focused = SetForegroundWindow(process.MainWindowHandle);
                    Log("Reused existing mirror. PID=" + process.Id + "; focused=" + focused);
                    return true;
                }
                catch (InvalidOperationException) { }
            }
        }
        return false;
    }

    internal static string FindScrcpy()
    {
        List<string> candidates = new List<string>();
        foreach (string path in (Environment.GetEnvironmentVariable("PATH") ?? "").Split(';'))
        {
            string directory = Environment.ExpandEnvironmentVariables(path.Trim().Trim('"'));
            if (Path.IsPathRooted(directory)) candidates.Add(Path.Combine(directory, "scrcpy.exe"));
        }
        foreach (string root in new[] {
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), @"Microsoft\WinGet\Packages"),
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), @"WinGet\Packages") })
        {
            if (!Directory.Exists(root)) continue;
            foreach (string package in Directory.GetDirectories(root, "Genymobile.scrcpy*"))
                candidates.AddRange(Directory.GetFiles(package, "scrcpy.exe", SearchOption.AllDirectories).OrderByDescending(File.GetLastWriteTimeUtc));
        }
        string executable = candidates.FirstOrDefault(path => File.Exists(path) && File.Exists(Path.Combine(Path.GetDirectoryName(path), "adb.exe")));
        if (executable == null) throw new Exception("没有找到已安装的投屏组件。\n请安装 scrcpy，并确保 scrcpy.exe 和 adb.exe 在同一个 PATH 目录下。");
        return executable;
    }

    internal static string AdbDevices(string adb)
    {
        using (Process process = new Process())
        {
            process.StartInfo = new ProcessStartInfo(adb, "devices -l") {
                UseShellExecute = false, CreateNoWindow = true,
                RedirectStandardOutput = true, RedirectStandardError = true
            };
            process.Start();
            Task<string> output = process.StandardOutput.ReadToEndAsync();
            Task<string> error = process.StandardError.ReadToEndAsync();
            if (!process.WaitForExit(12000))
            {
                process.Kill();
                throw new Exception("手机连接检查超时。\n请重新插拔数据线，保持手机解锁后重试。");
            }
            if (process.ExitCode != 0) throw new Exception("手机连接服务暂时不可用。\n请重新连接手机后重试。");
            Task.WaitAll(output, error);
            return output.Result;
        }
    }

    internal static List<AdbDevice> ConnectedDevices()
    {
        return AdbDevice.Parse(AdbDevices(Path.Combine(Path.GetDirectoryName(FindScrcpy()), "adb.exe")));
    }
    internal static ProcessStartInfo MirrorStartInfo(Settings settings, bool embedded, out string serial)
    {
        string executable = FindScrcpy();
        var devices = AdbDevice.Parse(AdbDevices(Path.Combine(Path.GetDirectoryName(executable), "adb.exe")));
        serial = AdbDevice.Resolve(devices, settings.Serial);
        string arguments = MirrorArguments(settings, embedded, serial);
        Log("Starting mirror; embedded=" + embedded + ", quality=" + settings.Quality);
        var info = new ProcessStartInfo(executable, arguments) {
            WorkingDirectory = Path.GetDirectoryName(executable), UseShellExecute = false,
            CreateNoWindow = true, RedirectStandardOutput = true, RedirectStandardError = true
        };
        info.EnvironmentVariables["ADB"] = Path.Combine(Path.GetDirectoryName(executable), "adb.exe");
        return info;
    }
    internal static string MirrorArguments(Settings settings, bool embedded, string serial)
    {
        if (!AdbDevice.ValidSerial(serial)) throw new ArgumentException("手机编号无效。");
        int maximumSize = settings.Quality == "smooth" ? 1280 : settings.Quality == "sharp" ? 2560 : 1600;
        int fps = settings.Quality == "smooth" ? 30 : 60;
        int height = Math.Max(360, Math.Min(960, Screen.PrimaryScreen.WorkingArea.Height - 100));
        string arguments = "--serial " + serial + " --window-title \"" + WindowTitle + "\"" +
            " --max-size=" + maximumSize + " --max-fps=" + fps + " --window-height=" + height +
            " --stay-awake --no-clipboard-autosync --shortcut-mod=lalt";
        if (!settings.Audio) arguments += " --no-audio";
        if (settings.Topmost && !embedded) arguments += " --always-on-top";
        if (settings.ScreenOff) arguments += " --turn-screen-off";
        if (embedded) arguments += " --window-borderless --window-x=-32000 --window-y=-32000 --render-fit=stretched --no-window-aspect-ratio-lock";
        return arguments;
    }

    private static int LaunchMirror(Settings settings)
    {
        using (Process process = new Process())
        {
            string serial;
            process.StartInfo = MirrorStartInfo(settings, false, out serial);
            process.OutputDataReceived += delegate(object sender, DataReceivedEventArgs line) { LogVideo(line.Data); };
            process.ErrorDataReceived += delegate(object sender, DataReceivedEventArgs line) { LogVideo(line.Data); };
            process.Start();
            process.BeginOutputReadLine();
            process.BeginErrorReadLine();
            process.WaitForExit();
            Log("Mirror closed. ExitCode=" + process.ExitCode);
            if (process.ExitCode == 2)
                throw new Exception("手机连接已中断。\n重新连接手机后，可点击“重试”恢复投屏。");
            if (process.ExitCode != 0)
                throw new Exception("投屏窗口未能正常启动。\n请检查手机连接；若仍无法启动，可以按住 Shift 双击图标，切换为“流畅”画质后重试。\n\n详细记录位于应用目录的 launcher.log。");
            return 0;
        }
    }

    internal static void LogVideo(string line)
    {
        // Only record dimensions. Raw scrcpy output may include device identifiers and file paths.
        if (String.IsNullOrEmpty(line)) return;
        Size video = MirrorHost.TextureSize(line);
        if (!video.IsEmpty) Log("Video texture " + video.Width + "x" + video.Height);
    }
    internal static void Log(string text)
    {
        try
        {
            lock (LogLock)
            {
                string path = Path.Combine(AppFolder, "launcher.log");
                if (File.Exists(path) && new FileInfo(path).Length > 1024 * 1024)
                    File.WriteAllText(path, "", Encoding.UTF8);
                File.AppendAllText(path, DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss") + " " + text + Environment.NewLine, Encoding.UTF8);
            }
        }
        catch (IOException) { }
        catch (UnauthorizedAccessException) { }
    }
}

internal sealed class Settings
{
    internal string Serial = "";
    internal string Quality = "balanced";
    internal bool Audio, Topmost, ScreenOff;
    internal bool ChatExpanded;
    internal bool ModelRequestSound = true;
    internal static Settings Load(string path = null)
    {
        Settings settings = new Settings();
        path = path ?? Path.Combine(Program.AppFolder, "settings.ini");
        if (!File.Exists(path)) return settings;
        foreach (string line in File.ReadAllLines(path, Encoding.UTF8))
        {
            string[] parts = line.Split(new[] { '=' }, 2);
            if (parts.Length != 2) continue;
            switch (parts[0].Trim())
            {
                case "serial": settings.Serial = parts[1].Trim(); break;
                case "quality": if (new[] { "smooth", "balanced", "sharp" }.Contains(parts[1])) settings.Quality = parts[1]; break;
                case "audio": settings.Audio = parts[1] == "true"; break;
                case "topmost": settings.Topmost = parts[1] == "true"; break;
                case "screen_off": settings.ScreenOff = parts[1] == "true"; break;
                case "ai_panel_open": settings.ChatExpanded = parts[1] == "true"; break;
                case "model_request_sound": settings.ModelRequestSound = parts[1] == "true"; break;
            }
        }
        return settings;
    }
    internal void Save(string path = null)
    {
        File.WriteAllLines(path ?? Path.Combine(Program.AppFolder, "settings.ini"), new[] {
            "serial=" + Serial, "quality=" + Quality, "audio=" + Audio.ToString().ToLowerInvariant(),
            "topmost=" + Topmost.ToString().ToLowerInvariant(), "screen_off=" + ScreenOff.ToString().ToLowerInvariant(),
            "ai_panel_open=" + ChatExpanded.ToString().ToLowerInvariant(), "model_request_sound=" + ModelRequestSound.ToString().ToLowerInvariant()
        }, Encoding.UTF8);
    }
}

internal sealed class SettingsForm : Form
{
    internal SettingsForm(Settings settings)
    {
        Text = "手机智控 · 偏好设置";
        AutoScaleMode = AutoScaleMode.Dpi;
        AutoScaleDimensions = new SizeF(96, 96);
        ClientSize = new Size(500, 468);
        FormBorderStyle = FormBorderStyle.FixedDialog;
        MaximizeBox = false;
        MinimizeBox = false;
        StartPosition = FormStartPosition.CenterScreen;
        BackColor = Color.White;
        Font = new Font("Microsoft YaHei UI", 10);
        string iconPath = Path.Combine(Program.AppFolder, "mirror.ico");
        if (File.Exists(iconPath)) Icon = new Icon(iconPath);

        Controls.Add(new Label { Text = "手机智控", Font = new Font(Font.FontFamily, 22, FontStyle.Bold), ForeColor = Color.FromArgb(32, 35, 42), AutoSize = true, Location = new Point(28, 24) });
        Controls.Add(new Label { Text = "你的手机，一键出现在电脑上。", AutoSize = true, ForeColor = Color.DimGray, Location = new Point(30, 77) });
        Controls.Add(new Label { Text = "画面质量", AutoSize = true, Location = new Point(30, 124) });
        ComboBox quality = new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList, Location = new Point(151, 119), Size = new Size(316, 30) };
        quality.Items.AddRange(new object[] { "流畅 · 1280 / 30 帧", "均衡 · 1600 / 60 帧（推荐）", "高清 · 2560 / 60 帧" });
        quality.SelectedIndex = settings.Quality == "smooth" ? 0 : settings.Quality == "sharp" ? 2 : 1;
        Controls.Add(quality);
        CheckBox audio = new CheckBox { Text = "播放手机声音（转到电脑）", Checked = settings.Audio, AutoSize = true, Location = new Point(31, 172) };
        CheckBox topmost = new CheckBox { Text = "投屏窗口始终置顶", Checked = settings.Topmost, AutoSize = true, Location = new Point(31, 210) };
        CheckBox screenOff = new CheckBox { Text = "手机息屏，电脑继续显示", Checked = settings.ScreenOff, AutoSize = true, Location = new Point(31, 248) };
        Controls.AddRange(new Control[] { audio, topmost, screenOff });
        Controls.Add(new Label { Text = "鼠标右键返回    中键回桌面\nAlt + V 粘贴文字    Alt + O 手机息屏", AutoSize = false, Size = new Size(438, 53), ForeColor = Color.FromArgb(90, 97, 108), Location = new Point(31, 299) });
        Controls.Add(new Label { Text = "保存后，下次新开投屏时生效。", AutoSize = true, ForeColor = Color.DimGray, Location = new Point(31, 365) });
        LinkLabel help = new LinkLabel { Text = "使用说明", AutoSize = true, Location = new Point(31, 418), LinkColor = Color.FromArgb(210, 92, 18) };
        help.LinkClicked += delegate {
            string path = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "使用说明.txt");
            if (File.Exists(path)) Process.Start(path);
            else MessageBox.Show(this, "未找到使用说明，请查看项目 README。", "手机智控");
        };
        Controls.Add(help);
        Button cancel = new Button { Text = "取消", DialogResult = DialogResult.Cancel, Size = new Size(92, 38), Location = new Point(266, 402), FlatStyle = FlatStyle.Flat };
        cancel.FlatAppearance.BorderColor = Color.LightGray;
        Button save = new Button { Text = "保存设置", Size = new Size(106, 38), Location = new Point(371, 402), FlatStyle = FlatStyle.Flat, BackColor = Color.FromArgb(245, 111, 34), ForeColor = Color.White };
        save.FlatAppearance.BorderSize = 0;
        save.Click += delegate {
            settings.Quality = new[] { "smooth", "balanced", "sharp" }[quality.SelectedIndex];
            settings.Audio = audio.Checked;
            settings.Topmost = topmost.Checked;
            settings.ScreenOff = screenOff.Checked;
            DialogResult = DialogResult.OK;
            Close();
        };
        Controls.AddRange(new Control[] { cancel, save });
        AcceptButton = save;
        CancelButton = cancel;
    }
}
