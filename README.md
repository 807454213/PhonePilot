# 手机智控 · PhonePilot

Windows 桌面上的 Android 投屏和 AI 操作助手。手机画面嵌入单个窗口，左侧聊天栏可以收起。无需模型密钥即可投屏，也可接入 DeepSeek 或兼容服务，用中文发出操作指令。

[下载 Windows 版](https://github.com/807454213/PhonePilot/releases/latest) · [使用说明](使用说明.txt) · [版本记录](CHANGELOG.md)

## 开始使用

1. 准备 Windows 10/11 x64、.NET Framework 4.8 和 [scrcpy](https://github.com/Genymobile/scrcpy)。本项目使用 scrcpy 5.0.1 进行开发。可运行 `winget install --id Genymobile.scrcpy -e`，也可把包含 `scrcpy.exe` 与 `adb.exe` 的目录加入 PATH。
2. 下载 Release 中的 `PhonePilot-2.6.0-win-x64.zip`，解压后运行 `PhonePilot.exe`。安装桌面快捷方式为可选步骤。
3. 打开 Android 手机的 USB 调试，连接数据线并在手机上授权。连接多台设备时，进入 **设置 → 选择手机**。已选手机离线时不会切到其他手机。
4. 展开 AI 助手，在 **设置 → 模型设置** 填写 HTTPS 地址、模型名和自己的密钥。测试连接会向所选接口发送内置测试图，可能产生费用。保存后按 **Ctrl+Enter** 发送指令。

例如，在支持的小米计算器上试试“打开计算器，计算 123 × 12”。匹配到本地快捷流程时结果为 1476，模型请求为零。

## 选择数据范围

| 使用方式 | 发给模型的数据 | 页面读不到时 |
| --- | --- | --- |
| 只投屏或成功的本地快捷计算 | 无 | 在电脑或手机上手动处理 |
| 默认 AI 模式 | 指令、近期摘要、前台应用、应用列表、操作结果及控件或截图 | 可使用手机截图定位 |
| 仅控件模式 | 指令、近期摘要、前台应用、操作结果及可读控件 | 暂停，等用户在手机上处理 |

**仅控件模式仍可能发送可读的聊天文字。** 它禁止上传手机截图和应用清单，画面仍在本机内存中用于检查操作前后的变化。此模式下请手动打开目标应用。默认 AI 模式可能上传整张手机画面，请先确认页面适合交给所选服务处理。

每次任务有独立的步数与请求次数上限。发送、删除、支付等动作依赖模型风险标记和本地关键词识别，存在漏判可能。重要操作建议开启“每一步都先让我确认”。停止任务只取消后续操作。请直接在手机上处理登录、密码和验证码。

## 本地构建

在 Windows PowerShell 5.1 或 PowerShell 7 中，从仓库根目录执行。使用系统自带的 .NET Framework C# 编译器，无需下载 NuGet 依赖。

```powershell
.\源码\编译.ps1
.\源码\测试.ps1 -Windows
.\PhonePilot.exe
```

- `测试.ps1` 使用模拟模型与手机。加 `-Windows` 后会在交互式桌面额外测试跨进程嵌入、侧栏切换、设备选择和模型设置，无需手机或真实密钥。
- `测试.ps1 -ProtectionProbe` 读取真机窗口保护状态。`-DeviceReadOnly` 和 `-ControlsProbe` 会读取手机画面或控件，`-CalculatorSmoke` 会实际操作计算器。请确认测试页面合适后再单独运行。
- `源码\打包.ps1` 编译、运行模拟与窗口测试，输出 ZIP 和 SHA-256 校验文件至 `artifacts`。发布包不含 scrcpy、用户设置和运行日志。
- `源码\安装.ps1` 把编译好的程序安装到 `%LOCALAPPDATA%\XiaomiMirror`，保留旧配置，备份原程序并创建桌面快捷方式。Ctrl+Alt+M 可以唤回程序。

## 项目结构

| 源文件 | 职责 |
| --- | --- |
| `Launcher.cs`、`AdbDevice.cs`、`MirrorHost.cs` | 设备发现、连接和投屏窗口生命周期 |
| `AiForm.cs`、`WindowShell.cs`、`UiTheme.cs` | 主窗口、聊天和任务交互 |
| `Agent.cs`、`AgentQuestion.cs`、`Model*.cs` | 模型请求、工具参数、确认和人工接管 |
| `PhoneBridge.cs`、`UiTree.cs`、`PhoneWindowState.cs` | ADB 操作、控件读取和页面校验 |
| `QuickCalculation.cs`、`ClipboardInput.cs` | 本地计算与单行文字输入 |

配置保留在 Windows 用户本地。不要把 `ai-settings.json`、`settings.ini`、历史日志、个人截图和备份提交到仓库。API Key 使用 Windows DPAPI，重新保存后绑定当前服务接口。回退到 2.5.2 时可能需要重新填写密钥。
