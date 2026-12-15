# 左助 · Lefty

[官网](https://alexzander-666.github.io/Lefty/) · [下载 v1.1](https://github.com/AlexZander-666/Lefty/releases/tag/v1.1) · [开发版预览](https://alexzander-666.github.io/Lefty/#preview) · [关于 Alex](https://alexzander-666.github.io/Lefty/#alex)

读论文时想记下一行推导，或想从截图里摘一句话？左助是 Windows 11 和 macOS 上的中英文快写工具。快写、屏幕取词和草稿编辑都可以在本机完成，无需注册。

## 先试一条快写

1. 按 **Ctrl+1** 写下想法，再按 **Ctrl+S** 暂存。此时剪贴板内容保持不变。
2. 按 **Ctrl+2** 选中记录，回车复制，回到原来的窗口粘贴。
3. 需要改写时，按 **Ctrl+3** 打开独立工作台。要从图片提取文字，按 **Ctrl+4** 框选并核对结果。

**退出会清空草稿和最近记录。** 需要长期保留的内容，请先粘贴到文档里。

## 下载版与开发版

当前公开版 **v1.1** 发布于改名前，应用内仍显示「纸波纹」或 Zephyr，文件名沿用 ZBW。下文和当前 `main` 分支均对应 v1.1。

| 操作 | v1.1 可下载 | v1.3 开发中 |
| --- | --- | --- |
| 启动 | 快写框 | 工作台，按 Ctrl+1 进入快写 |
| Ctrl+S | 快写暂存 | 保存并复制，会覆盖剪贴板 |
| 最近记录 | 免费 5 条，Pro 预览 50 条 | 50 条 |
| 截图与语音 | 框选取词 | 新增截图标注、滚动拼接和离线听写 |
| 个性化 | 主题、轮廓和快捷键 | 可排列常用工具，沿手绘轮廓调整按钮 |

[查看 v1.3 操作预览](https://alexzander-666.github.io/Lefty/#preview)。开发版功能尚未随 v1.1 安装包提供。

[English quick start](#english-quick-start) · [macOS 预览版](mac/README.md) · [验证记录](docs/verification.md)

## 选择安装包

点下表中的文件名即可下载，无需登录 GitHub。解压前可用发布页的 [SHA-256 校验清单](https://github.com/AlexZander-666/Lefty/releases/download/v1.1/ZBW-v1.1-SHA256SUMS.txt) 核对文件。

| 系统 | 压缩包 | 使用条件 |
| --- | --- | --- |
| Windows 11 x64 | [ZBW-v1.1-win-x64.zip](https://github.com/AlexZander-666/Lefty/releases/download/v1.1/ZBW-v1.1-win-x64.zip) | 自带运行时，适合首次使用 |
| Windows 11 x64 | [ZBW-v1.1-win-x64-lite.zip](https://github.com/AlexZander-666/Lefty/releases/download/v1.1/ZBW-v1.1-win-x64-lite.zip) | 轻量版，需安装微软 [.NET 8 Desktop Runtime x64](https://dotnet.microsoft.com/en-us/download/dotnet/8.0) |
| macOS 13+ | [ZBW-v1.1-macos-universal.zip](https://github.com/AlexZander-666/Lefty/releases/download/v1.1/ZBW-v1.1-macos-universal.zip) | Apple 芯片和 Intel Mac，操作与限制见 [Mac 指南](mac/README.md) |

两个 Windows 包功能相同，文件名均使用 `ZBW`。完整解压并保留同目录文件。**标准版双击 `ZBW.exe`，轻量版双击 `Start-ZBW.cmd`。** 启动脚本也可识别 `%USERPROFILE%\.dotnet` 下的 .NET 8 桌面运行时，只对本次启动生效。已在系统中安装对应运行时的用户也可直接打开轻量版的 `ZBW.exe`。

以下使用 Windows 默认按键。首次启动时，若默认组合已被占用，纸波纹会尝试切换到下表的备用方案。右击托盘图标查看实际按键。手动设置的快捷键不会自动替换。

| 功能 | 快写 | 最近记录 | 工作台 | 屏幕取词 |
| --- | --- | --- | --- | --- |
| 默认 | `Ctrl+1` | `Ctrl+2` | `Ctrl+3` | `Ctrl+4` |
| 备用 | `Ctrl+4` | `Ctrl+5` | `Ctrl+Alt+Q` | `Ctrl+Alt+E` |

## 快写与最近记录

1. 启动、左击系统托盘图标或按 **Ctrl+1**，在快写框输入文字。回车换行，**Esc** 收起，重新打开可以续写。毛玻璃效果随 Windows 版本和透明度设置而变化。
2. 按 **Ctrl+S** 或 **Ctrl+Enter** 将这一条存入本次运行的最近记录，清空并收起快写框。保存不改动剪贴板。每条最多 32,767 个 UTF-16 单元。
3. 按 **Ctrl+2**，用滚轮或 ↑ ↓ 选择，回车或单击记录即可复制全文并收起。到目标位置自行粘贴。点「清空」后需要再确认一次。

**退出会清除所有快写、最近记录和工作台草稿。** 重要文字请先另存。快写和工作台各有一份草稿，切换时不会互相覆盖。要在工作台继续编辑快写，可从最近记录复制，再到工作台粘贴。

## 工作台

按 **Ctrl+3**，也可以在快写框内右击或按 **Ctrl+E**。拖动标题栏移动窗口。草稿框支持系统输入法，左下角的键盘图标可打开纸波纹内置的输入面板。右上角「更多」里可以置顶、开启双光标、拖出文字、搜索或更改外观。

| 操作 | 默认按键 | 用法 |
| --- | --- | --- |
| 拼音 | `Ctrl+Shift+1` | 输入 `nihao` 或 `nh`，空格取首项，1–6 选词，− / = 翻页，回车输入原拼音。用 v 表示 ü |
| 手写 | `Ctrl+Shift+2` | 用鼠标或笔书写，停笔后点选候选字 |
| 符号 | `Ctrl+Shift+3` | 选择标点、数学符号、箭头或表情 |
| 英文 | `Ctrl+Shift+4` | 直接键入，或点屏幕键盘，⇧ 切换一次大写或上档符号 |
| 屏幕取词 | `Ctrl+4` | 框选屏幕区域，按原文、英文片段或拼音首字母筛选，点选插入或回车取首项 |
| 回改 | `Ctrl+E` | 例如把「明天下午三点见」中的「三点」改成「四点」，先看预览再确认。也可以补逗号、加括号或撤去末段。用 `Ctrl+Z` 撤销 |

- **直接写入**　在外部输入框按 `Ctrl+Alt+V` 选定落点，或在工作台点「选择落点」后于 15 秒内单击目标。用 `Ctrl+3` 唤起工作台时也可能自动选中当前输入框。核对窗口与控件后点「写入」，或在工作台草稿框按 `Ctrl+Enter`。只插入文字，不代按回车。每次尝试后重新选定落点。
- **兼容性**　支持可核实的标准 Unicode Edit 和部分 RichEdit。标准 WPF TextBox 仅在仍为空时接收单行文字。密码框、只读框、目标改变或无法核验时会拒写。微信、网页和 Office 等应用的控件各异，遇到不确定提示，先核对结果，再考虑「复制」或「拖出文字」。
- **双光标**　浏览一个参考窗口后，纸波纹会尝试把键盘焦点交还草稿。遇到可编辑区域、切换窗口或系统拒绝时会暂停。确认焦点后再打字。
- **识别**　取词和手写需要对应的 Windows 语言组件。缺少时在系统语言选项中安装光学字符识别或手写功能。小字、相似字和多音字可能识别有误，请核对候选。

## 外观、版本与快捷键

右击托盘图标选「外观与语言」，或在工作台按 **Ctrl+,**。选择中文或 English，再点「应用」。界面语言与输入方式独立。首次使用默认开启 Pro 预览，可在本机切换到免费版，预览无需付费。

| 功能 | 免费版 | Pro 预览 |
| --- | --- | --- |
| 快写、工作台输入、回改、取词、普通写入、复制与拖放 | 支持 | 支持 |
| 最近记录 | 最新 5 条 | 最新 50 条 |
| 明亮、暗黑、米白及圆角矩形、椭圆、对话框 | 支持 | 支持 |
| 自定义强调色、手绘工作台轮廓、导入素描、模拟键盘输入 | 不提供 | 支持 |

**超出上限时移除最早的记录。切回免费版并应用时，只保留最新 5 条，重新开启 Pro 也无法找回其余记录。**

- **工作台外形**　在预览区按住左键画轮廓，或导入 PNG、JPEG、BMP。请用纯色背景的清晰闭合线条或透明剪影，文件不超过 16 MB、最长边不超过 8,192 像素、总计不超过 2,400 万像素。纸波纹提取最大的外轮廓。凹陷过深、留不下输入区时，请画宽一些。可从托盘「恢复默认外观」。
- **模拟键盘输入**　在「更多」中开启，30 秒内点选允许自动输入的普通文本框，按 `Ctrl+Alt+S` 确认。仅限单行，最多 4,096 个 UTF-16 单元。切换焦点、点「停止」或按 `Ctrl+3` 可中断。已输入的文字会保留，请检查目标。
- **自定义按键**　右击托盘图标选「快捷键…」。选中一行，按 Ctrl 或 Alt 加字母或数字，可叠加 Shift。`Ctrl+E` 是保留键。修改或恢复默认后点「应用」。
- **快捷键冲突**　`Ctrl+1` 至 `Ctrl+4` 和 `Ctrl+Alt+V` 是全局键，可能影响浏览器切换标签等操作。可从托盘打开功能并换键，建议避开工作台内置组合。`Ctrl+S` 仅在快写内保存，`Ctrl+Alt+S` 仅在等待模拟输入确认时启用。

## 隐私与退出

纸波纹不记录全局按键。快写、草稿、历史、落点正文和取词截图只在内存中处理。Windows 偏好保存在 `%LOCALAPPDATA%\Luobi\appearance.json`，包括语言、主题、版本选择、快捷键和轮廓数据。导入素描不会把原图或路径写入偏好文件。

输入和识别在本机完成。主动点击「搜索」会把选中文字或整份草稿交给默认浏览器，在必应搜索。复制会覆盖系统剪贴板，系统或其他应用可能保留剪贴板历史。右击托盘图标选「退出并清除记录」结束运行。

## English quick start

Lefty is a bilingual writing assistant for Windows and macOS. [Download v1.1](https://github.com/AlexZander-666/Lefty/releases/tag/v1.1) without signing in. It shipped as Zephyr, so the files still use ZBW. This guide covers v1.1. The [v1.3 preview](https://alexzander-666.github.io/Lefty/#preview) adds offline dictation, screenshot annotation and customizable tool layouts. In v1.3, saving also copies the note to the clipboard.

Extract the entire ZIP on Windows 11 x64. Open **`ZBW.exe`** for the standard edition or **`Start-ZBW.cmd`** for Lite. The standard ZIP includes its runtime. Lite requires Microsoft's [.NET 8 Desktop Runtime for x64](https://dotnet.microsoft.com/en-us/download/dotnet/8.0). Its launcher can also use a runtime under `%USERPROFILE%\.dotnet` without changing system settings. For macOS 13 or later, see the [Mac guide](mac/README.md).

If the default shortcuts are unavailable at first launch, Zephyr tries **Ctrl+4** for Quick Note, **Ctrl+5** for recent notes, **Ctrl+Alt+Q** for the workspace and **Ctrl+Alt+E** for text capture. Check the tray menu for active shortcuts. Custom shortcuts stay as configured.

1. Open the workspace, press **Ctrl+,** and select **English**, then **Apply**. English input is selected by default in English mode. You can still choose another input method without changing your draft.
2. **Ctrl+1** opens Quick Note. **Ctrl+S** or **Ctrl+Enter** saves the note in memory and hides the window. **Esc** keeps unfinished text. Press **Ctrl+2**, scroll or use the arrow keys, then press Enter or click a note to copy it. Paste it where you need it.
3. **Ctrl+3** opens a separate workspace. Use **Ctrl+Shift+1 / 2 / 3 / 4** for Pinyin, handwriting, symbols or English. **Ctrl+4** captures text and **Ctrl+E** opens revision tools. To insert a draft, press **Ctrl+Alt+V** in the destination field, verify the target, then click **Insert**. If verification fails, check the field before using Copy or Drag text.
4. Choose **Shortcuts** in the tray menu to change global hotkeys that conflict with other apps. **Ctrl+,** in the workspace opens themes and window shapes. Pro preview adds custom colors, drawn or imported outlines and simulated typing at no charge. For simulated typing, choose a permitted text field, press **Ctrl+Alt+S** within 30 seconds and check the result.

Free keeps five notes and Pro preview keeps 50. **Switching to Free permanently discards all but the latest five. Quitting clears all drafts and notes.** Save important text elsewhere. Only preferences and shape data persist. Copy updates the clipboard. Search sends the selection or draft to Bing.

## 从源码构建

在 Windows 交互桌面安装 .NET 8 SDK 和中文 OCR 组件，从仓库根目录依次运行。首次恢复依赖需要网络。测试会临时激活专用窗口，运行期间请避免切换焦点。

```powershell
.\scripts\test.ps1
.\scripts\package.ps1
.\scripts\package-lite.ps1
```

打包脚本先解压 ZIP，逐文件核对 SHA-256 并运行自测，再备份同名旧产物，将新目录、ZIP 和校验值放入 `dist/`。也可在解压目录执行 `.\ZBW.exe --self-test | Write-Output`。详见[验证记录](docs/verification.md)。

## 组件与许可

Windows 使用 WPF、Windows Ink 和系统 OCR。取词首字母筛选使用 [ToolGood.Words.Pinyin](https://github.com/toolgood/ToolGood.Words.Pinyin) 3.1.0.4，模拟输入使用 [GregsStack.InputSimulatorStandard](https://github.com/GregsStack/InputSimulatorStandard) 1.3.5。两端共享基于 Android PinyinIME 的[离线词库](src/Luobi/Lexicon/README.md)。参见[第三方许可与声明](docs/licenses/)和 [Windows SDK 许可](https://aka.ms/WinSDKLicenseURL)。
