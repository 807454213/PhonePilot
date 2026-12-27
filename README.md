<p align="center">
  <img src="docs/images/phonepilot.png" width="76" alt="手机智控图标">
</p>

<h1 align="center">手机智控 · PhonePilot</h1>

<p align="center">
  在 Windows 上操控 Android 手机<br>
  <strong>单窗口投屏 · 可收起的对话栏 · DeepSeek</strong>
</p>

<p align="center">
  <a href="https://github.com/807454213/PhonePilot/releases/download/v2.6.0/PhonePilot-2.6.0-win-x64.zip"><strong>下载 Windows x64</strong></a>
  /
  <a href="https://github.com/807454213/PhonePilot/releases/tag/v2.6.0">v2.6.0 发布页</a>
  /
  <a href="CHANGELOG.md">更新记录</a>
</p>

<p align="center">
  <a href="#安装与连接">安装</a> ·
  <a href="#投屏操作">投屏</a> ·
  <a href="#配置-deepseek">模型配置</a> ·
  <a href="#指令示例">示例</a> ·
  <a href="#隐私与费用">隐私</a> ·
  <a href="#常见问题">帮助</a>
</p>

<p align="center">
  <img src="docs/images/overview.png" width="690" alt="手机智控主窗口。左侧显示本地计算过程，右侧演示计算器显示 123 × 12 的结果 1476">
  <br>
  <sub>PhonePilot 2.6.0 界面截图。计算器画面、设备与对话均为模拟示例。</sub>
</p>

**只想投屏？** 连好手机就能用鼠标和键盘操作，无需 API Key。想用中文指令交给 AI 处理，再[配置模型](#配置-deepseek)。

## 安装与连接

### 1. 在电脑上准备投屏组件

准备 Windows 10/11 x64、.NET Framework 4.8 和一根能传数据的 USB 线。PhonePilot 调用电脑上的 [scrcpy](https://github.com/Genymobile/scrcpy/blob/master/doc/windows.md) 和 ADB，发布包不包含这两个组件。开发时使用的 scrcpy 版本为 `5.0.1`。

打开 PowerShell，安装 scrcpy。已经安装的用户可以跳过。

```powershell
winget install --exact Genymobile.scrcpy
```

安装完成后重新打开 PowerShell，运行 `scrcpy --version`。看到版本号即可继续。手动安装时，请把同时包含 `scrcpy.exe` 和 `adb.exe` 的文件夹加入 Windows 的 `PATH`。

### 2. 下载并解压 PhonePilot

前往 [Releases](https://github.com/807454213/PhonePilot/releases/latest)，在 **Assets** 下选择 `PhonePilot-2.6.0-win-x64.zip`。完整解压到本地文件夹，确认里面有 `PhonePilot.exe`、`mirror.ico`、`使用说明.txt` 和安装脚本。GitHub 自动生成的 **Source code** 包需要自行编译。

<details>
<summary><strong>如何校验压缩包、创建桌面快捷方式或升级旧版</strong></summary>

下载同名的 `.zip.sha256` 文件，在下载目录打开 PowerShell，执行以下命令。两行长字符串应一致，大小写可忽略。

```powershell
(Get-FileHash .\PhonePilot-2.6.0-win-x64.zip -Algorithm SHA256).Hash
(Get-Content .\PhonePilot-2.6.0-win-x64.zip.sha256).Split(' ')[0]
```

如果想从桌面启动，先退出旧版，在**解压后能看到 PhonePilot.exe 的文件夹**中打开 PowerShell，再运行安装脚本。

```powershell
.\源码\安装.ps1
```

脚本安装到 `%LOCALAPPDATA%\XiaomiMirror`，保留现有设置，在 `backups` 下备份旧程序。安装后可按 <kbd>Ctrl</kbd> + <kbd>Alt</kbd> + <kbd>M</kbd> 唤回主窗口。回退到 2.5.2 时，如果新版已重新保存密钥，旧版可能需要重新配置。

</details>

### 3. 在手机上授权 USB 调试

1. 若设置里已有 **开发者选项**，直接进入下一步。否则在 **设置 → 关于手机** 中找到版本号，通常需要连续点按七次。不同品牌的入口可能不同，参阅 [Android 开发者选项说明](https://developer.android.com/studio/debug/dev-options?hl=zh-cn)。
2. 打开 **开发者选项 → USB 调试**，解锁手机，用 USB 数据线连接电脑。
3. 双击启动 `PhonePilot.exe`。在手机的 **允许 USB 调试** 提示中确认连接的是自己信任的电脑，再点允许。
4. 回到电脑，点击左侧圆形箭头 **重连**。右侧出现手机画面后，试着用鼠标滑动页面，确认显示和操作都正常。

**同时连接了多台设备？** 打开左侧滑杆图标 **设置 → 选择手机**，点 **刷新**，选中状态为“可连接”的目标，再点 **保存并重连**。投屏与 AI 操作会使用同一台设备。

<p align="center">
  <img src="docs/images/devices.png" width="536" alt="选择手机窗口，示例设备 Android Demo 的编号为 demo-01，状态为可连接">
</p>

自动模式只在检测到唯一设备时连接。手动指定后，即使它离线，程序也会等待原设备。换手机时请重新选择，注意模拟器也可能出现在列表里。

## 投屏操作

点击左侧的**对话气泡**，可以收起或展开 AI 助手。拖动左上角的橙色手机图标移动窗口，拖动左下角的斜线手柄调整高度。右侧画面会按手机比例调整。

<p align="center">
  <img src="docs/images/compact.png" width="31%" alt="收起聊天栏后，仅保留工具栏和手机画面">
  &nbsp;&nbsp;
  <img src="docs/images/display.png" width="60%" alt="投屏设置窗口，包含画面质量、播放手机声音、始终置顶和手机息屏选项">
  <br>
  <sub>左图为收起聊天栏后的窗口，右图为“设置 → 投屏设置”。</sub>
</p>

建议先用 **均衡**（1600 / 60 帧）。连接不稳定时试试 **流畅**（1280 / 30 帧），需要看清小字时可试 **高清**（2560 / 60 帧）。**始终置顶** 保存后立即生效，画质、声音和息屏设置需点击 **重连**。

| 想做什么 | 在哪里操作 |
| --- | --- |
| 返回上一页 / 回到桌面 | 在手机画面内点鼠标右键 / 中键 |
| 查看最近任务 | 点一下手机画面，再按 <kbd>左 Alt</kbd> + <kbd>S</kbd> |
| 粘贴电脑上的文字 | 先点手机输入框，再按 <kbd>左 Alt</kbd> + <kbd>V</kbd> |
| 发送指令或回复助手 | 在左侧输入框按 <kbd>Ctrl</kbd> + <kbd>Enter</kbd> |
| 停止当前任务 | 点左侧下方的方形停止按钮，收起聊天栏后仍可用 |
| 只启动独立投屏窗口 | 在程序目录运行 `.\PhonePilot.exe --mirror-only`，避免同时启动主窗口 |

## 配置 DeepSeek

打开 **设置 → 模型设置**。第一次用模型操作手机，建议勾选 **每一步都先让我确认**，熟悉操作流程后再决定是否关闭。

| 设置项 | 建议填写 |
| --- | --- |
| API 地址 | `https://api.deepseek.com` |
| 模型名称 | `deepseek-flash` |
| API Key | 在 [DeepSeek 控制台](https://platform.deepseek.com/) 创建自己的密钥，只粘贴到设置窗口 |
| 每次指令最多 | 初次可保留默认的 20 步、20 次请求，也可先调低请求上限 |
| 优先使用界面控件加速 | 默认开启，允许模型按控件编号定位 |
| 仅控件模式 | 不希望上传手机截图和应用列表时勾选，详见[隐私与费用](#隐私与费用) |

<p align="center">
  <img src="docs/images/model.png" width="565" alt="模型设置窗口，显示 DeepSeek 地址、模型名称、空白密钥框以及默认步数和请求上限">
</p>

1. 先核对接口域名，再输入密钥。更改地址后，原密钥会从输入框清除。
2. 点 **测试连接**。程序会发出一次带内置测试图的请求，验证图片理解和工具调用，可能产生费用。测试不读取手机。
3. 看到连接成功提示后，点 **保存设置**。回到聊天栏，确认标题下方显示模型名称。
4. 把手机切到可以分享的页面，再发送第一条指令。涉及私聊、登录或支付时，请先阅读下方的[数据范围](#隐私与费用)。

其他兼容服务应支持 HTTPS、OpenAI 格式的 `/chat/completions` 和工具调用。默认截图模式及连接测试还需要图片理解能力。可填写根地址、带 `/v1` 的地址或完整接口地址。参考 [DeepSeek 接入说明](https://api-docs.deepseek.com/zh-cn/) 和 [图像理解文档](https://api-docs.deepseek.com/zh-cn/guides/vision/)。

## 指令示例

### 先试一次本地计算

打开 AI 侧栏，点击“计算示例”或“打开相机”只会填入草稿。可以先修改或清空，点击发送后才会操作手机。“计算示例”会先在电脑上展示试算值，改动数字会同步刷新，试算无需手机或 API Key。点“复制结果”只会把最新数值复制到电脑剪贴板，保留当前草稿。开启逐步确认时，发送仍会使用模型。超过 6000 字时会显示超出字数并暂时禁用发送。实际执行后仍要读回手机结果才能确认完成。

本地快捷流程适用于支持的小米计算器，且需要关闭“每一步都先让我确认”。在聊天框输入下面这句话，按 <kbd>Ctrl</kbd> + <kbd>Enter</kbd>。

> 打开计算器，计算 123 × 12。

手机应显示 **1476**，左侧记录会提示本地快捷流程和 **0 次模型请求**。这个例子不需要密钥。快捷流程支持两个非负数的一次加、减、乘、除。控件不匹配时，已配置模型的用户可以选择是否改用模型。

### 再试一次需要回答的任务

先手动打开手机时钟，在模型设置中开启 **每一步都先让我确认** 并保存。然后回到聊天栏发送这条指令。

> 帮我设置一个倒计时。先问我要设多久，等我回答后再启动。

| 助手需要补充信息 | 助手等待操作确认 |
| :---: | :---: |
| ![示例追问，倒计时要设多长时间](docs/images/ask.png) | ![示例确认卡片，启动 10 分钟倒计时](docs/images/confirm.png) |
| 点“10 分钟”，也可以输入其他时长。 | 核对时长和目标按钮，再点“确认这一步”。 |

实际步骤取决于手机的时钟应用和模型。启动后请查看手机上的倒计时是否在递减。任务运行期间避免同时操作手机，以免页面变化导致暂停。

还可以试试这些有明确停止条件的指令。

- **查找页面**　“打开系统设置，找到 Wi-Fi 页面，停在列表，不切换网络。”
- **填写草稿**　“在当前输入框填入‘明天下午三点见’，不要发送。”
- **只读观察**　“告诉我当前页面有哪些可以点击的按钮，不要操作手机。”

## 隐私与费用

> [!IMPORTANT]
> **仅控件模式仍可能把聊天文字发给模型。** 如果当前页面不适合分享，请只使用投屏和手动操作。密码、验证码和支付凭证请直接在手机上填写。

| 使用方式 | 模型能收到什么 | 无法定位时 |
| --- | --- | --- |
| 手动投屏、成功的本地快捷计算 | 无 | 手动处理，或自行决定是否使用模型 |
| 默认 AI 模式 | 指令、近期摘要、前台应用、应用列表、操作结果和可读控件，必要时包含手机截图 | 可以上传整张手机截图定位 |
| 仅控件模式 | 指令、近期摘要、前台应用、操作结果和可读控件，不含手机截图或应用列表 | 暂停并请你处理，目标应用需手动打开 |

- **先确认再执行。** 发送、删除、购买等关键操作依靠模型标记和本地关键词判断，可能漏判。重要任务建议开启逐步确认。停止任务只能取消后续操作，已经发出的动作无法撤销。
- **区分步数和请求次数。** 一次纠错、回答追问后的再次判断或核对结果都可能用掉一次请求。每条指令可设 1–50 步、1–100 次请求。达到上限后停止。实际费用以模型服务商计费为准。
- **管理提醒。** 发起请求、等待回答或确认时会有提示音。打开 **设置 → 模型请求提示音** 可关闭，点 **试听提示音** 可预听。
- **清空上下文。** 点 **新对话** 清空本次会话记录和摘要。切换手机、接口、密钥或仅控件开关也会重置对话。已发送至第三方的数据由对应服务商处理。
- **保护本地文件。** 应用使用 Windows DPAPI 加密保存密钥。仅控件模式仍在本机内存处理画面用于校验。分享问题时请勿上传 `settings.ini`、`ai-settings.json`、历史日志、设备编号或私人截图。

## 常见问题

<details>
<summary><strong>电脑找不到手机、提示未授权或离线</strong></summary>

先解锁手机，换用支持数据传输的线，再打开 **设置 → 选择手机 → 刷新**。如果 ADB 在 PATH 中，也可以在 PowerShell 运行 `adb devices`。输出包含设备编号，请勿原样公开。

| 状态 | 处理方式 |
| --- | --- |
| 只有标题，没有设备 | 检查 USB 调试、线材和接口。Windows 可能需要安装手机厂商的 USB 驱动，参阅 [Android 硬件设备连接指南](https://developer.android.com/studio/run/device?hl=zh-cn)。 |
| `unauthorized` | 在手机上确认这台电脑的调试授权，再刷新。 |
| `offline` | 重新插拔数据线，保持解锁，再点重连。 |
| `device` 但仍连不上 | 检查是否保存了另一台手机，重新选中正确设备并保存。 |

</details>

<details>
<summary><strong>手机正常，电脑投屏却是黑屏或局部黑块</strong></summary>

如果只在登录或验证码页出现，应用可能启用了安全显示保护。请在手机上完成验证并离开该页，画面恢复后再点击 **已完成，继续**。程序不会绕过系统保护。

如果普通页面也出现局部黑块，先停止任务，再点 **设置 → 重建投屏连接**。若反复出现，可切到“流畅”画质后重连。反馈时写明系统版本、画质、横竖屏和复现步骤即可。

</details>

<details>
<summary><strong>连接测试失败，或任务很快达到请求上限</strong></summary>

- **401 / 403**　核对接口地址、密钥和模型访问权限。
- **402 / 429**　检查余额、额度和请求频率。程序不会自动重试失败的网络请求。
- **400 / 404 / 422**　检查模型名、接口路径、图片输入和工具调用支持。
- **反复观察同一页**　先停止任务，把目标缩小到一个页面或动作。仅控件模式下，如果应用不提供可读控件，请手动切换页面。

</details>

<details>
<summary><strong>中文粘贴失败或提示剪贴板已变化</strong></summary>

确认手机输入框已获得焦点，并松开 Ctrl、Shift 和 Alt。AI 粘贴会临时使用电脑剪贴板，遇到图片、文件或富文本会停止，以免覆盖原内容。先妥善保存剪贴板里的内容，再复制一段纯文字重试。系统剪贴板历史可能保留粘贴过的文字。

</details>

## 本地构建

在 Windows PowerShell 5.1 或 PowerShell 7 中，从仓库根目录运行。脚本使用系统的 .NET Framework C# 编译器，无需下载 NuGet 依赖。

```powershell
.\源码\编译.ps1
.\源码\测试.ps1 -Windows
.\PhonePilot.exe
```

<details>
<summary><strong>测试范围、打包和源码结构</strong></summary>

| 命令或参数 | 作用 |
| --- | --- |
| `.\源码\测试.ps1` | 使用模拟手机和模型，无需设备或密钥 |
| `-Windows` | 在交互式桌面增加跨进程嵌入、侧栏切换、设备选择和模型设置检查 |
| `-ProtectionProbe` | 读取真机窗口保护状态 |
| `-DeviceReadOnly` / `-ControlsProbe` | 读取真机画面、应用清单或控件，请先切到适合测试的页面 |
| `-CalculatorSmoke` | 在真实手机上操作计算器并核对结果 |
| `.\源码\打包.ps1` | 编译、运行模拟与窗口测试，将 ZIP 和 SHA-256 校验文件输出至 `artifacts` |

| [源码目录](源码/) | 职责 |
| --- | --- |
| `Launcher.cs`、`AdbDevice.cs`、`MirrorHost.cs` | 设备发现、连接和投屏窗口生命周期 |
| `AiForm.cs`、`WindowShell.cs`、`UiTheme.cs` | 主窗口、聊天和任务交互 |
| `Agent.cs`、`AgentQuestion.cs`、`Model*.cs` | 模型请求、工具参数、确认和人工接管 |
| `PhoneBridge.cs`、`UiTree.cs`、`PhoneWindowState.cs` | ADB 操作、控件读取和页面校验 |
| `QuickCalculation.cs`、`ClipboardInput.cs` | 本地计算与单行文字输入 |

</details>

<p align="center">
  <a href="#安装与连接">返回安装教程</a>　·　
  <a href="使用说明.txt">离线使用说明</a>　·　
  <a href="https://github.com/807454213/PhonePilot/issues">反馈问题</a>
</p>
