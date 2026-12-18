using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using System.Windows.Forms;

internal sealed class AdbDevice
{
    internal readonly string Serial, State, Model;
    private AdbDevice(string serial, string state, string model)
    { Serial = serial; State = state; Model = model; }

    internal static bool ValidSerial(string value)
    { return value != null && Regex.IsMatch(value, @"\A[a-zA-Z0-9_][a-zA-Z0-9._:-]{0,254}\z"); }

    internal static List<AdbDevice> Parse(string output)
    {
        var devices = new List<AdbDevice>();
        foreach (string line in output.Split('\n'))
        {
            Match row = Regex.Match(line.Trim(), @"^(\S+)\s+(device|unauthorized|offline|recovery|sideload|bootloader|authorizing|no permissions)(?:\s|$)");
            if (!row.Success || !ValidSerial(row.Groups[1].Value)) continue;
            string model = Regex.Match(line, @"\bmodel:([a-zA-Z0-9_.-]+)").Groups[1].Value.Replace('_', ' ');
            devices.Add(new AdbDevice(row.Groups[1].Value, row.Groups[2].Value, model));
        }
        return devices;
    }
    internal static string Resolve(List<AdbDevice> devices, string preferred)
    {
        if (!String.IsNullOrEmpty(preferred) && !ValidSerial(preferred))
            throw new Exception("设备编号无效。请在“设置 → 选择手机”中重新选择。");
        if (devices.Count == 0)
            throw new Exception("暂未发现手机\n\n请用数据线连接手机，开启 USB 调试，在手机上允许这台电脑调试后点击“重连”。");
        var matches = devices.Where(d => String.IsNullOrEmpty(preferred) || d.Serial == preferred).ToList();
        if (matches.Count == 0) throw new Exception("上次选择的手机未连接。\n请连接原手机，或在“设置 → 选择手机”中切换。");
        if (matches.Count != 1) throw new Exception("检测到多个设备或重复编号。\n请在“设置 → 选择手机”中指定一台，或只连接目标手机。");
        var device = matches[0];
        if (device.State == "unauthorized" || device.State == "authorizing")
            throw new Exception("手机已连接，正在等待授权。\n请在手机上允许 USB 调试，再点击“重连”。");
        if (device.State != "device") throw new Exception("手机暂时离线或未就绪。\n请解锁手机，重新插拔数据线后重试。");
        return device.Serial;
    }
    public override string ToString()
    {
        string status = State == "device" ? "可连接" : State == "unauthorized" || State == "authorizing" ? "等待授权" : "未就绪";
        return (Model == "" ? "Android" : Model) + "   ·   " + Serial + "   ·   " + status;
    }
}

internal sealed class DeviceForm : Form
{
    private readonly ComboBox devices;
    private readonly Button refresh, connect;
    private readonly Label hint;
    private readonly Func<List<AdbDevice>> discover;
    internal string SelectedSerial { get; private set; }

    internal DeviceForm(string preferred, Func<List<AdbDevice>> discoverDevices)
    {
        SelectedSerial = preferred;
        discover = discoverDevices;
        Text = "选择手机 · 手机智控";
        Font = new Font("Microsoft YaHei UI", 10);
        BackColor = Color.White; ForeColor = UiTheme.Ink;
        AutoScaleMode = AutoScaleMode.Dpi; AutoScaleDimensions = new SizeF(96, 96);
        ClientSize = new Size(530, 273); FormBorderStyle = FormBorderStyle.FixedDialog;
        StartPosition = FormStartPosition.CenterParent; MaximizeBox = MinimizeBox = false;
        var title = new Label { Text = "选择投屏和 AI 操作的手机", Font = new Font(Font.FontFamily, 15, FontStyle.Bold),
            AutoSize = true, Location = new Point(22, 21) };
        devices = new ComboBox { AccessibleName = "目标手机", DropDownStyle = ComboBoxStyle.DropDownList,
            Location = new Point(26, 73), Width = 374, DropDownWidth = 510 };
        refresh = AiForm.Button("刷新", false); refresh.SetBounds(412, 68, 92, 38);
        hint = new Label { ForeColor = UiTheme.Muted, Location = new Point(24, 122), Size = new Size(480, 70) };
        var cancel = AiForm.Button("取消", false); cancel.SetBounds(274, 208, 100, 38); cancel.DialogResult = DialogResult.Cancel;
        connect = AiForm.Button("保存并重连", true); connect.SetBounds(384, 208, 120, 38);
        Controls.AddRange(new Control[] { title, devices, refresh, hint, cancel, connect });
        refresh.Enabled = connect.Enabled = devices.Enabled = false;
        AcceptButton = connect; CancelButton = cancel;
        Shown += async delegate { await Reload(); };
        refresh.Click += async delegate { await Reload(); };
        devices.SelectedIndexChanged += delegate { UpdateHint(); };
        connect.Click += delegate {
            if (devices.SelectedIndex < 0) return;
            var selected = devices.SelectedItem as AdbDevice;
            SelectedSerial = selected == null ? "" : selected.Serial;
            DialogResult = DialogResult.OK;
        };
    }

    private async Task Reload()
    {
        refresh.Enabled = connect.Enabled = devices.Enabled = false;
        hint.Text = "正在检查 USB 调试连接…";
        try
        {
            var found = await Task.Run(discover);
            if (IsDisposed) return;
            devices.Items.Clear();
            devices.Items.Add("自动选择（仅连接一台设备时）");
            int index = String.IsNullOrEmpty(SelectedSerial) ? 0 : -1;
            foreach (var device in found)
            {
                int added = devices.Items.Add(device);
                if (device.Serial == SelectedSerial) index = added;
            }
            devices.Enabled = true;
            devices.SelectedIndex = index;
            if (index < 0)
            {
                connect.Enabled = false;
                hint.Text = "已记住的手机不在线。请选择目标手机，或选择自动模式。";
            }
        }
        catch (Exception ex) { if (!IsDisposed) hint.Text = ex.Message; }
        finally { if (!IsDisposed) refresh.Enabled = true; }
    }
    private void UpdateHint()
    {
        var device = devices.SelectedItem as AdbDevice;
        if (device != null)
        {
            connect.Enabled = device.State == "device";
            hint.Text = connect.Enabled ? "记住这台手机。下次它不在线时，不会自动改用其他设备。" :
                "请解锁手机并允许 USB 调试，然后点击“刷新”。";
            return;
        }
        connect.Enabled = devices.SelectedIndex == 0 && devices.Items.Count <= 2;
        hint.Text = devices.Items.Count > 2 ? "已发现多台设备。请从上方列表明确选择一台手机。" :
            devices.Items.Count == 1 ? "尚未发现设备。请用数据线连接手机，开启 USB 调试后刷新。" :
            "发现一台设备。自动选择不会记住设备编号，多台设备同时连接时会暂停。";
    }
}
