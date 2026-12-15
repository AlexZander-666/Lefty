# 纸波纹 · Zephyr 1.3

**按 `Ctrl+1` 写下想法，`Ctrl+S` 暂存，`Ctrl+2` 找回。** 想修改、取词或把文字写到别处，按 `Ctrl+3` 打开工作台。本地写作无需账号。

[English quick start](#english-quick-start) · [macOS 预览版](mac/README.md) · [验证记录](docs/verification.md)

## 选择安装包

| 系统 | 压缩包 | 使用条件 |
| --- | --- | --- |
| Windows 11 x64 | `ZBW-v1.3-win-x64.zip` | 自带运行时，适合首次使用 |
| Windows 11 x64 | `ZBW-v1.3-win-x64-lite.zip` | 轻量版，需安装微软 [.NET 8 Desktop Runtime x64](https://dotnet.microsoft.com/en-us/download/dotnet/8.0) |
| macOS 13+ | `ZBW-v1.3-macos-universal.zip`（构建目标） | Apple 芯片和 Intel Mac，操作与限制见 [Mac 指南](mac/README.md) |

两个 Windows 包功能相同，文件名均使用 `ZBW`。完整解压并保留同目录文件。**标准版双击 `ZBW.exe`，轻量版双击 `Start-ZBW.cmd`。** 启动脚本也可识别 `%USERPROFILE%\.dotnet` 下的 .NET 8 桌面运行时，只对本次启动生效。已在系统中安装对应运行时的用户也可直接打开轻量版的 `ZBW.exe`。

## 检查更新

右击 Windows 托盘图标，或在工作台「更多」中选择「检查更新…」。发现更新的 GitHub 正式版时，点「下载 ZIP」并选择保存目录。程序会匹配当前的标准版或轻量版，核对文件大小和 SHA-256，不覆盖同名文件。点「打开文件夹」即可找到更新包。**先另存重要草稿，再退出并解压到新目录。** 不会自动安装。Mac 用户见 [Mac 指南](mac/README.md#检查更新)。

更新功能免费，仅在手动检查或下载时联网。当前[发布页](https://github.com/AlexZander-666/Zephyr/releases/latest)属于私有仓库，需要有访问权限的 GitHub 账号。应用内下载使用已登录的 [GitHub CLI](https://cli.github.com/)（Windows 默认安装位置 `%ProgramFiles%\GitHub CLI\gh.exe`）。没有配置 CLI 时，点「GitHub 发布页」在浏览器登录并手动下载。检查更新不会上传草稿、截图或录音。

## 第一次使用

每次完全退出再启动时，银白色折纸 Z 会在鼠标所在屏幕的中央淡入。银光沿上笔、斜笔和下笔划过，标志随即淡出，快写或首次使用教程浮现。全程约 1.6 秒，背景透明，无文字和声音。快写启动时可以直接打字跳过动效，首字会保留。程序已驻留在托盘时，再次打开或用快捷键唤回均不重播。系统关闭动画或启用高对比度时直接显示窗口。

首次使用时会显示分步动画教程。已经关闭过教程的用户可从菜单重看。演示使用示例文字，不会读取屏幕、改动草稿或复制内容。点「下一步」继续，用 ← / → 翻页，点「重播动画」重看当前步骤。系统关闭动画时默认展示静态示例。点「跳过」、按 Esc 或完成教程即可开始快写。

右击托盘图标或打开工作台「更多」→「新手教程」可随时重看。教程右上角可以临时切换中英文。切换整个软件的语言请打开「外观与语言」。

以下是 Windows 的统一默认组合。全局操作用左手数字区，窗口内操作用字母区。快捷键被占用时，系统托盘会标明冲突。可点菜单打开相应功能，或在「快捷键…」改键。纸波纹不会自动切换布局，也不会改系统设置。

| 全局操作 | 快写 | 最近记录 | 工作台 | 屏幕取词 | 选定落点 |
| --- | --- | --- | --- | --- | --- |
| 默认 | `Ctrl+1` | `Ctrl+2` | `Ctrl+3` | `Ctrl+4` | `Ctrl+5` |


## 快写与最近记录

1. 启动、左击系统托盘图标或按 **Ctrl+1**，在快写框输入文字。回车换行，**Esc** 收起，重新打开可以续写。毛玻璃效果随 Windows 版本和透明度设置而变化。
2. 按 **Ctrl+S** 将这一条存入本次运行的最近记录，清空并收起快写框。保存不改动剪贴板。每条最多 32,767 个 UTF-16 单元。
3. 按 **Ctrl+2**，用滚轮或 ↑ ↓ 选择，回车或单击记录即可复制全文并收起。到目标位置自行粘贴。点「清空」后需要再确认一次。

最近记录保留最新 50 条，超出时移除最早的一条。**退出会清除所有快写、最近记录和工作台草稿。** 重要文字请先另存。快写和工作台各有一份草稿，切换时不会互相覆盖。要在工作台继续编辑快写，可从最近记录复制，再到工作台粘贴。

## 离线听写

1. 在快写或工作台点麦克风，或按 **Ctrl+Shift+A**。缺少语音包时先打开设置，此时不会开始录音。也可右击托盘图标选择「语音输入…」。
2. 选择语言和模型，点「下载所选」并等待校验完成，再点「应用」。引擎与模型独立安装，支持暂停、继续、取消、逐项导入或删除。更改目录不会搬移旧文件。下载连接 GitHub 和 Hugging Face，离线导入须使用[指定版本](docs/licenses/Voice.md)的原始 ZIP 和 GGUF。
3. 再点麦克风开始录音，再点一次结束。每段最多 60 秒。按 Esc、切换窗口或收起可取消。未能录音时请检查 Windows 的麦克风权限和输入设备。
4. 语音转文字只在本机进行。转写插入原草稿，替换选区，**Ctrl+Z** 可一次撤销。转写期间移位或改稿会先显示预览。向其他应用写入仍须单独确认。

默认推荐 Qwen3-ASR 0.6B Q4（669 MB），节省空间可选 Transcribe 2 Nano Q5（339 MB）。两者都支持中英文。双模型模式需要 Qwen 和 Nano Q8（504 MB），选择「英文」时使用 Nano Q8，选择「自动」或「中文」时使用 Qwen。语言选择独立于界面。共用的 Windows CPU 引擎约 10 MB，普通打字无需安装。可选 Transcribe 2 2B Q4 约 1.25 GB。

## 工作台

按 **Ctrl+3**，也可以在快写框内右击或按 **Ctrl+E**。拖动标题栏移动窗口。草稿框使用系统输入法，左下角麦克风可开始听写。右上角「更多」里可以置顶、开启双光标、拖出文字、搜索或更改外观。

| 操作 | 默认按键 | 用法 |
| --- | --- | --- |
| 离线听写 | `Ctrl+Shift+A` | 开始录音，再按转写，Esc 取消 |
| 屏幕取词 | `Ctrl+4` | 框选屏幕区域，按原文、英文片段或拼音首字母筛选，点选插入或回车取首项 |
| 回改 | `Ctrl+E` | 例如把「明天下午三点见」中的「三点」改成「四点」，先看预览再确认。也可以补逗号、加括号或撤去末段。用 `Ctrl+Z` 撤销 |

- **截图和贴图**　按 `Ctrl+4` 框选。可复制截图或识别全文，也能把原图置顶，未识别到文字时仍可使用图片。最多同时保留 5 张。拖动移动，滚轮缩放，点百分比恢复原大小，双击图片切换缩略。`Ctrl+C` 复制原图，`Ctrl+Shift+C` 复制成功后关闭，`Esc` 关闭当前贴图。
- **标注与识别**　点截图旁的「标注」可绘制、打码、取色、裁切、拼接及导出。点「工具」可识别二维码、提取 Markdown 表格、使用可选 PaddleOCR。打开工作台的「更多 → 截图与录屏」可用画板、打开图片和管理贴图。详见[截图工具](docs/capture-tools.md)。
- **长图与录屏**　按 `Ctrl+4` 后，按 `W` 选窗口、`F` 选显示器、`D` 延时 3 秒、`S` [手动滚动拼接](docs/scroll-capture.md)、`R` [录制视频或动图](docs/recording.md)。按 `H` 隐藏或显示工具栏。录屏需本机完整 FFmpeg，声音默认关闭。
- **直接写入**　在外部输入框按 `Ctrl+5` 选定落点，或在工作台点「选择落点」后于 15 秒内单击目标。用 `Ctrl+3` 唤起工作台时也可能自动选中当前输入框。核对窗口与控件后点「写入」，或在工作台草稿框按 `Ctrl+D`。只插入文字，不代按回车。每次尝试后重新选定落点。
- **兼容性**　支持可核实的标准 Unicode Edit 和部分 RichEdit。标准 WPF TextBox 仅在仍为空时接收单行文字。密码框、只读框、目标改变或无法核验时会拒写。微信、网页和 Office 等应用的控件各异，遇到不确定提示，先核对结果，再考虑「复制」或「拖出文字」。
- **双光标**　浏览一个参考窗口后，纸波纹会尝试把键盘焦点交还草稿。遇到可编辑区域、切换窗口或系统拒绝时会暂停。确认焦点后再打字。
- **识别**　取词需要对应的 Windows 语言组件。缺少时在系统语言选项中安装光学字符识别功能。小字、相似字和多音字可能识别有误，请核对候选。

## 外观、模拟输入与快捷键

所有功能免费开放。右击托盘图标选「外观与语言」，或在工作台按 **Ctrl+B**。选择中文或 English、明亮 / 暗黑 / 米白主题、强调色及外形，再点「应用」。界面语言与输入方式独立。升级时会恢复旧版暂存的自定义强调色和外形，沿用当前语言、主题与自定义快捷键。

- **工作台外形**　在预览区按住左键画轮廓，或导入 PNG、JPEG、BMP。请用纯色背景的清晰闭合线条或透明剪影，文件不超过 16 MB、最长边不超过 8,192 像素、总计不超过 2,400 万像素。纸波纹提取最大的外轮廓。凹陷过深、留不下输入区时，请画宽一些。可从托盘「恢复默认外观」。
- **模拟键盘输入**　在「更多」中开启，30 秒内点选允许自动输入的普通文本框，按 `Ctrl+G` 确认。仅限单行，最多 4,096 个 UTF-16 单元。切换焦点、点「停止」或按 `Ctrl+3` 可中断。已输入的文字会保留，请检查目标。
- **自定义按键**　右击托盘图标选「快捷键…」。选中一行，按 Ctrl 或 Alt 加字母或数字，可叠加 Shift。全局按键需避开工作台的 `Ctrl+E/B/D`。修改或恢复默认后点「应用」。
- **快捷键冲突**　`Ctrl+1` 至 `Ctrl+5` 是全局键，可能影响浏览器切换标签等操作。可从托盘打开功能并换键，建议避开工作台内置组合。`Ctrl+S` 仅在快写内保存，`Ctrl+G` 仅在等待模拟输入确认时启用。

## 隐私与退出

纸波纹不记录全局按键。快写、草稿、历史、落点正文和取词截图只在内存中处理。Windows 偏好保存在 `%LOCALAPPDATA%\Luobi\appearance.json`，包括语言、主题、颜色、快捷键和轮廓数据。同目录的空文件 `tour-seen` 只表示已关闭过教程。导入素描不会把原图或路径写入偏好文件。

录音、转写和贴图只在内存中处理，不自动保存或上传。每次转写后退出识别进程。听写偏好存放在 `%LOCALAPPDATA%\Luobi\voice.json`，默认语音目录为同级 `Zephyr Voice`，退出后保留已安装的语音包。主动点击「搜索」会把选中文字或整份草稿交给默认浏览器，在必应搜索。复制会覆盖系统剪贴板，系统或其他应用可能保留剪贴板历史。右击托盘图标选「退出并清除记录」结束运行。

## English quick start

**Capture tools** · After **Ctrl+4**, press **W** for a window, **F** for a monitor, **D** for a three-second delay, **S** for a [scrolling capture](docs/scroll-capture.md) or **R** to [record](docs/recording.md) using local FFmpeg. **H** toggles the toolbar. Choose **Annotate** to edit or **Tools** for QR, Markdown tables and optional PaddleOCR. The workspace’s **More → Capture & record** includes a whiteboard, local image editing and pin management. See the [capture guide](docs/capture-tools.md).

Choose **Check for updates…** in the Windows tray menu or under **More** in the workbench. For a newer stable release, choose **Download ZIP** and select a folder. Zephyr checks the size and SHA-256 of the matching standard or Lite ZIP. Save your drafts before quitting and extracting it to a new folder. Updates are manual. In-app downloads use a signed-in GitHub CLI in its default location. Alternatively, open **GitHub Releases** in your browser. Both routes require access to the private repository.

On a fresh launch, a silver Z fades in at the center of the display under the pointer. A glint follows its three strokes as Quick Note or the first-run tour appears. The 1.6-second intro has no sound. Start typing in Quick Note to skip it. Restoring the app from the tray never replays the intro. Windows reduced-motion and high-contrast settings disable it.

Extract the entire ZIP on Windows 11 x64. Open **`ZBW.exe`** for the standard edition or **`Start-ZBW.cmd`** for Lite. The standard ZIP includes its runtime. Lite requires Microsoft's [.NET 8 Desktop Runtime for x64](https://dotnet.microsoft.com/en-us/download/dotnet/8.0). Its launcher can also use a runtime under `%USERPROFILE%\.dotnet` without changing system settings. For macOS 13 or later, see the [Mac guide](mac/README.md).

The animated tour opens once, including after upgrading from 1.1. Select **English** for the tour, use the arrow keys to navigate and choose **Replay** to repeat a demo. **Skip** or Esc takes you straight to Quick Note. Reopen **Getting Started** from the tray menu or **More** in the workspace.

Zephyr uses the same default shortcuts on every Windows PC. The tray menu marks unavailable shortcuts. You can open each tool from the menu or choose **Shortcuts** to change a binding. Global shortcuts can override app-specific actions such as switching browser tabs.

1. Open the workspace, press **Ctrl+B** and select **English**, then **Apply**. Use your system keyboard or IME in either interface language.
2. **Ctrl+1** opens Quick Note. **Ctrl+S** saves the note in memory and hides the window. **Esc** keeps unfinished text. Press **Ctrl+2**, scroll or use the arrow keys, then press Enter or click a note to copy it. Paste it where you need it.
3. **Ctrl+3** opens a separate workspace. **Ctrl+4** lets you pin a screenshot, copy the image or copy all recognized text. Double-click a pin to shrink or restore it. **Ctrl+Shift+C** copies and closes it on success. **Ctrl+4** also offers text candidates and **Ctrl+E** opens revision tools. To insert a draft, press **Ctrl+5** in the destination field, verify the target, then click **Insert** or press **Ctrl+D** in the draft. If verification fails, check the field before using Copy or Drag text.
4. Choose **Shortcuts** in the tray menu to change global hotkeys that conflict with other apps. **Ctrl+B** in the workspace opens themes, custom colors and drawn or imported outlines. For **More → Simulate typing**, choose a permitted text field, press **Ctrl+G** within 30 seconds and check the result.

5. **Ctrl+Shift+A** or the microphone opens offline dictation. Download a model and the engine once, then select Apply. Press the shortcut again to start, repeat to transcribe, or press Esc to cancel. Clips are limited to one minute. Only the draft changes. Use Ctrl+Z to undo. Dual mode uses Nano Q8 for English and Qwen for Chinese or Auto.

All features are free. Zephyr keeps up to 50 recent notes in memory. **Quitting clears all drafts and notes.** Save important text elsewhere. Preferences, shape data and optional voice packs persist. Copy updates the clipboard. Search sends the selection or draft to Bing.

## 从源码构建

在 Windows 交互桌面安装 .NET 8 SDK、中文 OCR 组件、Visual Studio 2022 Build Tools 的 MSVC x64 工具和带 C++/WinRT 的 Windows SDK（本机使用 10.0.26100.0）。只有源码构建需要 C++ 工具，解压用户无需安装。首次恢复依赖需要网络。从仓库根目录依次运行以下脚本。测试会临时激活专用窗口，运行期间请避免切换焦点。

```powershell
.\scripts\test.ps1
.\scripts\package.ps1
.\scripts\package-lite.ps1
```

打包脚本先解压 ZIP，逐文件核对 SHA-256 并运行自测，再备份同名旧产物，将新目录、ZIP 和校验值放入 `dist/`。也可在解压目录执行 `.\ZBW.exe --self-test | Write-Output`。详见[验证记录](docs/verification.md)。

## 组件与许可

Windows 使用 WPF、WinMM 录音和系统 OCR。取词首字母筛选使用 [ToolGood.Words.Pinyin](https://github.com/toolgood/ToolGood.Words.Pinyin) 3.1.0.4，模拟输入使用 [GregsStack.InputSimulatorStandard](https://github.com/GregsStack/InputSimulatorStandard) 1.3.5。两端均可按需安装[离线语音组件](docs/licenses/Voice.md)。参见[第三方许可与声明](docs/licenses/)和 [Windows SDK 许可](https://aka.ms/WinSDKLicenseURL)。
