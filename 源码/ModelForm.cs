using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;

internal sealed class ModelForm : Form
{
    private readonly TextBox address, key;
    private readonly ComboBox model;
    private readonly NumericUpDown steps, requests;
    private readonly CheckBox confirmEach, preferUi, controlsOnly;
    private readonly Button save, test;
    private readonly Label result;
    private CancellationTokenSource testing;
    private readonly Action requestCue;
    internal ApiSettings Value;
    internal ModelForm(ApiSettings current, Action cue = null)
    {
        requestCue = cue;
        Text = "模型设置 · 手机智控"; Font = new Font("Microsoft YaHei UI", 10); BackColor = Color.White; ForeColor = AiForm.Ink;
        AutoScaleMode = AutoScaleMode.Dpi; AutoScaleDimensions = new SizeF(96, 96);
        ClientSize = new Size(600, 648); MinimumSize = new Size(580, 520); MaximizeBox = false; StartPosition = FormStartPosition.CenterParent;
        var grid = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 16, AutoScroll = true, Padding = new Padding(26, 18, 26, 20) };
        Controls.Add(grid);
        int[] heights = { 42, 48, 24, 36, 24, 36, 24, 36, 48, 38, 32, 32, 32, 32, 52, 46 };
        foreach (int h in heights) grid.RowStyles.Add(new RowStyle(SizeType.Absolute, h));
        grid.Controls.Add(new Label { Text = "连接你的模型", Font = new Font(Font.FontFamily, 20, FontStyle.Bold), AutoSize = true }, 0, 0);
        grid.Controls.Add(new Label { Text = "支持 DeepSeek 和兼容接口。仅控件模式下不上传手机截图或应用列表，\n仍会发送指令、对话摘要、当前应用标识和可读控件。", ForeColor = AiForm.Muted, Dock = DockStyle.Fill }, 0, 1);
        grid.Controls.Add(new Label { Text = "API 地址", AutoSize = true }, 0, 2);
        address = new TextBox { Text = current.BaseUrl, Dock = DockStyle.Top, AccessibleName = "API 地址" }; grid.Controls.Add(address, 0, 3);
        grid.Controls.Add(new Label { Text = "模型名称", AutoSize = true }, 0, 4);
        model = new ComboBox { Text = current.Model, Dock = DockStyle.Top, DropDownStyle = ComboBoxStyle.DropDown, AccessibleName = "模型名称" };
        model.Items.AddRange(new object[] { "deepseek-flash", "deepseek-v4-flash" }); grid.Controls.Add(model, 0, 5);
        grid.Controls.Add(new Label { Text = "API Key", AutoSize = true }, 0, 6);
        key = new TextBox { Text = current.Key, UseSystemPasswordChar = true, Dock = DockStyle.Top, AccessibleName = "API Key" }; grid.Controls.Add(key, 0, 7);
        grid.Controls.Add(new Label { Text = "密钥由当前 Windows 用户加密保存，更换接口需重新填写。\n“测试连接”只发送内置测试图片，不读取手机。", ForeColor = AiForm.Muted, Dock = DockStyle.Fill }, 0, 8);
        string keyAddress = current.BaseUrl;
        key.TextChanged += delegate { if (key.TextLength > 0) keyAddress = address.Text; };
        address.TextChanged += delegate {
            if (key.TextLength > 0 && !ApiSettings.SameService(keyAddress, address.Text))
            {
                key.Clear();
                result.ForeColor = AiForm.Muted;
                result.Text = "API 地址已变化，请填写该接口对应的密钥。";
            }
        };
        var limits = new FlowLayoutPanel { Dock = DockStyle.Fill, WrapContents = false };
        limits.Controls.Add(new Label { Text = "每次指令最多", AutoSize = true, Padding = new Padding(0, 4, 0, 0) });
        steps = new NumericUpDown { Minimum = 1, Maximum = 50, Value = current.MaxSteps, Width = 62, AccessibleName = "最大步数" }; limits.Controls.Add(steps);
        limits.Controls.Add(new Label { Text = "步，最多请求模型", AutoSize = true, Padding = new Padding(3, 4, 0, 0) });
        requests = new NumericUpDown { Minimum = 1, Maximum = 100, Value = current.MaxRequests, Width = 62, AccessibleName = "模型请求上限" };
        limits.Controls.Add(requests);
        limits.Controls.Add(new Label { Text = "次（含纠错）", AutoSize = true, Padding = new Padding(3, 4, 0, 0) });
        grid.Controls.Add(limits, 0, 9);
        confirmEach = new CheckBox { Text = "每一步都先让我确认", Checked = current.ConfirmEach, AutoSize = true }; grid.Controls.Add(confirmEach, 0, 10);
        preferUi = new CheckBox { Text = "优先使用界面控件加速，不可读时使用截图", Checked = current.PreferUi, AutoSize = true }; grid.Controls.Add(preferUi, 0, 11);
        controlsOnly = new CheckBox { Text = "仅控件模式 · 禁止上传手机截图和应用列表", Checked = current.ControlsOnly, AutoSize = true };
        grid.Controls.Add(controlsOnly, 0, 12);
        controlsOnly.CheckedChanged += delegate { UpdateMode(); }; UpdateMode();
        var links = new FlowLayoutPanel { Dock = DockStyle.Fill };
        var platform = new LinkLabel { Text = "DeepSeek API 控制台", AutoSize = true, LinkColor = AiForm.Orange, Margin = new Padding(0, 6, 20, 0) };
        platform.LinkClicked += delegate { System.Diagnostics.Process.Start("https://platform.deepseek.com/"); };
        links.Controls.Add(platform); grid.Controls.Add(links, 0, 13);
        result = new Label { ForeColor = AiForm.Muted, Dock = DockStyle.Fill }; grid.Controls.Add(result, 0, 14);
        var buttons = new FlowLayoutPanel { Dock = DockStyle.Fill };
        test = AiForm.Button("测试连接", false); save = AiForm.Button("保存设置", true); var cancel = AiForm.Button("取消", false);
        buttons.Controls.AddRange(new Control[] { test, save, cancel }); grid.Controls.Add(buttons, 0, 15);
        cancel.Click += delegate { if (testing != null) testing.Cancel(); Close(); };
        save.Click += delegate { try { Value = Read(); Value.Save(); DialogResult = DialogResult.OK; Close(); } catch (Exception ex) { result.Text = ex.Message; } };
        test.Click += async delegate { await Test(); };
        FormClosing += delegate { if (testing != null) testing.Cancel(); };
        CancelButton = cancel;
    }
    private void UpdateMode()
    {
        preferUi.Enabled = !controlsOnly.Checked;
        if (controlsOnly.Checked) preferUi.Checked = true;
        preferUi.Text = controlsOnly.Checked ? "优先使用界面控件，不可读时暂停" : "优先使用界面控件加速，不可读时使用截图";
    }
    private ApiSettings Read()
    {
        var value = new ApiSettings { BaseUrl = address.Text.Trim(), Model = model.Text.Trim(), Key = key.Text.Trim(), MaxSteps = (int)steps.Value, MaxRequests = (int)requests.Value, ControlsOnly = controlsOnly.Checked, ConfirmEach = confirmEach.Checked, PreferUi = preferUi.Checked };
        value.Validate(); return value;
    }
    private async Task Test()
    {
        if (testing != null) return;
        ApiSettings value; try { value = Read(); } catch (Exception ex) { result.Text = ex.Message; return; }
        testing = new CancellationTokenSource(TimeSpan.FromSeconds(150)); test.Enabled = save.Enabled = false;
        result.ForeColor = AiForm.Muted; result.Text = "正在测试图片理解与工具调用…";
        try
        {
            string marker = "TEST-" + Guid.NewGuid().ToString("N").Substring(0, 5).ToUpperInvariant();
            var picture = new PhoneSnapshot { Package = "local.connection.test", Width = 480, Height = 180 };
            using (var image = new Bitmap(480, 180))
            using (var g = Graphics.FromImage(image))
            using (var font = new Font("Arial", 30, FontStyle.Bold))
            using (var memory = new MemoryStream())
            {
                g.Clear(Color.White); g.DrawString(marker, font, Brushes.Black, 25, 55); image.Save(memory, ImageFormat.Jpeg);
                picture.ImageBase64 = Convert.ToBase64String(memory.ToArray());
            }
            var messages = new List<object> { J.Obj("role", "system", "content", "这只是内置连接测试，不操作手机。读取图片中的测试标记，调用一次 phone_action，action=wait，duration_ms=200，risk=normal，reason 只写图片中的完整测试标记，observation_id 复制截图编号。"), Agent.ImageMessage(picture) };
            using (var client = new ModelClient(value))
            {
                client.RequestStarted += delegate { if (requestCue != null) requestCue(); };
                var reply = await client.Complete(messages, testing.Token, true);
                var calls = J.Array(reply, "tool_calls");
                if (calls.Length != 1) throw new Exception("模型未返回工具调用，请确认它支持图片和工具调用。");
                var action = PhoneAction.Parse(calls[0] as Dictionary<string, object>);
                if (action.Kind != "wait" || action.Reason.Trim() != marker || action.Observation != picture.Id)
                    throw new Exception("未通过图片识别或工具参数检查，请更换支持图片与工具调用的模型。");
                if (!IsDisposed) { result.ForeColor = Color.FromArgb(34, 128, 91); result.Text = "连接成功：图片理解、工具调用均通过。未操作手机。\n点击“保存设置”后即可发送手机指令。"; }
            }
        }
        catch (OperationCanceledException) { if (!IsDisposed) result.Text = "测试已取消或超时，请检查网络后重试。"; }
        catch (System.Net.Http.HttpRequestException) { if (!IsDisposed) result.Text = "无法连接模型服务，请检查网络、API 地址和代理设置。"; }
        catch (Exception ex) { if (!IsDisposed) result.Text = ex.Message.Replace(value.Key, "[已隐藏]"); }
        finally { testing.Dispose(); testing = null; if (!IsDisposed) test.Enabled = save.Enabled = true; }
    }
}
