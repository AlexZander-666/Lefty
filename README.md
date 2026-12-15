# 左助 · Lefty 1.3

[官网](https://alexzander-666.github.io/Lefty/) · [下载 v1.3 Windows x64](https://github.com/AlexZander-666/Lefty/releases/tag/v1.3) · [v1.1 使用说明](https://github.com/AlexZander-666/Lefty/tree/v1.1#readme) · [关于 Alex](https://alexzander-666.github.io/Lefty/#alex)

v1.3 本次发布 Windows x64 完整包。旧版 v1.1 使用旧名纸波纹（Zephyr），启动文件为 `ZBW.exe` 或 `ZBW.app`。在 v1.1 中，`Ctrl+S` 只暂存，按 `Ctrl+2` 选中记录并回车才会复制。

左助是 Windows 和 macOS 上的中英文快写助手，支持离线听写和屏幕取词。本地写作无需账号。本文的快捷键和功能说明以 Windows 为准，macOS 见 [Mac 指南](mac/README.md)。

**打开左助就能在工作台写作。** 想临时记一笔，按 `Ctrl+1` 切到快写，`Ctrl+S` 保存并复制，`Ctrl+V` 粘贴，`Ctrl+2` 找回。按 `Ctrl+3` 回到工作台继续原来的草稿。

[English quick start](#english-quick-start) · [macOS 预览版](mac/README.md) · [验证记录](docs/verification.md)

## 选择安装包

下表列出当前源码的构建产物。下载旧版时，请按压缩包内的说明启动。

| 系统 | 压缩包 | 使用条件 |
| --- | --- | --- |
| Windows 11 x64 | `Lefty-v1.3-win-x64.zip` | 自带运行时，适合首次使用 |
| Windows 11 x64 | `Lefty-v1.3-win-x64-lite.zip` | 轻量版，需安装微软 [.NET 8 Desktop Runtime x64](https://dotnet.microsoft.com/en-us/download/dotnet/8.0) |
| macOS 13+ | `Lefty-v1.3-macos-universal.zip`（构建目标） | 支持 Apple 芯片和 Intel Mac。解压后打开 `Lefty.app`，操作与限制见 [Mac 指南](mac/README.md) |

两个 Windows 包功能相同。完整解压并保留同目录文件。**标准版双击 `Lefty.exe`，轻量版双击 `Start-Lefty.cmd`。** 启动脚本也可识别 `%USERPROFILE%\.dotnet` 下的 .NET 8 桌面运行时，只对本次启动生效。已在系统中安装对应运行时的用户也可直接打开轻量版的 `Lefty.exe`。

## 检查更新

右击 Windows 托盘图标选择「检查更新…」，或从工作台「更多」选择「检查更新…」。发现更新的 GitHub 正式版时，点「下载 ZIP」并选择保存目录。程序会匹配当前的标准版或轻量版，核对文件大小和 SHA-256，不覆盖同名文件。点「打开文件夹」即可找到更新包。**先另存重要草稿，再退出并解压到新目录。** 不会自动安装。Mac 用户见 [Mac 指南](mac/README.md#检查更新)。

更新功能免费，仅在手动检查或下载时联网。[公开发布页](https://github.com/AlexZander-666/Lefty/releases/latest)支持免登录下载。应用内下载使用已登录的 [GitHub CLI](https://cli.github.com/)（Windows 默认安装位置 `%ProgramFiles%\GitHub CLI\gh.exe`）。没有配置 CLI 时，点「GitHub 发布页」在浏览器中手动下载。检查更新不会上传草稿、截图或录音。

## 第一次使用

首次启动和完全退出后再启动，左助都会打开**工作台**。鼠标所在屏幕中央会短暂显示银白色标志，约 1.6 秒后淡出。直接打字可跳过动画。Windows 关闭动画或启用高对比度时直接显示工作台。

左助运行时，再次打开应用或左击图标（Windows 系统托盘、macOS 菜单栏），都会将工作台带到前台，不重播启动动画。右击图标可打开功能菜单。

**Windows 右下角找不到左助？** 换目录解压便携包后，Windows 可能把新版图标放进折叠区。点时钟旁的「∧」，将左助图标拖到时钟旁即可常显。也可以再次打开同一目录的 `Lefty.exe` 唤回工作台。

**新手教程只在你主动打开时显示。** 右击托盘图标选择「新手教程」，或在工作台点「更多」→「新手教程」。点「下一步」或用 ← / → 翻页，点「重播动画」重看当前步骤，按 Esc 关闭。教程内切换语言只影响演示。

Windows 教程共 11 步。第 1 步介绍工作台，第 4–5 步演示下载模型和离线听写，第 6–7 步演示截图、取词和区域录屏，第 10 步演示卸载前如何核对路径、取消勾选要保留的项目。所有画面均为示例，教程不会改动草稿、下载模型、录音录屏或卸载软件。

以下是 Windows 的统一默认组合。全局操作用左手数字区，窗口内操作用字母区。快捷键被占用时，系统托盘会标明冲突。可点菜单打开相应功能，或在「快捷键…」改键。左助不会自动切换布局，也不会改系统设置。

| 全局操作 | 快写 | 最近记录 | 工作台 | 截图 |
| --- | --- | --- | --- | --- |
| 默认 | `Ctrl+1` | `Ctrl+2` | `Ctrl+3` | `Ctrl+4` |

## 快写与最近记录

1. 按 **Ctrl+1** 收起工作台或最近记录，只显示快写输入框。回车换行，**Esc** 收起，重新打开可以续写。毛玻璃效果随 Windows 版本和透明度设置而变化。
2. 按 **Ctrl+S** 将原文存到最近记录并放入系统剪贴板。在目标处按 **Ctrl+V** 粘贴。快写保存后清空并收起，工作台保存后保留原稿。剪贴板忙时保留原稿，稍后再试。每条最多 32,767 个 UTF-16 单元。
3. 按 **Ctrl+2**，用滚轮或 ↑ ↓ 选择，回车或单击记录即可复制全文并收起。到目标位置自行粘贴。点「清空」后需要再确认一次。

最近记录保留最新 50 条，超出时移除最早的一条。**退出会清除所有快写、最近记录和工作台草稿。** 重要文字请先另存。快写和工作台各有一份草稿，切换时不会互相覆盖。要在工作台继续编辑快写，可从最近记录复制，再到工作台粘贴。

在快写框中按 **Ctrl+R** 可打开「语言与主题」。在「快捷键」中设定的查找文件、复制草稿、搜索、置顶、双光标、拖出文字、模拟手动输入等快捷键也可直接使用。复制草稿只复制当前快写内容，不加入最近记录。搜索优先使用选中文字。「拖出文字」会显示临时拖动按钮。启动模拟输入后仍须点选目标框并单独确认。最近记录和截图结果中的专用操作仅在对应界面生效。

## 中英互译（Windows）

工作台和快写默认开启本机互译。停输约 450 毫秒后开始翻译，遇到中英混排可选择目标语言。复制译文不会覆盖原稿。点工作台首页的「中英互译」图标可关闭或重新开启，取消固定后仍可在首页切换。

标准版与轻量版均包含约 157 MiB 的[离线翻译模型](docs/licenses/Translation.md)。翻译无需联网。停止翻译约 30 秒后会释放模型，下次翻译时重新载入。人名、术语和数字请对照原文核实。

## 离线听写

1. 在快写或工作台点麦克风，或按 **Ctrl+W**。缺少语音包时先打开设置，此时不会开始录音。也可右击托盘图标选择「语音输入…」。
2. 选择语言和模型，点「下载所选」并等待校验完成，再点「应用」。引擎与模型独立安装，支持暂停、继续、取消、逐项导入或删除。更改目录不会搬移旧文件。下载连接 GitHub 和 Hugging Face，离线导入须使用[指定版本](docs/licenses/Voice.md)的原始 ZIP 和 GGUF。
3. 再点麦克风开始录音，再点一次结束。每段最多 60 秒。按 Esc、切换窗口或收起可取消。未能录音时请检查 Windows 的麦克风权限和输入设备。
4. 语音转文字只在本机进行。转写插入原草稿，替换选区，**Ctrl+Z** 可一次撤销。转写期间移位或改稿会先显示预览。

中文推荐 Qwen3-ASR 0.6B Q4（669 MB），英文推荐 Transcribe 2 Nano Q8（504 MB）。打开「更多 → 语音输入设置」，也可以点模型下方的「浏览器下载」，再点「导入」校验文件。双模型模式下，英文用 Nano Q8，自动和中文用 Qwen。两个模型共用约 10 MB 的 Windows CPU 引擎。

**Windows 麦克风**　默认跟随系统。录音条会显示输入设备名称，波形只表示收到的信号强度。若设备是远程桌面或混音软件提供的虚拟输入，即使你没有说话也可能看到波动。请核对该输入是否传入了人声。可在「更多 → 语音输入设置 → 麦克风」单独指定本机麦克风或耳机，再点「应用」。这不会更改 Windows 默认设备。指定设备断开时，左助会提示重新选择。

## 工作台

按 **Ctrl+3** 返回工作台，或左击系统托盘图标。拖动标题栏移动窗口。草稿框使用系统输入法，点麦克风可开始听写。在 Windows 首页工具栏可以直接置顶、开启双光标、拖出文字、搜索或更改外观。

工作台使用默认矩形，随正文和工具栏行数自动调整大小。拖动右下角的斜线、各边或四角可手动调整，双击斜线恢复自动。手动尺寸仅保留在本次运行中。达到可用空间上限后，正文可独立滚动。

标题栏的键盘图标用于启动「模拟手动输入」。「确认模拟输入」仅在选好目标文本框、等待确认时通过快捷键触发。编辑草稿时可使用系统的剪切、复制和粘贴。如需改词，请选中文字后重新输入，按 `Ctrl+Z` 可撤销。

| 操作 | 默认按键 | 用法 |
| --- | --- | --- |
| 离线听写 | `Ctrl+W` | 开始录音，再按转写，Esc 取消 |
| 截图 | `Ctrl+4` | 单击窗口或拖动框选。拖动框内移动选区，拖动边或角调整大小。按 O 取词，按原文、英文片段或拼音首字母筛选，点选插入或回车取首项 |

- **[截图和贴图](docs/capture-tools.md)**　按 `Ctrl+4` 可直接截取当前工作台或快写。按 `B` 隐藏或显示原窗口，`H` 或 `F1` 切换工具栏。右下角工具栏可选复制（`C`）、贴图（`P`）、取词（`O`）或复制识别全文（`X`）。退格重选，Esc 取消。贴图可拖动、滚轮缩放、双击切换缩略，最多保留 5 张。
- **长图与录屏**　按 `Ctrl+4`，框选前后均可点「长截图」或按 `S`。点「开始」拍首屏，把鼠标移到正文手动下滚，保留约三分之一重叠，停稳后点「接图」。最后一屏接好后点「完成」，在工作台复制或贴出[完整长图](docs/scroll-capture.md)。框选前按 `R` [录屏](docs/recording.md) 或 `O` 直接取词。滚动截图与录屏会自动隐藏原窗口。录屏需本机完整 FFmpeg，声音默认关闭。
- **把文字带到其他应用**　按 `Ctrl+S` 保存并复制，再到目标位置按 `Ctrl+V`。要逐字输入单行草稿，可在工作台选择「模拟手动输入」，点选允许模拟输入的文本框后按 `Ctrl+F` 确认。
- **双光标**　在工作台点击「双光标」，或在快写框按已设置的双光标快捷键。浏览同一个参考窗口时，松开鼠标左键，左助会尝试把键盘焦点交还原来的草稿。遇到可编辑区域、切换参考窗口或系统拒绝时会暂停。确认焦点后再打字。再次点击图标或按同一快捷键可以关闭。
- **识别**　取词需要对应的 Windows 语言组件。缺少时在系统语言选项中安装光学字符识别功能。小字、相似字和多音字可能识别有误，请核对候选。

## 查找文件（Windows，免费）

点工作台标志右侧的 **查找文件**，也可从 **更多 → 查找文件** 进入。输入文件名的一部分。空格分隔的词需要同时出现，例如 `年报 2026 pdf`。按 ↑ ↓ 选择，回车或双击在资源管理器中选中文件。Esc 关闭。不会运行文件或搜索文件内容。

左助并行查询 Windows 索引和本机目录，优先检查桌面、下载、文档等常用位置。最多显示 50 个匹配项。即时遍历有时间和数量限制，未入索引的深层文件可能遗漏。关闭窗口后停止查找，不保存搜索记录。详见 [Lertaro 来源及范围](docs/licenses/Lertaro.md)。

## 卸载软件（Windows，免费）

在工作台点 **更多 → 卸载软件**，选中一个已注册的桌面软件，点「卸载…」核对软件名称、卸载程序和路径。**匹配的专属文件夹和注册表项默认勾选，清理时永久删除，不经过回收站，也不备份。** 可取消勾选需要保留的项目。点「确认卸载」后，按软件自己的卸载程序提示操作。

等待期间可点「停止等待」或关闭窗口。左助将跳过清理，已经启动的卸载程序会继续运行。卸载器成功退出并且原安装记录消失后，左助才复核并清理勾选项。取消、失败、需重启或仍有安装记录时跳过清理。共享位置、归属不明或无权删除的项目会保留。卸载器自身仍可能删除其管理的文件和设置。适用范围和来源见 [BCU 核心代码说明](docs/licenses/BCU.md)。

## 常用功能和功能下载（Windows，免费）

工作台标志右侧默认依次是「查找文件」「语言与主题」「置顶」「中英互译」。右上角「更多」（…）提供语音输入设置、查找文件、教程、卸载软件、更新、恢复外观和最近记录操作。用右上角的横线收起工作台，按 `Ctrl+3` 切换显隐，按 `Ctrl+S` 保存并复制。

**调整图标位置**　长按约半秒，拖到同一栏的另一图标上松开。顶部四个功能和底部工具栏分别排序，顺序保存在本机。按 Esc 或拖到栏外松开可取消。要拖出草稿文字，按住「拖出文字」后直接移动鼠标。

1. 首页和托盘菜单都可打开「常用功能」和「快捷键」。在「常用功能」搜索并勾选要固定的功能，用箭头排序，再点「应用」。关联功能会同步勾选。
2. 点「移除不常用」，看到「这样会移除所有‘常用功能’以外的所有功能哦」后再确认。未选的功能和对应快捷键随即停用。保留管理、恢复、基本输入和退出入口。不会清空当前草稿或记录。
3. 已移除的功能不会自动回到首页。需要时重新勾选并应用，或点「恢复全部功能」。内置代码保留在主程序内。录屏有独立组件，移除时尝试卸载。如果文件正在使用，请重启后在「功能下载」里重试。语音包在这里单独管理，不随批量移除删除。
4. 「功能下载」从 NuGet 获取指定版本的组件，核验包及 DLL 的 SHA-256。安装需要网络和当前目录的写入权限。录屏还需要自行安装 FFmpeg。更换便携目录时，组件文件以该目录为准，功能选择仍保存在本机偏好中。
5. 有些命令只在快写、最近记录或截图结果中生效。快写和历史导航图标会进入对应窗口。模拟输入仍须先选择目标并按确认键。

## 外观、模拟输入与快捷键

所有功能免费开放。点工作台首页的「语言与主题」图标、按 **Ctrl+R**，或从托盘选择「语言与主题」。选择中文或 English、明亮 / 暗黑 / 米白主题，核对预览后点「应用」。界面语言与输入方式独立。

**查看当前快捷键**　在「快捷键」中修改后点「应用」，首页、更多菜单、常用功能、托盘和快写的提示立即更新。首页图标和更多菜单显示首个组合键，悬停可查看全部。空间不足时，标题栏优先保留图标，悬停仍能查看。清空绑定后按键提示消失。截图浮层内的单字母是选区操作键，和打开截图的全局快捷键分开显示。

- **窗口外观**　当前 Windows 版只使用默认矩形。外形选择、手绘、导入素描、橡皮泥布局和「捏一捏」暂时停用，旧版轮廓与布局设置仍保留。
- **模拟手动输入**　点工作台标题栏的键盘图标，30 秒内点选允许自动输入的普通文本框，按 `Ctrl+F` 确认。仅限单行，最多 4,096 个 UTF-16 单元。切换焦点、点「停止」或按 `Ctrl+3` 可中断。已输入的文字会保留，请检查目标。
- **自定义按键**　右击托盘图标选「快捷键…」。按名称或按键搜索，点组合键修改，点 + 追加，点 × 移除。可全部清空。同一功能可设置多组组合键，使用 Ctrl 或 Alt 加字母、数字、小键盘数字或 F1–F24（F12 除外），可叠加 Shift。保留系统编辑常用键。全局及同一窗口内的绑定不能冲突。修改或恢复默认后点「应用」。
- **快捷键冲突**　`Ctrl+1` 至 `Ctrl+4` 是全局键，可能影响浏览器切换标签等操作。启动或开始模拟输入时，如果注册失败，弹窗会列出冲突键。点「修改快捷键」即可换键。确认键冲突时不会输入文字，改键后需重新点击键盘图标。`Ctrl+S` 在快写和工作台保存并复制，`Ctrl+F` 仅在等待「确认模拟输入」时启用。

## 隐私与退出

左助不记录全局按键。快写、草稿、历史和取词截图只在内存中处理。Windows 偏好保存在 `%LOCALAPPDATA%\Luobi\appearance.json`，包括语言、主题、快捷键、常用清单及旧版布局设置。

录音、转写和贴图只在内存中处理，不自动保存或上传。每次转写后退出识别进程。听写偏好存放在 `%LOCALAPPDATA%\Luobi\voice.json`，新安装默认使用同级的 `Lefty Voice` 目录。旧版已配置的 `Zephyr Voice` 目录仍可使用，无需重复下载。主动点击「搜索」会把选中文字或整份草稿交给默认浏览器，在必应搜索。保存和复制都会覆盖系统剪贴板，系统或其他应用可能保留剪贴板历史。右击托盘图标选「退出并清除记录」结束运行。

## English quick start

The Windows workspace uses the default rectangle and resizes to fit your draft and toolbar rows. Drag the lower-right grip to resize or double-click to resume automatic sizing. Click **Language and theme** on the toolbar, press **Ctrl+R** or use the tray menu to change the theme or language. Shape tools and Clay layout are temporarily disabled. Existing layout settings are retained.

This v1.3 release includes the self-contained Windows x64 build. For the [v1.1 release](https://github.com/AlexZander-666/Lefty/releases/tag/v1.1), open ZBW.exe or ZBW.app. Ctrl+S saves without copying in v1.1. Use Ctrl+2 and Enter to copy a note.

**Windows toolbar** — Language and theme, Pin and Translate sit beside the logo. Open **More** (…) for workspace, save, voice settings, tutorial, update, appearance reset and history commands. Open **Capture** for the bottom-right capture and recording toolbar.

**Find files on Windows** — Open **More → Find files** and type part of a filename. Separate terms with spaces to require all of them. Use ↑ ↓ and Enter or double-click to show the selected file in Explorer. Lefty checks the Windows index and local folders, prioritizing common locations. It shows up to 50 matches. Deep, unindexed files can be missed. It never searches file contents or launches a result.

**Uninstall software on Windows** — Open **More → Uninstall software**, select an app and review its uninstaller and paths. Matched folders and registry keys are checked by default. Uncheck items to skip extra cleanup. While waiting, choose **Stop waiting** or close the window to skip cleanup and leave the vendor uninstaller running. After a successful uninstall and registration check, Lefty permanently deletes the checked leftovers without a backup or the Recycle Bin. The vendor uninstaller may remove its own data independently.

**Favorites and Downloads on Windows** — Open **Favorites** to pin and reorder tools, then apply. Unpinning a tool moves it after the pinned icons. Confirm **Remove unused** to disable unselected commands and their shortcuts and uninstall eligible recording components. Removed tools stay off the toolbar until you restore them. Recheck built-in tools to restore them offline. Use **Downloads** for verified NuGet components and voice packs, then return and apply. Select **Shortcuts** to add, replace or remove combinations per action.

**Offline translation on Windows** — Quick Note and the workspace start translating about 450 ms after you stop typing. Choose a target language for mixed text. Copying the translation leaves the draft unchanged. Translation is on by default. Click **Translate** on the workspace toolbar to turn it off or on, even when unpinned. Both Windows editions include about 157 MiB of [model files](docs/licenses/Translation.md). After about 30 seconds of inactivity, Lefty releases the model and reloads it on the next translation.

**Lefty, your write-hand man.** Take notes in English or Chinese, dictate offline and extract text from your screen on Windows and macOS. No account is needed to write locally.

Lefty opens the **workspace** on every launch, including your first. The silver logo appears for about 1.6 seconds. Start typing to skip the animation. Windows skips it when motion is disabled or high contrast is on.

While Lefty is running, reopen the app or left-click its icon in the Windows system tray or macOS menu bar to bring the workspace to the front without replaying the animation. Right-click the icon for the menu.

Choose **Getting started** from the tray menu or **More** in the workspace. The 11-step Windows tour introduces the workspace, then covers voice setup and dictation in steps 4–5, capture and recording in steps 6–7, and uninstall review in step 10. Use ← / → to navigate, **Replay** to repeat a step and Esc to close. The examples never download files, record or uninstall anything.

**Windows capture** · Press **Ctrl+4**, then click a window or drag across an area. **B** hides or shows the original workspace or Quick Note. **H** or **F1** toggles the toolbar. Press **S** before or after selecting for a [scrolling capture](docs/scroll-capture.md). Select **Start**, scroll manually over the document, then select **Add view** after each scroll. Before selecting, press **O** to extract text or **R** to [record](docs/recording.md). Scrolling capture and recording hide the original window automatically. After selecting, press **C** or **Enter** to copy, **P** to pin, **O** to extract text, or **X** to copy recognized text. See the [capture guide](docs/capture-tools.md).

Choose **Check for updates…** in the Windows tray menu or in **More**. For a newer stable release, choose **Download ZIP** and select a folder. Lefty checks the size and SHA-256 of the matching standard or Lite ZIP. Save your drafts before quitting and extracting it to a new folder. Updates are manual. In-app downloads use a signed-in GitHub CLI in its default location. Alternatively, open **GitHub Releases** in your browser. Browser downloads require no sign-in.

Extract the entire ZIP on Windows 11 x64. Open **`Lefty.exe`** for the standard edition or **`Start-Lefty.cmd`** for Lite. The standard ZIP includes its runtime. Lite requires Microsoft's [.NET 8 Desktop Runtime for x64](https://dotnet.microsoft.com/en-us/download/dotnet/8.0). Its launcher can also use a runtime under `%USERPROFILE%\.dotnet` without changing system settings. For macOS 13 or later, see the [Mac guide](mac/README.md).

Lefty uses the same default shortcuts on every Windows PC. If a shortcut is unavailable at launch or when starting simulated typing, the dialog lists the affected keys. Choose **Edit shortcuts** to change them. A conflict with **Confirm typing** prevents typing. Click the keyboard icon again after changing the shortcut. Global shortcuts can override app-specific actions such as switching browser tabs.

1. Open the workspace, press **Ctrl+R** and select **English**, then **Apply**. Use your system keyboard or IME in either interface language.
2. **Ctrl+1** shows only the Quick Note input box. Quick Note and the workspace keep separate drafts. **Ctrl+S** saves the text to recent notes and the system clipboard. Paste with **Ctrl+V**. Quick Note hides after saving. The workspace keeps its draft. **Esc** hides it and keeps unfinished text. Press **Ctrl+2**, scroll or use the arrow keys, then press Enter or click a note to copy it. Paste it where you need it.
3. **Ctrl+3** returns to the workspace. Edit words directly in the draft and press **Ctrl+Z** to undo. Use **Ctrl+S** to save and copy, then **Ctrl+V** to paste in another app.
4. Choose **Shortcuts** in the tray menu to change global hotkeys that conflict with other apps. Click the **Simulate typing** keyboard icon in the title bar, choose a permitted text field and press **Ctrl+F** within 30 seconds. The **Confirm typing** shortcut works only in the target field while confirmation is pending. Check the result.

5. **Ctrl+W** or the microphone opens offline dictation. Download a model and the engine once, then select Apply. Press the shortcut again to start, repeat to transcribe, or press Esc to cancel. Clips are limited to one minute. Only the draft changes. Use Ctrl+Z to undo. Use the browser links to download and import Qwen for Chinese or Nano Q8 for English. Dual mode uses Nano Q8 for English and Qwen for Chinese or Auto.

On Windows, dictation follows the system input by default. The recording bar shows its name. A moving meter can indicate noise from a virtual input. To choose a microphone for Lefty only, open **More → Voice settings → Microphone** and select **Apply**. If that microphone is disconnected, choose another one before recording.

All features are free. Lefty keeps up to 50 recent notes in memory. **Quitting clears all drafts and notes.** Save important text elsewhere. Preferences, shape data and optional voice packs persist. Copy updates the clipboard. Search sends the selection or draft to Bing.

## 从源码构建

在 Windows 交互桌面安装 .NET 8 SDK、中文 OCR 组件、Visual Studio 2022 Build Tools 的 MSVC x64 工具和带 C++/WinRT 的 Windows SDK（本机使用 10.0.26100.0）。只有源码构建需要 C++ 工具，解压用户无需安装。首次恢复依赖和下载模型需要网络。测试和打包脚本自动检查[翻译模型](docs/licenses/Translation.md)，可离线复用已校验的模型。从仓库根目录依次运行以下脚本。测试会临时激活专用窗口，运行期间请避免切换焦点。

```powershell
.\scripts\test.ps1
.\scripts\package.ps1
.\scripts\package-lite.ps1
```

打包脚本先解压 ZIP，逐文件核对 SHA-256 并运行自测，再备份同名旧产物，将新目录、ZIP 和校验值放入 `dist/`。也可在解压目录执行 `.\Lefty.exe --self-test | Write-Output`。详见[验证记录](docs/verification.md)。

## 致谢与许可

感谢 Marcin Szeniak 和 [Bulk Crap Uninstaller](https://github.com/BCUninstaller/Bulk-Crap-Uninstaller) 的贡献者，以及 [Lertaro](https://github.com/Lertaro/Lertaro) 和 [CrispASR](https://github.com/CrispStrobe/CrispASR) 的原作者与维护者。左助的卸载工具和文件名搜索复用了前两个项目的部分代码，离线听写则由 CrispASR 提供支持。

Windows 使用 WPF、WinMM 录音和系统 OCR。取词首字母筛选使用 [ToolGood.Words.Pinyin](https://github.com/toolgood/ToolGood.Words.Pinyin) 3.1.0.4，模拟输入使用 [GregsStack.InputSimulatorStandard](https://github.com/GregsStack/InputSimulatorStandard) 1.3.5。两端均可按需安装[离线语音组件](docs/licenses/Voice.md)。参见[第三方许可与声明](docs/licenses/)和 [Windows SDK 许可](https://aka.ms/WinSDKLicenseURL)。
