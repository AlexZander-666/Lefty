# 左助 · Léfty 1.3.3

**个人非商业使用免费。公司使用（含内部办公）或任何商业用途（含个人接单）均须事先取得付费授权。** [许可全文](LICENSE.md) · [申请授权](https://github.com/AlexZander-666/Lefty/issues/new)

Free for personal, noncommercial use. Company use and all commercial use require a paid license in advance. [License](LICENSE.md) · [Request a license](https://github.com/AlexZander-666/Lefty/issues/new)

**[Windows 完整版](https://github.com/AlexZander-666/Lefty/releases/download/v1.3.3/Lefty-v1.3.3-win-x64.zip)　·　[Windows 精简版](https://github.com/AlexZander-666/Lefty/releases/download/v1.3.3/Lefty-v1.3.3-win-x64-lite.zip)　·　[macOS 通用版](https://github.com/AlexZander-666/Lefty/releases/download/v1.3.2/Lefty-v1.3.2-macos-universal.zip)　·　[官网](https://alexzander-666.github.io/Lefty/)　·　[发布说明与 SHA-256](https://github.com/AlexZander-666/Lefty/releases/tag/v1.3.3)**

Windows 11 x64 主版本已切换至 C# / WPF。完整版解压即用，包含离线翻译。精简版需要 .NET 8 桌面运行时，不含翻译。两版都支持托盘自动恢复、镜像下载听写模型和长截图原图编辑。

**从 C++ 版切换**　请手动下载上方任一 Windows 包。先将重要草稿另存，退出旧版，备份旧目录。完整解压新版，保留包内文件结构。请勿混用旧版 DLL 或独立翻译组件。历史原生版保留在 [native-v0.3.0](https://github.com/AlexZander-666/Lefty/releases/tag/native-v0.3.0)。

左助是 Windows 和 macOS 上的中英文快写助手，支持离线听写和屏幕取词。本地写作无需账号。英文显示字标为 **Léfty**，仓库名、安装包和启动文件名仍用 `Lefty`。本文的快捷键和功能说明以 Windows 为准，macOS 见 [Mac 指南](mac/README.md)。

**打开左助就能在工作台写作。** 想临时记一笔，按 `Ctrl+1` 切到快写，`Ctrl+S` 保存并复制，`Ctrl+V` 粘贴，`Ctrl+2` 找回。按 `Ctrl+3` 回到工作台继续原来的草稿。

[English quick start](#english-quick-start) · [macOS 指南](mac/README.md) · [验证记录](docs/verification.md)

## 选择安装包

下表列出当前源码的构建产物。下载旧版时，请按压缩包内的说明启动。

| 系统 | 压缩包 | 使用条件 |
| --- | --- | --- |
| Windows 11 x64 完整版 | `Lefty-v1.3.3-win-x64.zip` | 自带 .NET 8 桌面运行时和离线中英互译模型，动画教程 13 步 |
| Windows 11 x64 精简版 | `Lefty-v1.3.3-win-x64-lite.zip` | 需安装微软 [.NET 8 Desktop Runtime x64](https://dotnet.microsoft.com/en-us/download/dotnet/8.0)，不含翻译功能，动画教程 12 步 |
| macOS 13+ | `Lefty-v1.3.2-macos-universal.zip` | 支持 Apple 芯片和 Intel Mac。解压后打开 `Lefty.app`，操作与限制见 [Mac 指南](mac/README.md) |

需要离线互译或想解压即用，选完整版。如果已有运行时、只用写作、听写、截图等功能，可选精简版。**精简版没有翻译入口、翻译模型和推理库，其余功能与完整版相同。** 两版的听写模型均按需下载或导入。

完整解压并保留同目录文件。**完整版双击 `Lefty.exe`，精简版双击 `Start-Lefty.cmd`。** 启动脚本也可识别 `%USERPROFILE%\.dotnet` 下的 .NET 8 桌面运行时，只对本次启动生效。已在系统中安装对应运行时的用户也可直接打开精简版的 `Lefty.exe`。

## 检查更新

右击 Windows 托盘图标选择「有新活吗」，或从工作台「还有呢」选择「有新活吗」。发现新版后，点「下载 ZIP」直接保存到 Windows 的「下载」文件夹，无需选目录或打开网页。左助自动匹配当前完整版或精简版，核对文件大小和 SHA-256，不覆盖同名文件。点「打开文件夹」找到更新包。**点「程序目录」定位旧版。另存重要草稿并退出，将旧目录改名备份，再将新版目录放回原路径，沿用原文件夹名。** 左助不会自动安装。Mac 用户见 [Mac 指南](mac/README.md#检查更新)。

仅在手动检查或下载更新时联网。左助从 GitHub 最近 50 条[发行记录](https://github.com/AlexZander-666/Lefty/releases)中选择与当前 Windows 版型匹配的最高正式版本，无需登录。私有仓库等需要授权时，可回退到本机已登录且有访问权限的 [GitHub CLI](https://cli.github.com/)（`gh`）。检查更新不会上传草稿、截图或录音。

## 第一次使用

首次启动和完全退出后再启动，左助都会打开**工作台**。Windows 应用图标、托盘图标和启动动画都使用同一只像素小闪电。它有两只黑眼睛，没有嘴巴。启动时，小闪电会在鼠标所在屏幕中央轻跳、眨眼，再淡出，整个动画约 1.6 秒。直接打字可跳过。Windows 关闭动画或启用高对比度时直接显示工作台。

左助运行时，再次打开应用或左击图标（Windows 系统托盘、macOS 菜单栏），都会将工作台带到前台，不重播启动动画。右击图标可打开功能菜单。

**Windows 右下角找不到左助？** 重新运行 `Lefty.exe`，右击工作台左上角标志，点「恢复托盘图标」。这里也可以「退出并清除记录」。资源管理器重建任务栏时，左助会自动重试注册。换目录解压便携包后，Windows 可能把新版图标放进折叠区。点时钟旁的「∧」，将左助图标拖到时钟旁即可常显。左助不会更改 Windows 的常显偏好。

**动画教程只在你主动打开时显示。** 右击托盘图标选择「动画教程」，或在工作台点「还有呢」→「动画教程」。点「目录」跳到任意步骤，用 ← / → 翻页，点「重播动画」重看当前步骤。按 Esc 退出目录，再按一次关闭教程。教程内切换语言只影响演示。

Windows 完整版教程共 13 步，精简版跳过第 10 步的离线翻译，共 12 步。两版第 2 步都演示首页和菜单之间的双向拖拽，第 5–6 步介绍语音模型与听写，第 7–9 步分别演示截图标注和保存、滚动长截图、区域录屏。随后是模拟输入确认、卸载前核对清理范围和外观设置。所有画面均为示例，教程不会改动草稿、下载模型、录音录屏或卸载软件。

## Windows 功能名对照

完整版有 30 个可配置功能，精简版有 29 个。每项各有一个默认快捷键，组合互不重复。在工作台或快写中按 `Ctrl+Shift+Q` 打开「一键搞定」，点当前按键可替换，点 × 可清除，最后点「应用」。在「好喜欢」或「一键搞定」中可按新名、原名、生效范围或快捷键搜索。拖动标签上方或两侧的空白处可移动整个窗口。

Full has 30 commands and Lite has 29. Each has a unique default shortcut. Open **Hotkeys** with `Ctrl+Shift+Q` in the workspace or Quick Note. Select a shortcut to replace it or click × to clear it, then choose **Apply**. The tables below show the defaults. Your saved bindings may differ.

### 全局 · Global

左助运行时，即使正在使用其他应用，也能按这六个组合键。未能注册时，请从托盘菜单打开「一键搞定」改键。

These six shortcuts work in other apps while Lefty is running. If a shortcut is unavailable, open **Hotkeys** from the tray menu to change it.

| 默认按键 · Shortcut | 中文入口 · English label | 用途 · Action |
| --- | --- | --- |
| `Ctrl+1` | 说写就写 · Jot It Down | 打开快写 · Open Quick Note |
| `Ctrl+2` | 最近 · Memory Lane | 打开最近记录 · Open recent notes |
| `Ctrl+3` | 闪现 · Peekaboo | 显示或收起工作台 · Toggle the workspace |
| `Ctrl+4` | 截个der · Snap It | 定格桌面并截图 · Freeze the desktop for capture |
| `Ctrl+Shift+3` | 开录 · Roll Camera | 框选录屏区域 · Select a region for video or animation |
| `Ctrl+Shift+4` | 一截到底 · The Long Shot | 框选长截图区域 · Select a scrolling capture region |

### 工作台与快写 · Workspace and Quick Note

| 默认按键 · Shortcut | 中文入口 · English label | 用途 · Action |
| --- | --- | --- |
| `Ctrl+S` | 保存 · Save | 保存并复制 · Save and copy |
| `Ctrl+W` | 听我说 · Talk to Type | 开始或结束听写 · Start or stop dictation |
| `Ctrl+Shift+W` | 语音设置 · Voice Settings | 麦克风和语音包 · Microphone and speech packs |
| `Ctrl+Q` | 啥意思 · What’s That Mean? | 中英互译，仅完整版 · Toggle translation in Full only |
| `Ctrl+Shift+D` | 不让粘贴？ · Type for Me | 准备模拟输入，等待确认 · Prepare to type and wait for confirmation |
| `Ctrl+G` | 找个东西 · Where’s My File? | 按文件名查找 · Find files by name |
| `Ctrl+Shift+F` | 搜它 · Look It Up | 将选中文字或草稿交给必应搜索 · Search Bing for the selection or draft |
| `Ctrl+Shift+B` | 拍点啥 · Screen Grabs | 打开截图与录屏工具 · Open capture tools |
| `Ctrl+T` | 钉住 · Pin It | 切换窗口置顶 · Toggle always on top |
| `Ctrl+R` | 皮肤 · Make It Mine | 语言与主题 · Language and theme |
| `Ctrl+Shift+R` | 打回原形 · Back to Basics | 恢复默认外观 · Reset appearance |
| `Ctrl+B` | 好喜欢 · My Faves | 功能与星标 · Features and favorites |
| `Ctrl+Shift+Q` | 一键搞定 · Hotkeys | 设置快捷键 · Edit shortcuts |
| `Ctrl+Shift+E` | 还有呢 · More Goodies | 打开更多菜单 · Open the More menu |
| `Ctrl+Shift+1` | 动画教程 · Animated Tour | 打开新手教程 · Open the tutorial |
| `Ctrl+Shift+5` | 有新活吗 · What’s New? | 检查更新 · Check for updates |
| `Ctrl+Shift+G` | 滚 · Good Riddance | 打开卸载软件列表 · Open the app list for uninstall review |

### 特定界面 · Context-specific shortcuts

| 默认按键 · Shortcut | 中文入口 · English label | 生效范围与用途 · Scope and action |
| --- | --- | --- |
| `Ctrl+Shift+A` | Lefty | 工作台中显示或设置打字人物 · Show or customize the character from the workspace |
| `Ctrl+D` | 复制所选 · Copy Selected | 最近记录中复制选中项 · Copy the selected recent note |
| `Ctrl+Shift+2` | 清空最近 · Clear Recent | 最近记录中打开清空确认 · Ask to clear recent notes |
| `Ctrl+Shift+T` | 贴这儿 · Stick It Here | 截图结果中置顶图片 · Pin the image from capture results |
| `Ctrl+Shift+C` | 抄张图 · Copy Pic | 截图结果中复制图片 · Copy the image from capture results |
| `Ctrl+Shift+S` | 全抄走 · Grab All Text | 截图结果中复制识别全文 · Copy all recognized text from capture results |
| `Ctrl+F` | 真敲了啊 · Go for It | 仅在等待模拟输入确认时使用 · Confirm only while Type for Me is waiting |

截图浮层里的 `O`（薅文字 · Grab Text）等单字母操作键仅在框选时生效。详见[截图工具](docs/capture-tools.md)。

Single-letter controls such as `O` for **Grab Text** apply only in the capture overlay. See the [capture guide](docs/capture-tools.md).

## 快写与最近记录

1. 按 **Ctrl+1** 打开「说写就写」，收起工作台或最近记录，只显示快写输入框。回车换行，**Esc** 收起，重新打开可以续写。毛玻璃效果随 Windows 版本和透明度设置而变化。
2. 按 **Ctrl+S** 将原文存到最近记录并放入系统剪贴板。在目标处按 **Ctrl+V** 粘贴。快写保存后清空并收起，工作台保存后保留原稿。剪贴板忙时保留原稿，稍后再试。每条最多 32,767 个 UTF-16 单元。
3. 按 **Ctrl+2** 打开「最近」，用滚轮或 ↑ ↓ 选择，用 Page Up / Page Down 翻页，Home / End 跳到首尾。按 `Ctrl+D`、回车或单击记录即可复制全文并收起。到目标位置自行粘贴。按 `Ctrl+Shift+2` 或点「清空最近」后，再点「确认清空」才会删除记录。

最近记录保留最新 50 条，超出时移除最早的一条。**退出会清除所有快写、最近记录和工作台草稿。** 重要文字请先另存。快写和工作台各有一份草稿，切换时不会互相覆盖。要在工作台继续编辑快写，可从最近记录复制，再到工作台粘贴。

在快写框中按 **Ctrl+R** 可打开「皮肤」更改语言和主题。也可按 `Ctrl+G` 查找文件、`Ctrl+Shift+F` 搜索、`Ctrl+T` 切换置顶、`Ctrl+Shift+D` 启动模拟输入。搜索优先使用选中文字。启动模拟输入后仍须点选目标框并单独确认。最近记录和截图结果中的专用操作仅在对应界面生效。

## 中英互译（Windows 完整版）

工作台和快写默认开启本机互译。停输约 450 毫秒后开始翻译，中英混排默认译为英文，原有英文和链接保持不变。可切换为中文，继续编辑同一段混合文本时会保留手动选择。复制译文不会覆盖原稿。按 `Ctrl+Q` 或点工作台首页的「啥意思」图标可关闭或重新开启，取消固定后仍可在首页切换。

完整版自带[离线翻译模型](docs/licenses/Translation.md)，翻译无需联网。停止翻译约 30 秒后会释放模型，下次翻译时重新载入。人名、术语和数字请对照原文核实。精简版不提供「啥意思」或对应快捷键，仍可使用中英文界面和系统输入法。

## 离线听写

1. 在快写或工作台点「听我说」（麦克风图标），或按 **Ctrl+W**。缺少组件或语音包时，左助先提示下载或打开「语音设置」，此时不会录音。
2. 选择语言和模型，点「下载」。模型优先用 HF Mirror，引擎优先用 GH-Proxy。下载失败会尝试 Hugging Face 或 GitHub 官方源。左助只获取缺少的文件，沿用已有目录或默认目录。校验完成后点「应用」。可暂停、继续或取消下载，也可点「导入」使用[指定版本](docs/licenses/Voice.md)的原始引擎 ZIP 和模型 GGUF。
3. 再点麦克风开始录音，再点一次结束。每段最多 60 秒。按 Esc、切换窗口或收起可取消。未能录音时请检查 Windows 的麦克风权限和输入设备。
4. 语音转文字只在本机进行。转写插入原草稿，替换选区，**Ctrl+Z** 可一次撤销。转写期间移位或改稿会先显示预览。

在「语音设置」中可逐项管理引擎和模型。双模型模式下，英文用 Nano Q8，自动和中文用 Qwen。下载和校验都在应用内完成。

**Windows 麦克风**　默认跟随系统。录音条会显示输入设备名称，波形只表示收到的信号强度。若设备是远程桌面或混音软件提供的虚拟输入，即使你没有说话也可能看到波动。请核对该输入是否传入了人声。可在「还有呢 → 语音设置 → 麦克风」单独指定本机麦克风或耳机，再点「应用」。这不会更改 Windows 默认设备。指定设备断开时，左助会提示重新选择。

## 工作台

按 **Ctrl+3** 返回工作台，或左击系统托盘图标。按住左上角的 **Léfty** 标志拖动，可移动整个工作台。草稿框使用系统输入法，点麦克风可开始听写。在 Windows 首页工具栏可以直接置顶、搜索或更改外观。

工作台使用默认矩形，随正文和工具栏行数自动调整大小。拖动右下角的斜线、各边或四角可手动调整，双击斜线恢复自动。手动尺寸仅保留在本次运行中。达到可用空间上限后，正文可独立滚动。

按 `Ctrl+Shift+D`、点「不让粘贴？」或「真敲了啊」都可以准备模拟输入。请先在外部应用选好允许自动输入的普通文本框，再按确认键（默认 `Ctrl+F`）。点击图标本身不会输入文字。编辑草稿时可使用系统的剪切、复制和粘贴。如需改词，请选中文字后重新输入，按 `Ctrl+Z` 可撤销。

| 操作 | 默认按键 | 用法 |
| --- | --- | --- |
| 离线听写 | `Ctrl+W` | 开始录音，再按转写，Esc 取消 |
| 截图 | `Ctrl+4` | 单击窗口或拖动框选。拖动框内移动选区，拖动边或角调整大小。按 O 取词，在工作台涂抹选中文字后复制或插入 |

- **[截图和贴图](docs/capture-tools.md)**　按 `Ctrl+4` 立即定格桌面，再单击窗口或拖动框选。框选前按 `B` 隐藏或显示工作台或快写，并重新定格。按 `H` 或 `F1` 切换工具栏。可选「抄张图」（`C`）复制截图、「贴这儿」（`P`）置顶、「薅文字」（`O`）取词或「全抄走」（`X`）复制识别全文。退格重选，Esc 取消。贴图可拖动、滚轮缩放、双击切换缩略，最多保留 5 张。
- **截图标注和保存**　框选后，青色选框旁的深色工具栏可直接画矩形、箭头或笔迹。按 `T` 点选位置写字，回车放置。按 `M` 拖出马赛克，敏感内容请用实色遮挡。`Ctrl+Z` 撤销，`Ctrl+Y` 重做。点下载图标或按 `Ctrl+S` 将合成图保存为本地 PNG。
- **[长截图](docs/scroll-capture.md)**　按 `Ctrl+Shift+4`，或在普通截图尚未标注时按 `S`。框选正文，右侧给预览留些空间。首屏出现后，在选区内向下滚轮，右侧蓝框显示已接长图，浅绿框标出最新一屏。保持约三分之一重叠，取图中断会自动重试。按 `Enter` 或双击预览完成，按 `Esc` 或右击预览取消。完成后直接在长图上标注，滚轮浏览，Ctrl+滚轮缩放。按 Ctrl+S 保存完整 PNG，Ctrl+C 复制成图。只有点「取词到工作台」才把图片送入工作台。
- **[区域录屏](docs/recording.md)**　按 `Ctrl+Shift+3` 选择录屏区域，拖动边角调整后按 Enter 确认，或在普通截图中点「开录」或按 `R`。点「开始录制」，倒计时 3 秒后开始。点「停止并保存」，文件保存在系统「视频」文件夹下的 `Lefty` 目录。默认录制无声 MP4（H.264，24 帧/秒），使用 Windows 自带编码器，无需 FFmpeg。长截图和录屏都会隐藏原窗口，采集选区内的实时画面。
- **把文字带到其他应用**　按 `Ctrl+S` 保存并复制，再到目标位置按 `Ctrl+V`。也可选择「不让粘贴？」，点选允许模拟输入的文本框后按 `Ctrl+F` 确认。多行草稿请使用支持换行的 Windows 标准编辑框。
- **涂抹取词**　按 `O` 后，识别结果在工作台的独立面板中显示。按住左键划过文字块即可连选，松开后可再选另一段。点已选文字块取消选择。核对后点「复制」或「插入」。点放大镜可按原文、英文片段或拼音首字母筛选。取词需要对应的 Windows OCR 语言组件，详见[取词说明](docs/capture-tools.md#贴图和取词)。

## 打字动画人物（Windows）

完整版和精简版都默认显示 Lefty。这只黑白灰的像素小闪电有两只黑眼睛、一双短脚，脸上没有嘴巴。它会看向鼠标指针，只有在工作台草稿框或快写框中按键时才会随你打字。左助不记录全局按键。隐藏后，右击工作台左上角的 **Léfty** 标志或托盘图标，选择「Lefty」即可重新显示。

用鼠标左键轻点 Lefty，或将指针停在它头上约 0.6 秒，它就会冒出一颗小爱心。轻点不会抢走编辑框的焦点，可以接着打字。想再摸一次，把指针移开后再停到它头上。

右击 Lefty，打开「来个活儿」，可立即点播 **18 种内置动作**。

- 选「小短腿开转」，看它跑出去再折返，两只脚各自转成一个小旋涡。选「滑一圈」，它会踩着滑板出发。选「空中翻个跟头」，它会扑翅飞起、翻身再飞回来。
- 想看原地动作，可以点「原地翻跟头」「倒栽葱」「躲进纸箱」或「打个喷嚏」。点「没电了」，它会倒下、充电，再弹起来。
- 它还会连蹦三下、打盹、喝饮料、偷看、涂鸦、看书、抖出电花、伸懒腰、玩雪或看表。

关闭「桌面跑跳和飞行」可以让 Lefty 空闲时留在原地，继续做原地动作。关闭「闲时小动作」可暂停所有自动表演，手动点播仍可用。打字或轻点会打断动作。「偶尔冒泡」可单独开关。使用导入头像时，先在右键菜单切回「Lefty」再点播。系统关闭动画或启用高对比度时，点播不可用。

**左助今日按键**　在人物右键菜单查看，点击这一行可暂停或恢复统计。默认统计工作台草稿框和快写输入框收到的按键次数，按住不放产生的自动重复不计。单独隐藏人物仍会计数。在「好喜欢」移除这项功能会同时停用统计。仅在本机 `%LOCALAPPDATA%\Luobi\daily-keys.json` 保存当天日期、总数和开关，重启保留，按本地日期换日归零。不保存按键名称、输入顺序或文本，不统计其他软件。

按住左键拖动 Lefty 可移位，滚轮可缩放。右击选择「换装」，可选「原样」、圣诞帽、新春帽、围巾、侦探帽、学士帽、睡帽、皇冠或耳机。日常装扮保持黑白灰，圣诞帽和新春帽带有少量节日色彩。右键菜单还可调整配色或隐藏人物。

**获取新服饰和动作**　右击 Lefty 选择「有新花样吗」，手动检查 GitHub 最新正式版中的 `Lefty-looks-v1.json` 附件。若有新版外观包，左助会下载并校验 SHA-256，安装后可直接在「换装」和「来个活儿」中选用，无需升级主程序。外观包只含数据，检查或更新失败时保留旧包。**目前尚未发布外观包**，内置服饰和动作可离线使用。详见[外观包说明](docs/lefty-pack.md)。

把本地 PNG 或 JPG（最大 16 MB）拖到人物上，或右击选择「导入人物头像…」。左助居中裁成正方形，保留 PNG 透明区域，在本机保存 256 × 256 像素的副本。右击选择「移除本地头像」只删除副本，原图不变。详见 [KuroCat 动画算法与许可](docs/licenses/KuroCat.md)。

## 查找文件（Windows）

默认在工作台上栏点击 **找个东西**。输入文件名的一部分。空格分隔的词需要同时出现，例如 `年报 2026 pdf`。按 ↑ ↓ 选择，回车或双击在资源管理器中选中文件。Esc 关闭。不会运行文件或搜索文件内容。

左助并行查询 Windows 索引和本机目录，优先检查桌面、下载、文档等常用位置。最多显示 50 个匹配项。即时遍历有时间和数量限制，未入索引的深层文件可能遗漏。关闭窗口后停止查找，不保存搜索记录。详见 [Lertaro 来源及范围](docs/licenses/Lertaro.md)。

## 卸载软件（Windows）

默认在工作台底栏点击 **滚**（带叉的显示器图标），也可从托盘右键菜单进入。打开列表不会卸载软件。选中一个已注册的桌面软件，点「卸载…」核对软件名称、卸载程序和路径。**匹配的专属文件夹和注册表项默认勾选，清理时永久删除，不经过回收站，也不备份。** 可取消勾选需要保留的项目。点「确认卸载」后，按软件自己的卸载程序提示操作。

**先核对卸载页。** 部分厂商的 NSIS 卸载程序在选择语言时仍会显示「安装向导」。确认软件名称，进入下一页后只有明确提供「卸载」才继续。如果只有安装或修复，请取消并跳过清理。左助会拦截识别出的安装、修复和静默命令。

等待期间可点「停止等待」或关闭窗口。左助将跳过清理，已经启动的卸载程序会继续运行。卸载器成功退出并且原安装记录消失后，左助才复核并清理勾选项。取消、失败、需重启或仍有安装记录时跳过清理。共享位置、归属不明或无权删除的项目会保留。卸载器自身仍可能删除其管理的文件和设置。适用范围和来源见 [BCU 核心代码说明](docs/licenses/BCU.md)。

结果页分开显示**卸载结果**和**残留清理**，区分卸载程序、辅助进程和 Windows 的返回码。若返回异常且安装记录已消失，可从结果页打开 Windows 已安装的应用进行核对，左助会跳过清理。即使软件已卸载，仍可能有部分文件夹或注册表项未清理。请查看清理数量和未完成项目。

## 功能与布局（Windows）

工作台标志右侧默认依次是「找个东西」「皮肤」「钉住」，完整版还显示「啥意思」。右上角固定「赏你了」「还有呢」（…）和「收起」（−）。按 `Ctrl+3` 切换工作台显隐，按 `Ctrl+S` 保存并复制。

**赏你了**　点右上角的心形图标，打开窗口就会显示「谢啦，祝你天天开心哦！」。这句问候与付款无关。免费版与 Pro 预览均可打开。点支付宝或微信支付，或用 ← / → 切换原图，按 Esc 关闭。图片随应用提供，打开时不联网、不发起支付，也不会改变功能权限。

**增减和移动图标**　上下两栏均不限图标数量，放不下时自动换行。可拖动工具只在首页或「还有呢」显示一处。打开「还有呢」，按住「真敲了啊」拖到顶栏或底栏即可放到首页，拖回「…」即可收起。拖动不会启动模拟输入。「复制所选」只在最近记录中使用。「找个东西」和「滚」默认都在首页，将图标拖到「…」后才会出现在菜单中。把菜单项拖回任一栏，它就会从菜单里移出。移动不影响快捷键或托盘菜单。拖到草稿框内松开时，图标会吸附到较近的上栏或下栏，避免遮挡文字。按 Esc 或在窗口外松开可取消拖动。位置保存在本机。

**恢复布局**　左上角的 **Léfty** 标志固定在工作台上，不能收进「还有呢」。右击标志，选择「恢复图标布局」可重置位置并保留星标和快捷键，选择「Lefty」可设置人物和头像。

1. 在工作台或托盘菜单打开「好喜欢」或「一键搞定」。两页默认隐藏多选框，长按一行约半秒即可多选，拖动选中项一起排序，按 Esc 退出多选。「好喜欢」页用细线分隔「常用」和「不常用」。点击星标可切换分组，也可将选中项拖过细线批量换组。关联项会同步更新。调整后点「应用」。
2. 点「移除不常用」并确认后，未加星标的功能和对应快捷键会停用。管理、恢复、基本输入和退出入口仍可用。不会清空当前草稿或记录。
3. 需要恢复时，在「好喜欢」页重新加星并应用，或点「恢复全部功能」。移除录屏会尝试卸载专用的 NAudio.Wasapi，保留听写共用的 NAudio.Core。语音包由「语音设置」单独管理。
4. 只有在使用某项功能且缺少组件时，左助才会提示下载。点「下载」直接获取并校验文件，取消则不启动本次操作。无声 MP4 可直接录制。录制声音或动图时会自动检测 FFmpeg，缺少时可直接下载 Gyan 9.1。详见[录屏说明](docs/recording.md)。
5. 有些命令只在快写、最近记录或截图结果中生效。快写和历史导航图标会进入对应窗口。模拟输入仍须先选择目标并按确认键。

## 外观、模拟输入与快捷键

个人非商业用途可免费使用全部功能。Windows 工作台采用圆角面板和线条图标，左上角保留 **Léfty** 字标。点工作台首页的「皮肤」图标、按 **Ctrl+R**，或从托盘选择「皮肤」。选择中文或 English、明亮 / 暗黑 / 米白主题，核对预览后点「应用」。界面语言与输入方式独立。

**查看当前快捷键**　在「一键搞定」中修改后点「应用」，首页、「还有呢」菜单、「好喜欢」页、托盘和快写的提示立即更新。每个功能只显示当前绑定的一个组合键。空间不足时，标题栏优先保留图标，悬停仍能查看。清空绑定后按键提示消失。截图浮层内的单字母是选区操作键，和打开截图的全局快捷键分开显示。

- **窗口外观**　当前 Windows 版只使用默认矩形。外形选择、手绘、导入素描、橡皮泥布局和「捏一捏」暂时停用，旧版轮廓与布局设置仍保留。
- **模拟手动输入**　在工作台或快写按 `Ctrl+Shift+D`，或在工作台点「不让粘贴？」或「真敲了啊」。30 秒内点选允许自动输入的文本框，核对目标后按 `Ctrl+F` 确认。单行草稿仍逐字输入。切换焦点、点「停止」或按 `Ctrl+3` 可中断。已输入的部分会保留，请核对结果。
- **保留换行和空行**　多行草稿可输入到能核实的 Windows 标准多行 `Edit` 或 `RichEdit` 控件。左助将 CRLF、LF、CR、U+2028 和 U+2029 识别为换行，保留连续空行，过程中不代按回车、不改剪贴板。单行框不会接收多行草稿。密码框、只读框和无法核实的目标均拒绝输入。网页和自定义编辑器可能不支持。
- **输入限制**　模拟输入的草稿最多 4,096 个 UTF-16 代码单元，不能包含制表符或换行以外的控制字符。普通的 `Ctrl+S` 仍会保存并复制草稿。
- **自定义按键**　右击托盘图标选「一键搞定」。按名称或按键搜索，点当前组合键即可替换，点 × 清除。每个功能最多绑定一个快捷键。升级时保留原先排在第一位的组合键。可使用 Ctrl 或 Alt 加字母、数字、小键盘数字或 F1–F24（F12 除外），可叠加 Shift。保留系统编辑常用键。全局及同一窗口内的绑定不能冲突。修改或恢复默认后点「应用」。
- **快捷键冲突**　`Ctrl+1` 至 `Ctrl+4`、`Ctrl+Shift+3` 和 `Ctrl+Shift+4` 是全局键，可能影响浏览器切换标签等操作。启动或开始模拟输入时，如果注册失败，弹窗会列出冲突键。点「修改快捷键」即可换键。确认键冲突时不会输入文字，改键后需重新点击键盘图标。`Ctrl+S` 在快写和工作台保存并复制，`Ctrl+F` 仅在等待「真敲了啊」时启用。

## 隐私与退出

左助不记录全局按键。快写、草稿、历史和取词截图在内存中处理。明确选择保存 PNG 后，图片才会写入你指定的位置。Windows 偏好保存在 `%LOCALAPPDATA%\Luobi\appearance.json`，包括语言、主题、快捷键、常用清单及旧版布局设置。

录音、转写和贴图只在内存中处理，不自动保存或上传。每次转写后退出识别进程。听写偏好存放在 `%LOCALAPPDATA%\Luobi\voice.json`，新安装默认使用同级的 `Lefty Voice` 目录。旧版已配置的 `Zephyr Voice` 目录仍可使用，无需重复下载。使用「搜它」（`Ctrl+Shift+F`）会把选中文字或整份草稿交给默认浏览器，在必应搜索。保存笔记和复制都会覆盖系统剪贴板，系统或其他应用可能保留剪贴板历史。右击托盘图标选「退出并清除记录」结束运行。

## English quick start

**Léfty** is the English wordmark for 左助. The repository, download packages and executable filenames still use `Lefty`.

See the [Windows shortcuts by scope](#windows-功能名对照). In **My Faves** or **Hotkeys**, search by the current name, original name, scope or shortcut. Drag the blank space above or beside the tabs to move the window. Each command can have one shortcut or none. Click the key to replace it or × to clear it. Upgrading keeps the first shortcut.

The Windows workspace uses rounded panels and line icons and keeps the **Léfty** wordmark. The rectangular workspace resizes to fit your draft and toolbar rows. Drag the lower-right grip to resize or double-click to resume automatic sizing. Click **Make It Mine** on the toolbar, press **Ctrl+R** or use the tray menu to switch between **Light**, **Dark** and **Ivory** or change the language. Shape tools and Clay layout are temporarily disabled. Existing layout settings are retained.

Windows v1.3.3 uses C# and WPF. Full includes offline translation and the .NET 8 Desktop Runtime. Lite requires the x64 Desktop Runtime and omits translation. When switching from Native, save your drafts elsewhere, quit, back up the old folder and extract the new package separately. Keep all files from the same edition together.

**Windows toolbars** — Drag the fixed **Léfty** logo at the top left to move the workspace. **Tip**, **More Goodies** (…) and **Hide** (−) stay at the top right. Click the heart to open **Tip**. “Thanks! Have a lovely day!” appears on opening, independently of payment. Use ← / → to switch between the original Alipay and WeChat Pay images, or Esc to close. The panel works offline and never initiates a payment. **Go for It** starts the same preparation as **Type for Me**. Choose a text field in another app, then confirm with Ctrl+F by default. Both toolbars wrap to fit any number of icons. Movable tools appear in one location at a time. **Where’s My File?** and **Good Riddance** start on the workspace. Drag an icon onto **More Goodies** to move it into the menu. Drag it back to either toolbar to remove it from the menu. **Go for It** moves both ways without starting a typing session. **Copy Selected** is available only in recent notes. Shortcuts and tray commands stay unchanged. A tool dropped inside the draft snaps to the nearer toolbar. Press Esc or release outside the window to cancel.

The logo cannot be moved into **More Goodies**. Right-click it and choose **Reset icon layout** to restore the layout while keeping starred tools and shortcuts, or **Lefty** to customize your character and portrait.

**Lefty on Windows** is a pixel-art lightning bolt in black, white and gray. It has two black eyes, two short feet and no mouth. Both editions show Lefty by default. Right-click the workspace logo or tray icon and choose **Lefty** to bring it back. Lefty follows the pointer with a glance and responds to typing only in the workspace draft or Quick Note. Lefty does not log global keystrokes.

Right-click Lefty and choose **Do a trick** to play any of **18 built-in actions**.

- In **Whirlwind dash**, each foot spins into a little whirl as Lefty races out and back. **Skate break** sends Lefty out on a skateboard. In **Loop the loop**, Lefty flaps up, turns a somersault and flies home.
- Try **Flip in place**, **Head over heels**, **Box hideout** or **Achoo**. In **Low battery**, Lefty falls over, recharges and springs back up.
- Lefty can also bounce three times, nap, sip a drink, peek, doodle, read, spark, stretch, play in the snow or check the time.

Turn off **Roam the desktop** to keep automatic gestures in place. Turn off **Idle gestures** to pause all automatic actions. You can still request a trick. Typing or a tap interrupts the action. If you use a portrait, switch back to **Lefty** first. The trick menu is disabled when Windows animations are off or high contrast is on.

The same menu lets you toggle **Occasional chat** and check **Lefty keys today**. Click the count to pause or resume. Only non-repeating key presses in the workspace draft and Quick Note are counted, even if the character is hidden. The local date, total and switch survive restarts. The count resets each day.

Click Lefty or hover over its head for about 0.6 seconds to see a little heart. A quick click keeps focus in the editor so you can keep typing. To pet it again by hovering, move the pointer away and back over its head.

Drag Lefty to move it or use the mouse wheel to resize it. Right-click and open **Wardrobe**. Choose **Original**, **Santa hat**, **Spring Festival hat**, **Scarf**, **Detective cap**, **Graduation cap**, **Nightcap**, **Crown** or **Headphones**. Everyday outfits use grayscale. The two holiday hats add a touch of color. You can also change the shade or hide the character in the same menu.

Right-click Lefty and choose **Get new looks** to check the latest stable GitHub release for `Lefty-looks-v1.json`. Lefty checks the SHA-256 digest before installing a new data-only pack. Its outfits and actions appear in **Wardrobe** and **Do a trick** without an app upgrade. If the update fails, your previous pack stays in place. **No pack has been published yet.** Built-in looks and tricks work offline. See the [pack guide](docs/lefty-pack.md).

Drop a local PNG or JPG (up to 16 MB) onto the character or right-click and choose **Import portrait…**. Lefty crops a square from the center, preserves PNG transparency and saves a 256 × 256 pixel copy locally. **Remove saved portrait** deletes only that copy. See [KuroCat animation credits and license](docs/licenses/KuroCat.md).

**Find files on Windows** — By default, click **Where’s My File?** on the top toolbar and type part of a filename. Separate terms with spaces to require all of them. Use ↑ ↓ and Enter or double-click to show the selected file in Explorer. Lefty checks the Windows index and local folders, prioritizing common locations. It shows up to 50 matches. Deep, unindexed files can be missed. It never searches file contents or launches a result.

**Uninstall software on Windows** — Choose **Good Riddance** on the default bottom toolbar or in the tray menu. This opens the app list. Select an app and click **Uninstall…** to review its uninstaller and paths. Matched folders and registry keys are checked by default. Uncheck items you want to keep. Click **Confirm uninstall** to start the vendor’s uninstaller. While waiting, choose **Stop waiting** or close the window to skip cleanup and leave the vendor uninstaller running. After a successful uninstall and registration check, Lefty permanently deletes the checked leftovers without a backup or the Recycle Bin. The vendor uninstaller may remove its own data independently.

An NSIS uninstaller may display “Setup” while asking for a language. Check the app name and proceed only when the next page explicitly offers **Uninstall**. If it only offers installation or repair, cancel and skip cleanup. Lefty blocks recognized installation, repair and silent commands.

The results page shows the uninstall status and **Leftover cleanup** separately. Even when an app is gone, some files or registry keys may remain. Check the cleanup count and any outstanding items.

**My Faves and Hotkeys on Windows** — In either list, hold a row for about half a second to reveal checkboxes. Select several tools, drag them together to reorder and press Esc to exit selection mode. In **My Faves**, click a star or drag selected tools across the thin divider to add or remove stars. Linked tools update together. Click **Apply** to save changes.

Confirm **Remove unused** to disable unstarred commands and their shortcuts. Removing recording may remove NAudio.Wasapi but keeps NAudio.Core for dictation. Star a tool again and click **Apply** to restore it. If a component is missing when you use a tool, click **Download** to fetch and verify it in the app. Cancel to skip that operation. Manage speech packs separately in **Voice Settings**.

**Offline translation in Windows Full** starts automatically in Quick Note and the workspace. Lefty begins processing about 450 ms after you stop typing. Mixed text defaults to English. A manual switch to Chinese stays in effect while you continue editing the mixed text. Copying the translation leaves the draft unchanged. Click **What’s That Mean?** on the workspace toolbar to turn it off or on, even when unpinned. Full includes the [offline models](docs/licenses/Translation.md). After about 30 seconds of inactivity, Lefty releases the model and reloads it on the next translation.

**Lefty, your write-hand man.** Take notes in English or Chinese, dictate offline and extract text from your screen on Windows and macOS. No account is needed to write locally.

Lefty opens the **workspace** on every launch. The Windows app icon, tray icon and startup animation share the same two-eyed lightning bolt. At startup it hops, blinks and fades away in about 1.6 seconds at the center of the screen under your pointer. Start typing to skip the animation. Windows skips it when motion is disabled or high contrast is on.

While Lefty is running, reopen the app or left-click its icon in the Windows system tray or macOS menu bar to bring the workspace to the front without replaying the animation. Right-click the icon for the menu.

Choose **Animated Tour** in the tray menu or **More Goodies**. Open **Topics** to choose a lesson. Full has 13 lessons. Lite skips the translation lesson at step 10 and has 12. Both cover toolbar and menu drag-and-drop in step 2, dictation in steps 5–6 and capture, annotation, PNG export, scrolling and recording in steps 7–9. The last three lessons cover typing confirmation, uninstall review and appearance. Use ← / → to navigate, **Replay** to repeat a step and Esc to leave Topics or close the tour. The examples never download files, record or uninstall anything.

**Windows capture** · Press **Ctrl+4** to freeze the desktop. Before selecting, press **B** to hide or show the workspace or Quick Note and refresh the frozen image. Click a window or drag across an area. **H** or **F1** toggles the toolbar. Choose **Copy Pic** (**C** or **Enter**), **Stick It Here** (**P**), **Grab Text** (**O**) or **Grab All Text** (**X**). See the [capture guide](docs/capture-tools.md).

After selecting the area, use the dark toolbar beside the cyan outline to annotate in place. Draw boxes, arrows or freehand strokes. Press **T**, click to position a label and press Enter to place it. Press **M** and drag to apply a mosaic. For sensitive details use **Redact**. **Ctrl+Z** undoes an edit and **Ctrl+Y** restores it. Click the download icon or press **Ctrl+S** to save the composite as a local PNG.

After pressing **O**, click or drag across text blocks in the workspace results panel. Select additional passages in any order. Click selected blocks to deselect them. Review the text, then choose **Copy** or **Insert**.

For a [scrolling capture](docs/scroll-capture.md), press **Ctrl+Shift+4** or choose **The Long Shot** (**S**) before annotating. Leave room on the right for the preview. When the first view appears, scroll down inside the selected area, keeping about a third of the previous view visible. The blue preview grows automatically. Green outlines the latest view. Interrupted captures retry automatically. Press **Enter** or double-click the preview to finish. Press **Esc** or right-click the preview to cancel. Edit directly on the finished image. Use the wheel to scroll, Ctrl+wheel to zoom, Ctrl+S to save a PNG or Ctrl+C to copy. Only **OCR in workspace** sends it to the workspace.

To [record a region](docs/recording.md), press **Ctrl+Shift+3** or, in the capture overlay, choose **Roll Camera** (**R**) before or after selecting. If a selection is still visible, drag its handles and press Enter to confirm. Click **Start recording** for a three-second countdown, then **Stop and save** when done. Windows encodes silent H.264 MP4 at 24 fps and saves it in `Videos\Lefty`. For audio or animation, Lefty checks for a local FFmpeg and offers to download and verify Gyan 9.1 if needed. Both scrolling capture and recording hide the original window and capture live content.

Choose **What’s New?** in the Windows tray menu or in **More Goodies**. When an update is available, click **Download ZIP**. Lefty saves the matching Full or Lite ZIP directly to **Downloads** after verifying its size and SHA-256. Click **Open folder** to locate it. Use **App folder** to locate the current installation. Save drafts elsewhere, quit and rename the old folder as a backup. Put the extracted application back at the same path. Right-click the workspace logo to restore the tray icon or quit. Public releases download directly from GitHub. Private releases can use an authenticated GitHub CLI (`gh`) with repository access.

Extract the entire ZIP on Windows 11 x64. **Full** includes the .NET 8 Desktop Runtime and offline Chinese–English translation. Open **`Lefty.exe`**. **Lite** requires Microsoft’s [.NET 8 Desktop Runtime x64](https://dotnet.microsoft.com/en-us/download/dotnet/8.0). Open **`Start-Lefty.cmd`** to use a system installation or a runtime under `%USERPROFILE%\.dotnet`. Lite omits translation controls, models and inference libraries. All other features are shared, including dictation with separately downloaded speech packs. For macOS 13 or later, see the [Mac guide](mac/README.md).

The six [global shortcuts](#全局--global) are **Ctrl+1** through **Ctrl+4**, **Ctrl+Shift+3** and **Ctrl+Shift+4**. If a shortcut is unavailable at launch or when starting simulated typing, the dialog lists the affected keys. Choose **Edit shortcuts** to change them. A conflict with **Go for It** prevents typing. Click the keyboard icon again after changing the shortcut. Global shortcuts can override app-specific actions such as switching browser tabs. Choose **Hotkeys** in the tray menu to change them.

1. Open the workspace, press **Ctrl+R** and select **English**, then **Apply**. Use your system keyboard or IME in either interface language.
2. **Ctrl+1** shows only the Quick Note input box. Quick Note and the workspace keep separate drafts. **Ctrl+S** saves the text to recent notes and the system clipboard. Paste with **Ctrl+V**. Quick Note hides after saving. The workspace keeps its draft. **Esc** hides it and keeps unfinished text. Press **Ctrl+2**, scroll or use the arrow keys, then press Enter or click a note to copy it. Paste it where you need it.
3. **Ctrl+3** returns to the workspace. Edit words directly in the draft and press **Ctrl+Z** to undo. Use **Ctrl+S** to save and copy, then **Ctrl+V** to paste in another app.
4. Choose **Type for Me** or **Go for It** in the workspace, or press **Ctrl+Shift+D** in either editor. Within 30 seconds, select a field that permits automated input, verify the destination and press **Ctrl+F** to confirm. Change focus, click **Stop** or press **Ctrl+3** to interrupt. Check any text already entered.

5. **Ctrl+W** or the **Talk to Type** microphone starts dictation. If prompted, download the missing files in the app. **Voice Settings** reuses your existing folder or the default location. Model downloads use HF Mirror first and the engine uses GH-Proxy, with official sources as fallback. You can also import local engine and model files. Click **Apply**, then press Ctrl+W to start, repeat to transcribe or press Esc to cancel. Clips are limited to one minute. Use Ctrl+Z to undo. Dual mode uses Nano Q8 for English and Qwen for Chinese or Auto.

**Typing with line breaks on Windows**　Single-line drafts still type one character at a time. For multiple lines, use a verified, standard Windows multiline `Edit` or `RichEdit` control. Lefty recognizes CRLF, LF, CR, U+2028 and U+2029 as line breaks and preserves blank lines. Simulated typing never presses Enter or changes the clipboard. **Ctrl+S** still saves and copies your draft.

Simulated typing accepts up to 4,096 UTF-16 code units. Remove tabs and other control characters except line breaks. Lefty rejects multiline drafts in single-line fields and refuses password, read-only or unverified targets. Web pages and custom editors may be unsupported.

On Windows, dictation follows the system input by default. The recording bar shows its name. A moving meter can indicate noise from a virtual input. To choose a microphone for Lefty only, open **More Goodies → Voice Settings → Microphone** and select **Apply**. If that microphone is disconnected, choose another one before recording.

All features are free for personal, noncommercial use. Lefty keeps up to 50 recent notes in memory. **Quitting clears all drafts and notes.** Save important text elsewhere. Preferences, shape data and optional voice packs persist. Copy updates the clipboard. **Look It Up** sends the selection or draft to Bing.

## 从源码构建

在 Windows 交互桌面安装 .NET 8 SDK、中文 OCR 组件、Visual Studio 2022 Build Tools 的 MSVC x64 工具和带 C++/WinRT 的 Windows SDK（本机使用 10.0.26100.0）。只有源码构建需要 C++ 工具，解压用户无需安装。首次恢复依赖和下载模型需要网络。常规测试和完整版打包脚本会检查[翻译模型](docs/licenses/Translation.md)，可离线复用已校验的模型。只构建精简版时，直接运行 `./scripts/package-lite.ps1`，跳过翻译模型准备和词表转换。从仓库根目录依次运行以下脚本。测试会临时激活专用窗口，运行期间请避免切换焦点。

```powershell
.\scripts\test.ps1
.\scripts\package.ps1
.\scripts\package-lite.ps1
```

打包脚本先在发布目录运行完整自测，通过后再创建 ZIP。解压后逐文件核对 SHA-256、验证冷启动，最后将新目录、ZIP 和校验值放入 `dist/`。可给任一打包脚本加 `-SideBySide` 保留已有目录。要把两种包放在同一新目录，按[验证记录中的双版本命令](docs/verification.md#主程序双版本打包)串行执行。解压后也可运行 `./Lefty.exe --self-test | Write-Output`。详见[验证记录](docs/verification.md)。

## 致谢与许可

感谢 Marcin Szeniak 和 [Bulk Crap Uninstaller](https://github.com/BCUninstaller/Bulk-Crap-Uninstaller) 的贡献者，以及 [Lertaro](https://github.com/Lertaro/Lertaro) 和 [CrispASR](https://github.com/CrispStrobe/CrispASR) 的原作者与维护者。左助的卸载工具和文件名搜索复用了前两个项目的部分代码，离线听写则由 CrispASR 提供支持。

Windows 使用 WPF、WinMM 录音和系统 OCR。取词首字母筛选使用 [ToolGood.Words.Pinyin](https://github.com/toolgood/ToolGood.Words.Pinyin) 3.1.0.4，模拟输入使用 [GregsStack.InputSimulatorStandard](https://github.com/GregsStack/InputSimulatorStandard) 1.3.5。两端均可按需安装[离线语音组件](docs/licenses/Voice.md)。参见[第三方许可与声明](docs/licenses/)和 [Windows SDK 许可](https://aka.ms/WinSDKLicenseURL)。
