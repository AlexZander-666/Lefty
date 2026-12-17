# 左助 · Léfty 1.3.8

**个人非商业使用免费。公司使用（含内部办公）或任何商业用途（含个人接单）均须事先取得付费授权。** [许可全文](LICENSE.md) · [申请授权](https://github.com/AlexZander-666/Lefty/issues/new)

Free for personal, noncommercial use. Company use and all commercial use require a paid license in advance. [License](LICENSE.md) · [Request a license](https://github.com/AlexZander-666/Lefty/issues/new)

**[Windows 完整版](https://github.com/AlexZander-666/Lefty/releases/download/v1.3.8/Lefty-v1.3.8-win-x64.zip)　·　[Windows 精简版](https://github.com/AlexZander-666/Lefty/releases/download/v1.3.8/Lefty-v1.3.8-win-x64-lite.zip)　·　[macOS 通用版](https://github.com/AlexZander-666/Lefty/releases/download/v1.3.8/Lefty-v1.3.8-macos-universal.zip)　·　[官网](https://lefty.zuo.dpdns.org/)　·　[发布说明与 SHA-256](https://github.com/AlexZander-666/Lefty/releases/tag/v1.3.8)**

Windows 11 x64 v1.3.8 完整版和精简版均自带 .NET 8 桌面运行时，完整版另含离线翻译。请完整解压，打开 `Lefty.exe`。

Windows 本地版 1.3.6 已移除应用卸载及残留清理功能，原默认键 `Ctrl+Shift+G` 可重新分配。旧版来源见 [BCU 历史说明](docs/licenses/BCU.md)。

**从 C++ 版切换**　请手动下载上方任一 Windows 包。先将重要草稿另存，退出旧版，备份旧目录。完整解压新版，保留包内文件结构。请勿混用旧版 DLL 或独立翻译组件。历史原生版保留在 [native-v0.3.0](https://github.com/AlexZander-666/Lefty/releases/tag/native-v0.3.0)。

左助是 Windows 和 macOS 上的中英文快写助手，支持离线听写和屏幕取词。本地写作无需账号。英文显示字标为 **Léfty**，仓库名、安装包和启动文件名仍用 `Lefty`。本文的快捷键和功能说明以 Windows 为准，macOS 见 [Mac 指南](mac/README.md)。

**打开左助就能在工作台写作。** 想临时记一笔，按 `Ctrl+1` 切到快写，`Ctrl+S` 保存并复制，`Ctrl+V` 粘贴，`Ctrl+2` 找回。按 `Ctrl+3` 回到工作台继续原来的草稿。

[English quick start](#english-quick-start) · [macOS 指南](mac/README.md) · [验证记录](docs/verification.md)

## 选择安装包

下表列出 [v1.3.8](https://github.com/AlexZander-666/Lefty/tree/v1.3.8) 的正式发布附件。下载旧版时，请按压缩包内的说明启动。

| 系统 | 压缩包 | 使用条件 |
| --- | --- | --- |
| Windows 11 x64 完整版 | `Lefty-v1.3.8-win-x64.zip` | 自带 .NET 8 桌面运行时和离线中英互译模型，动画教程 12 步 |
| Windows 11 x64 精简版 | `Lefty-v1.3.8-win-x64-lite.zip` | 自带 .NET 8 桌面运行时，不含翻译功能，动画教程 11 步 |
| macOS 13+ | `Lefty-v1.3.8-macos-universal.zip` | 支持 Apple 芯片和 Intel Mac。解压后打开 `Lefty.app`，操作与限制见 [Mac 指南](mac/README.md) |

需要离线互译，选完整版。只用写作、听写、截图等功能，可选精简版。**精简版没有翻译入口、翻译模型和推理库，其余功能与完整版相同。** 两版的听写模型均按需下载或导入。

完整解压 ZIP 并保留同目录文件，**两版都双击 `Lefty.exe`**。运行时和 `Lefty-pet.lzms` 随包提供。从 1.3.5 起，不同目录、版本或版型可分别启动。同一份程序再次打开时会唤回该窗口和草稿。不同副本的草稿和最近记录互相独立。旧副本仍在运行时，全局快捷键可能归它使用。请先自行保存旧草稿，再从旧版退出。新版会重试被占用的按键，无需重启。

## 检查更新

右击 Windows 托盘图标选择「有新活吗」，或从工作台「还有呢」选择「有新活吗」。公开正式包可从「国内链接」（GH-Proxy 镜像）或「国外链接」（GitHub）获取，已安装同版本时也可重新下载。若 GitHub 版本查询不可用，会尝试官网目录，目录同步可能滞后。下载失败不会自动切换来源。左助按当前完整版或精简版匹配附件，核对大小和 SHA-256 后保存到「下载」，不覆盖同名文件。点文件夹图标找到更新包。**点小屋图标「程序目录」定位旧版。另存重要草稿并退出，将旧目录改名备份，再将新版目录放回原路径，沿用原文件夹名。** 左助不会自动安装。Mac 用户见 [Mac 指南](mac/README.md#检查更新)。

仅在手动检查或下载更新时联网。左助从 GitHub 最近 50 条[发行记录](https://github.com/AlexZander-666/Lefty/releases)中选择与当前 Windows 版型匹配的最高正式版本，无需登录。私有仓库等需要授权时，可回退到本机已登录且有访问权限的 [GitHub CLI](https://cli.github.com/)（`gh`）。检查更新不会上传草稿、截图或录音。

## 第一次使用

首次启动和完全退出后再启动，左助都会打开**工作台**。Windows 应用图标、托盘图标和启动动画都使用同一只像素小闪电。它有两只黑眼睛，没有嘴巴。启动时，小闪电会在鼠标所在屏幕中央轻跳、眨眼，再淡出，整个动画约 1.6 秒。直接打字可跳过。Windows 关闭动画或启用高对比度时直接显示工作台。

左助运行时，再次打开应用或左击图标（Windows 系统托盘、macOS 菜单栏），都会将工作台带到前台，不重播启动动画。右击图标可打开功能菜单。

**Windows 右下角找不到左助？** 从目标文件夹重新打开 `Lefty.exe`，右击工作台左上角标志，点「打开托盘菜单」即可直接使用同一组功能。悬停提示和托盘菜单顶部会显示版本和版型。也可点「恢复托盘图标」或「退出并清除记录」。资源管理器重建任务栏时，左助会自动重试注册。换目录解压便携包后，Windows 可能把新版图标放进折叠区。点时钟旁的「∧」，将左助图标拖到时钟旁即可常显。左助不会更改 Windows 的常显偏好。

**动画教程只在你主动打开时显示。** 右击托盘图标选择「动画教程」，或在工作台点「还有呢」→「动画教程」。点 ☰「目录」跳到任意步骤，用 ← / → 翻页，点 ↻「重播动画」重看当前步骤。按 Esc 退出目录，再按一次关闭教程。教程内切换语言只影响演示。

Windows 完整版教程共 12 课。精简版跳过第 10 课的离线翻译，共 11 课。第 2 课演示常用与首页联动，第 5–6 课介绍语音模型与听写，第 7–9 课演示截图标注和保存、长截图与录屏。最后两课介绍模拟输入确认和外观设置。教程按当前可用快捷键显示提示，改键后可在原页继续。演示不会改动草稿、下载模型或开始录音录屏。

## Windows 功能名对照

完整版有 30 个可配置功能，精简版有 29 个。每项各有一个默认快捷键，组合互不重复。在工作台或快写中按 `Ctrl+Shift+Q` 打开「一键搞定」，点当前按键可替换，点 × 可清除，最后点 ✓ 应用。在「好喜欢」或「一键搞定」中可按新名、原名、生效范围或快捷键搜索。拖动标签上方或两侧的空白处可移动整个窗口。

Full has 30 commands and Lite has 29. Each has a unique default shortcut. Open **Hotkeys** with `Ctrl+Shift+Q` in the workspace or Quick Note. Select a shortcut to replace it or click × to clear it, then click ✓ to apply. The tables below show the defaults. Your saved bindings may differ.

### 全局 · Global

左助运行时，即使正在使用其他应用，也能按这七个组合键。未能注册时，请从托盘菜单打开「一键搞定」改键。

These seven shortcuts work in other apps while Lefty is running. If a shortcut is unavailable, open **Hotkeys** from the tray menu to change it.

| 默认按键 · Shortcut | 中文入口 · English label | 用途 · Action |
| --- | --- | --- |
| `Ctrl+1` | 说写就写 · Jot It Down | 打开快写 · Open Quick Note |
| `Ctrl+2` | 最近 · Memory Lane | 打开最近记录 · Open recent notes |
| `Ctrl+3` | 闪现 · Peekaboo | 显示或收起工作台 · Toggle the workspace |
| `Ctrl+4` | 截个der · Snap It | 框选后可再截图，Esc 返回上一张 · Capture again while editing, Esc to return |
| `Ctrl+Space` | 来个活 · Shuffle Lefty | 随机换装和动作 · Shuffle outfit and action |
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
| `Ctrl+T` | 钉住 · Pin It | 切换窗口置顶 · Toggle always on top |
| `Ctrl+R` | 皮肤 · Make It Mine | 语言与主题 · Language and theme |
| `Ctrl+Shift+R` | 打回原形 · Back to Basics | 恢复默认布局和外观 · Reset layout and appearance |
| `Ctrl+B` | 好喜欢 · My Faves | 功能与星标 · Features and favorites |
| `Ctrl+Shift+Q` | 一键搞定 · Hotkeys | 设置快捷键 · Edit shortcuts |
| `Ctrl+Shift+E` | 还有呢 · More Goodies | 打开更多菜单 · Open the More menu |
| `Ctrl+Shift+1` | 动画教程 · Animated Tour | 打开新手教程 · Open the tutorial |
| `Ctrl+Shift+5` | 有新活吗 · What’s New? | 检查更新 · Check for updates |

### 特定界面 · Context-specific shortcuts

| 默认按键 · Shortcut | 中文入口 · English label | 生效范围与用途 · Scope and action |
| --- | --- | --- |
| `Ctrl+Shift+A` | Lefty | 工作台中显示或设置打字人物 · Show or customize the character from the workspace |
| `Ctrl+D` | 复制所选 · Copy Selected | 最近记录中复制选中项 · Copy the selected recent note |
| `Ctrl+Shift+2` | 清空最近 · Clear Recent | 最近记录中打开清空确认 · Ask to clear recent notes |
| `Ctrl+Shift+T` | 贴这儿 · Stick It Here | 截图结果中置顶图片 · Pin the image from capture results |
| `Ctrl+Shift+C` | 抄张图 · Copy Pic | 截图结果中复制图片 · Copy the image from capture results |
| `Ctrl+Shift+S` | 全抄走 · Grab All Text | 截图结果中复制识别全文 · Copy all recognized text from capture results |
| `Ctrl+5` | 真敲了啊 · Go for It | 仅在等待模拟输入确认时使用 · Confirm only while Type for Me is waiting |

截图浮层里的 `O`（薅文字 · Grab Text）等单字母操作键仅在框选时生效。详见[截图工具](docs/capture-tools.md)。

Single-letter controls such as `O` for **Grab Text** apply only in the capture overlay. See the [capture guide](docs/capture-tools.md).

## 快写与最近记录

1. 按 **Ctrl+1** 打开「说写就写」，收起工作台或最近记录，只显示快写输入框。回车换行，**Esc** 收起，重新打开可以续写。毛玻璃效果随 Windows 版本和透明度设置而变化。
2. 按 **Ctrl+S** 主动保存时，原文会覆盖剪贴板里已有的文字、图片、文件列表等内容，并加入最近记录。在目标处按 **Ctrl+V** 粘贴。剪贴板被暂时占用时会短暂重试，仍无法写入时会提示并保留草稿，不会在后台补写。成功后快写清空并收起，工作台保留原稿。每条最多 32,767 个 UTF-16 单元。
3. 按 **Ctrl+2** 打开「最近」，用滚轮或 ↑ ↓ 选择，用 Page Up / Page Down 翻页，Home / End 跳到首尾。按 `Ctrl+D`、回车或单击记录即可复制全文并收起。到目标位置自行粘贴。按 `Ctrl+Shift+2` 或点垃圾桶图标后，再点 ✓ 确认才会删除记录。

最近记录保留最新 50 条，超出时移除最早的一条。**退出会清除所有快写、最近记录和工作台草稿。** 重要文字请先另存。快写和工作台各有一份草稿，切换时不会互相覆盖。要在工作台继续编辑快写，可从最近记录复制，再到工作台粘贴。

在快写框中按 **Ctrl+R** 可打开「皮肤」更改语言和主题。也可按 `Ctrl+G` 查找文件、`Ctrl+Shift+F` 搜索、`Ctrl+T` 切换置顶、`Ctrl+Shift+D` 启动模拟输入。搜索优先使用选中文字。启动模拟输入后仍须点选目标框并单独确认。最近记录和截图结果中的专用操作仅在对应界面生效。

## 中英互译（Windows 完整版）

完整版的工作台和快写默认开启本机互译。停输约 450 毫秒后开始翻译，中英混排默认译为英文，原有英文和链接保持不变。可点「中」或「EN」切换目标语言，继续编辑同一段混合文本时会保留手动选择。复制译文不会覆盖原稿。按 `Ctrl+Q` 或点「啥意思」可关闭或重新开启。取消星标后，可在「还有呢」中找到这项功能。

完整版自带[离线翻译模型](docs/licenses/Translation.md)，翻译无需联网。当工作台和快写都没有可翻译的输入时，约 3 秒后释放模型。仍有输入时，空闲约 30 秒释放。下次翻译会重新载入，可能多等一会儿。人名、术语和数字请对照原文核实。精简版不提供「啥意思」或对应快捷键，仍可使用中英文界面和系统输入法。

## 离线听写

1. 在快写或工作台点「听我说」（麦克风图标），或按 **Ctrl+W**。缺少组件或语音包时，左助先提示下载或打开「语音设置」，此时不会录音。
2. 听写自动识别语言。在「语音设置」选择模型，点该行的 ↓ 下载。选「国内链接」使用 HF Mirror 和 GH-Proxy，选「国外链接」使用 Hugging Face 和 GitHub。缺少共享引擎时会先下载引擎。每个文件校验后自动导入。点 ✓ 保存偏好。
3. 再点麦克风开始录音，再点一次结束。可在语音设置选择 30、60、120 或 300 秒，默认 60 秒。按 Esc 取消。切换窗口或收起会停麦并继续转写。未能录音时请检查 Windows 的麦克风权限和输入设备。
4. 语音转文字只在本机进行。转写插入原草稿，替换选区，**Ctrl+Z** 可一次撤销。原编辑框已隐藏且内容和选区未变时，转写仍可写回。改稿、移动选区或窗口可见但失焦时，请回到原窗口核对并选择插入或复制。

「双模型」优先使用 Qwen，只有 Nano Q8 可用时使用 Nano。要安装两种模型，分别点两行的 ↓。可暂停、继续或取消下载，失败后可自行改选来源。已有[指定版本](docs/licenses/Voice.md)的原始引擎 ZIP 和模型 GGUF 时，可在对应行先点 ↓，再点来源弹窗下方的文件夹图标导入本地文件。详见[听写准备](docs/voice-and-capture.md#windows-听写准备)。

**Windows 麦克风**　默认跟随系统。录音条会显示输入设备名称，波形只表示收到的信号强度。若设备是远程桌面或混音软件提供的虚拟输入，即使你没有说话也可能看到波动。请核对该输入是否传入了人声。可在「还有呢 → 语音设置 → 麦克风」单独指定本机麦克风或耳机，再点 ✓ 应用。这不会更改 Windows 默认设备。指定设备断开时，左助会提示重新选择。

## 工作台

按 **Ctrl+3** 返回工作台，或左击系统托盘图标。按住左上角的 **Léfty** 标志拖动，可移动整个工作台。草稿框使用系统输入法，点麦克风可开始听写。在 Windows 首页工具栏可以直接置顶、搜索或更改外观。

工作台使用默认矩形，随正文和工具栏行数自动调整大小。拖动右下角的斜线、各边或四角可手动调整，双击斜线恢复自动。手动尺寸仅保留在本次运行中。达到可用空间上限后，正文可独立滚动。

按 `Ctrl+Shift+D` 或点「不让粘贴？」准备模拟输入。请在外部应用选好允许自动输入的普通文本框，再按「真敲了啊」的确认键（默认 `Ctrl+5`）。点击图标本身不会输入文字。编辑草稿时可使用系统的剪切、复制和粘贴。如需改词，请选中文字后重新输入，按 `Ctrl+Z` 可撤销。

| 操作 | 默认按键 | 用法 |
| --- | --- | --- |
| 离线听写 | `Ctrl+W` | 开始录音，再按转写，Esc 取消 |
| 截图 | `Ctrl+4` | 单击窗口或拖动框选。拖动框内移动选区，拖动边或角调整大小。按 O 取词，在工作台涂抹选中文字后复制或插入 |

- **[截图和贴图](docs/capture-tools.md)**　按 `Ctrl+4` 立即定格桌面，再单击窗口或拖动框选。框选完成或编辑长图时可再次按 `Ctrl+4`，完成或取消新截图后回到上一张。框选前按 `B` 隐藏或显示工作台或快写，并重新定格。按 `H` 或 `F1` 切换工具栏。可选「抄张图」（`C`）复制截图、「贴这儿」（`P`）置顶、「薅文字」（`O`）取词或「全抄走」（`X`）复制识别全文。退格重选，Esc 取消。贴图可拖动、滚轮缩放、双击切换缩略，最多保留 5 张。
- **截图标注和保存**　框选后，黑白选框旁的深色工具栏可直接画矩形、箭头或笔迹。点色点选择标注颜色。画笔、箭头、文字和序号默认红色，高亮默认金黄。两组用色分别保留，选框、手柄和输入底板仍为黑白灰。按 `T` 点选位置写字，拖动细边框或点状手柄移动，Shift+回车换行，回车放置，Esc 取消文字。按 `M` 拖出马赛克，敏感内容请用实色遮挡。`Ctrl+Z` 撤销，`Ctrl+Y` 重做。点下载图标保存本地 PNG。`Ctrl+S` 未被截图结果操作或全局快捷键占用时也可保存。
- **[长截图](docs/scroll-capture.md)**　按 `Ctrl+Shift+4`，或在普通截图尚未标注时按 `S`。框选正文，右侧给预览留些空间。首屏出现后，在选区内连续向下滚动。预览显示已拼接的长图，黑白虚线框标出最新一屏。将鼠标移到预览区可选自动下滚或重选。侧栏浅灰字提示「ESC 取消」「ENTER 确认」。按一次 `Enter` 或双击预览，左助会补抓末屏，打开已核实连贯的部分。按 `Esc` 或右击预览取消。编辑时滚轮浏览，Ctrl+滚轮缩放，Ctrl+S 保存完整 PNG，Ctrl+C 复制成图。只有点「取词到工作台」才把图片送入工作台。
- **[区域录屏](docs/recording.md)**　按 `Ctrl+Shift+3` 框选，也可以在普通截图标注前按 `R` 切换。切换模式只保留选区。调整边角并核对实时画面后，按一次 `Enter` 或点 ● 立即录制无声 MP4（H.264，24 帧/秒），无需 FFmpeg。需要声音或动图时点 … 打开设置，选好后点 ●，组件就绪后倒计时 3 秒。点 ■ 停止并保存到系统「视频」下的 `Lefty` 目录。丢弃需点垃圾桶后再确认。
- **把文字带到其他应用**　按 `Ctrl+S` 保存并复制，再到目标位置按 `Ctrl+V`。也可选择「不让粘贴？」，点选允许模拟输入的文本框后按 `Ctrl+5` 确认。多行草稿请使用支持换行的 Windows 标准编辑框。
- **涂抹取词**　按 `O` 后，识别结果在工作台的独立面板中显示。按住左键划过文字块即可连选，松开后可再选另一段。点已选文字块取消选择。核对后点「复制」或「插入」。点放大镜可按原文、英文片段或拼音首字母筛选。取词需要对应的 Windows OCR 语言组件，详见[取词说明](docs/capture-tools.md#贴图和取词)。

## 打字动画人物（Windows）

完整版和精简版都默认显示 Lefty。这只黑白灰的像素小闪电有两只黑眼睛、一双短脚，脸上没有嘴巴。它会看向鼠标指针，只有在工作台草稿框或快写框中按键时才会随你打字。左助不记录全局按键。隐藏后，右击工作台左上角的 **Léfty** 标志或托盘图标，选择「Lefty」即可重新显示。

用鼠标左键轻点 Lefty，或将指针停在它头上约 0.6 秒，它就会冒出一颗小爱心。轻点不会抢走编辑框的焦点，可以接着打字。想再摸一次，把指针移开后再停到它头上。

右击 Lefty，在「像素皮肤」里选 **50 套服装**，在「像素动作」里选 **13 个日常动作和 50 个主题动作**。按 `Ctrl+Space` 随机换装并播放动作，两项都不会与上一次重复。新选择仅在本次运行有效。按键和输入法冲突时可在「一键搞定」中改键或清除。截图期间也能按 `Ctrl+Space` 触发动作。系统支持时，左助会从采集画面中排除角色，否则会暂时隐藏角色。

经典外观、已下载的配饰和自定义头像仍保留。打开「来个活儿」可点播 **18 种经典动作**。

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

左助并行查询 Windows 索引和本机目录，优先检查桌面、下载、文档等常用位置，跳过需要从云端取回的占位文件。最多显示 50 个匹配项。即时遍历有时间和数量限制，未入索引的深层文件可能遗漏。关闭窗口后停止查找，不保存搜索记录。详见 [Lertaro 来源及范围](docs/licenses/Lertaro.md)。

## 功能与布局（Windows）

功能窗口左上角和常用操作使用黑白灰图标。将指针停在图标上可查看名称和说明，读屏软件也能读取功能名。本文中的操作名称与悬停提示对应。

工作台顶栏默认依次是「Lefty」「听我说」「钉住」「说写就写」「找个东西」。底栏依次是「啥意思」（仅完整版）、「截个der」「不让粘贴？」「链接下载」「好喜欢」「一键搞定」。右上角保留「赏你了」「还有呢」（…）和「收起」（−）。按 `Ctrl+3` 切换工作台显隐，按 `Ctrl+S` 保存并复制。

「打回原形」会恢复默认图标分组、常用和菜单顺序、自动窗口尺寸及主题。语言、草稿、改名、自定义快捷键和已停用的功能保持不变。只想整理图标位置并保留常用列表时，右击左上角标志，选择「恢复图标布局」。

**赏你了**　点右上角的心形图标，打开窗口就会显示「谢啦，祝你天天开心哦！」。这句问候与付款无关。免费版与 Pro 预览均可打开。点支付宝或微信支付，或用 ← / → 切换原图，按 Esc 关闭。图片随应用提供，打开时不联网、不发起支付，也不会改变功能权限。

**常用工具放首页**　在「好喜欢」给「一截到底」「开录」「保存」等工具加星并点 ✓ 应用，图标就会出现在首页。取消星标并应用后，仍启用的工具回到「还有呢」。可移动的工具只显示在一处。「复制所选」只在最近记录中使用，截图结果操作也只在有图片时出现。「不让粘贴？」是模拟输入入口，「真敲了啊」只用于确认。

**拖动图标同步星标**　从「还有呢」拖到顶栏或底栏即可加入常用。拖回「…」即可取消星标，工具仍然可用。移动图标保留快捷键和托盘命令，不会卸载组件或触发模拟输入。图标放不下时自动换行。拖到草稿框内松开时，图标会吸附到较近的上栏或下栏，避免遮挡文字。按 Esc 或在窗口外松开可取消拖动。位置保存在本机。

**成组选图标**　在工具栏空白处按住左键拖出选框，框住图标中心。也可以按住一个图标约半秒，再滑过其他图标。松开后选中状态保留，直接单击会清除多选。拖动任一选中图标就能整组移到顶栏、底栏或「还有呢」。按 Esc 或点空白处取消选择。直接快速拖动单个图标仍可排序。

**四处通用的选择方式**　首页、「还有呢」、「一键搞定」和「好喜欢」都支持 `Ctrl` + 单击跳选或取消单项，`Shift` + 单击连续选择，`Ctrl+Shift` + 单击追加一段。多选后普通单击或按 `Esc` 清除选择。整组移动时，从选中项按住左键直接拖动。

**在「还有呢」里整理工具**　按住左键滑过功能名，松开后会保留勾选。拖动已选行，按插入线的位置松手可整组排序，拖出菜单放到工作台即可整组加入常用。想直接移动单个工具，可拖动行左侧图标。菜单排序会保留，按 Esc 取消本次拖动。

**恢复布局**　左上角的 **Léfty** 标志固定在工作台上，不能收进「还有呢」。右击标志，选择「恢复图标布局」可重置图标位置与菜单顺序并保留星标和快捷键，选择「Lefty」可设置人物和头像。

1. 在工作台或托盘菜单打开「好喜欢」或「一键搞定」。两页都可以按住功能名称向上或向下滑选多行，靠近列表边缘自动滚动。再次拖动选中项即可一起排序，按 Esc 退出多选。「好喜欢」页用细线分隔「常用」和「不常用」。点击星标可切换分组，也可将选中项拖过细线批量换组。关联项会同步更新。调整后点 ✓ 应用。
2. 点「移除不常用」并确认后，未加星标的功能和对应快捷键会停用。管理、恢复、基本输入和退出入口仍可用。不会清空当前草稿或记录。
3. 需要恢复时，在「好喜欢」页重新加星并应用，或点「恢复全部功能」。移除录屏会尝试移除专用的 NAudio.Wasapi，保留听写共用的 NAudio.Core。语音包由「语音设置」单独管理。
4. 只有在使用某项功能且缺少组件时，左助才会提示下载。点 ↓ 直接获取并校验文件，取消则不启动本次操作。无声 MP4 可直接录制。录制声音或动图时会自动检测 FFmpeg，缺少时可直接下载 Gyan 9.1。详见[录屏说明](docs/recording.md)。
5. 有些命令只在快写、最近记录或截图结果中生效。快写和历史导航图标会进入对应窗口。模拟输入仍须先选择目标并按确认键。

## 外观、模拟输入与快捷键

个人非商业用途可免费使用全部功能。Windows 工作台采用圆角面板和线条图标，左上角保留 **Léfty** 字标。从「还有呢」或托盘选择「皮肤」，也可以按 **Ctrl+R**。选择中文或 English、明亮 / 暗黑 / 米白主题，核对预览后点 ✓ 应用。界面语言与输入方式独立。

**查看当前快捷键**　在「一键搞定」中修改后点 ✓ 应用，首页、「还有呢」菜单、「好喜欢」页、托盘和快写的提示立即更新。每个功能只显示当前绑定的一个组合键。空间不足时，标题栏优先保留图标，悬停仍能查看。清空绑定后按键提示消失。截图浮层内的单字母是选区操作键，和打开截图的全局快捷键分开显示。

- **窗口外观**　当前 Windows 版只使用默认矩形。外形选择、手绘、导入素描、橡皮泥布局和「捏一捏」暂时停用，旧版轮廓与布局设置仍保留。
- **模拟手动输入**　在工作台或快写按 `Ctrl+Shift+D`，或在工作台点「不让粘贴？」。30 秒内点选允许自动输入的文本框，核对目标后按当前确认键（默认 `Ctrl+5`）。单行草稿仍逐字输入。切换焦点、点 ■ 停止或按 `Ctrl+3` 可中断。已输入的部分会保留，请核对结果。
- **确认提示**　单行提示会显示当前确认键，例如「按 Ctrl+5 进行输入」。升级时，旧默认 `Ctrl+F` 只在没有明确保留旧键且 `Ctrl+5` 未被其他功能占用时迁移。已自定义或清空的按键会保留。
- **模拟输入期间截图**　按 `Ctrl+4` 可独立截图。截图期间暂停确认，返回后重新开始 30 秒确认期。若已开始输入，截完图后须回到原目标再次按确认键。目标正文或插入位置变化时不会续写，请先核对已输入的内容。
- **保留换行和空行**　多行草稿可输入到能核实的 Windows 标准多行 `Edit` 或 `RichEdit` 控件。左助将 CRLF、LF、CR、U+2028 和 U+2029 识别为换行，保留连续空行，过程中不代按回车、不改剪贴板。单行框不会接收多行草稿。密码框、只读框和无法核实的目标均拒绝输入。网页和自定义编辑器可能不支持。
- **输入限制**　模拟输入的草稿最多 4,096 个 UTF-16 代码单元，不能包含制表符或换行以外的控制字符。普通的 `Ctrl+S` 仍会保存并复制草稿。
- **自定义按键**　右击托盘图标选「一键搞定」。按名称或按键搜索，点当前组合键即可替换，点 × 清除。每个功能最多绑定一个快捷键。升级时保留原先排在第一位的组合键。可使用 Ctrl 或 Alt 加字母、数字、小键盘数字或 F1–F24（F12 除外），可叠加 Shift。保留系统编辑常用键。全局及同一窗口内的绑定不能冲突。修改或恢复默认后点 ✓ 应用。
- **快捷键冲突**　`Ctrl+1` 至 `Ctrl+4`、`Ctrl+Space`、`Ctrl+Shift+3` 和 `Ctrl+Shift+4` 是全局键，可能影响浏览器切换标签等操作。启动或开始模拟输入时，如果注册失败，弹窗会列出冲突键。选择「修改快捷键」即可换键。确认键冲突时不会输入文字，改键后需重新点击键盘图标。`Ctrl+S` 在快写和工作台保存并复制，`Ctrl+5` 仅在等待「真敲了啊」时启用。

## 隐私与退出

左助不记录全局按键。快写、草稿、历史和取词截图在内存中处理。明确选择保存 PNG 后，图片才会写入你指定的位置。Windows 偏好保存在 `%LOCALAPPDATA%\Luobi\appearance.json`，包括语言、主题、快捷键、常用清单及旧版布局设置。

录音、转写和贴图只在内存中处理，不自动保存或上传。每次转写后退出识别进程。听写偏好存放在 `%LOCALAPPDATA%\Luobi\voice.json`，新安装默认使用同级的 `Lefty Voice` 目录。旧版已配置的 `Zephyr Voice` 目录仍可使用，无需重复下载。使用「搜它」（`Ctrl+Shift+F`）会把选中文字或整份草稿交给默认浏览器，在必应搜索。保存笔记和复制都会覆盖系统剪贴板，系统或其他应用可能保留剪贴板历史。右击托盘图标选「退出并清除记录」结束运行。

## English quick start

**Léfty** is the English wordmark for 左助. The repository, download packages and executable filenames still use `Lefty`.

See the [Windows shortcuts by scope](#windows-功能名对照). In **My Faves** or **Hotkeys**, search by the current name, original name, scope or shortcut. Drag the blank space above or beside the tabs to move the window. Each command can have one shortcut or none. Click the key to replace it or × to clear it. Upgrading keeps the first shortcut.

The Windows workspace uses rounded panels and line icons and keeps the **Léfty** wordmark. The rectangular workspace resizes to fit your draft and toolbar rows. Drag the lower-right grip to resize or double-click to resume automatic sizing. Click **Make It Mine** on the toolbar, press **Ctrl+R** or use the tray menu to switch between **Light**, **Dark** and **Gray** or change the language. Shape tools and Clay layout are temporarily disabled. Existing layout settings are retained. Function windows and actions use monochrome icons. Hover for names and instructions. Screen readers retain the localized names.

Both Windows v1.3.8 builds include the x64 .NET 8 Desktop Runtime. Only Full includes offline translation. When switching from Native, save your drafts elsewhere, quit, back up the old folder and extract the new package separately. Keep all files from the same edition together.

Windows 1.3.6 removes the app uninstaller and leftover cleanup. You can reassign `Ctrl+Shift+G`. See the [historical BCU credits](docs/licenses/BCU.md).

**Windows toolbars** — Drag the fixed **Léfty** logo at the top left to move the workspace. **Tip**, **More Goodies** (…) and **Hide** (−) stay at the top right. Click the heart to open **Tip**. “Thanks! Have a lovely day!” appears on opening, independently of payment. Use ← / → to switch between the original Alipay and WeChat Pay images, or Esc to close. The panel works offline and never initiates a payment. Choose **Type for Me** to begin, select a text field in another app and use **Go for It** (Ctrl+5 by default) to confirm.

**Favorites on the toolbar** — Star a movable tool in **My Faves** and click ✓ to put it on the workspace. Unstar and apply to move an enabled tool into **More Goodies**. Dragging an icon from the menu to either toolbar adds a star. Dropping it back onto **More Goodies** removes the star and keeps the tool available. Moving icons preserves shortcuts, tray commands and installed components. **Copy Selected** is available only in recent notes. Both toolbars wrap to fit their icons. A tool dropped inside the draft snaps to the nearer toolbar. Press Esc or release outside the window to cancel.

In **More Goodies**, hold the left mouse button and sweep across names, then release. Drag a selected row to the insertion line to reorder the group, or out onto the workspace to star the group. Drag a row’s icon to move one tool directly. The menu remembers its order until you reset the icon layout.

To select multiple icons, drag a box from empty toolbar space or hold an icon for half a second and sweep across the others. Release, then drag a selected icon to move the group to either toolbar or into **More Goodies**. In the workspace, More Goodies, Hotkeys and My Faves, Ctrl+click toggles individual items, Shift+click selects a range and Ctrl+Shift+click adds a range. A plain click or Esc clears the selection.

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

**Find files on Windows** — By default, click **Where’s My File?** on the top toolbar and type part of a filename. Separate terms with spaces to require all of them. Use ↑ ↓ and Enter or double-click to show the selected file in Explorer. Lefty checks the Windows index and local folders, prioritizing common locations and skipping cloud placeholders that require a download. It shows up to 50 matches. Deep, unindexed files can be missed. It never searches file contents or launches a result.

**My Faves and Hotkeys on Windows** — Hold the left mouse button over a name and sweep across rows. The list scrolls near its edges. Release, then drag any checked row to move the group. Press Esc to leave selection mode. In **My Faves**, click a star or drag selected tools across the thin divider to add or remove stars. Linked tools update together. Click ✓ to save changes.

Confirm **Remove unused** to disable unstarred commands and their shortcuts. Removing recording may remove NAudio.Wasapi but keeps NAudio.Core for dictation. Star a tool again and click **Apply** to restore it. If a component is missing when you use a tool, click ↓ to fetch and verify it in the app. Cancel to skip that operation. Manage speech packs separately in **Voice Settings**.

**Offline translation in Windows Full** starts automatically in Quick Note and the workspace. Lefty begins processing about 450 ms after you stop typing. Mixed text defaults to English. Choose **中** for Chinese or **EN** for English. A manual switch to Chinese stays in effect while you continue editing the mixed text. Copying the translation leaves the draft unchanged. Click **What’s That Mean?** on the toolbar or in **More Goodies** to turn it off or on. Full includes the [offline models](docs/licenses/Translation.md). Lefty releases the model after about 3 seconds when neither editor has translatable input, or after about 30 idle seconds if input remains. The next translation may take longer while the model reloads.

**Lefty, your write-hand man.** Take notes in English or Chinese, dictate offline and extract text from your screen on Windows and macOS. No account is needed to write locally.

Lefty opens the **workspace** on every launch. The Windows app icon, tray icon and startup animation share the same two-eyed lightning bolt. At startup it hops, blinks and fades away in about 1.6 seconds at the center of the screen under your pointer. Start typing to skip the animation. Windows skips it when motion is disabled or high contrast is on.

On Windows, separate installations can run side by side. Open the same copy again to restore its own draft. The tray tooltip and menu show the version and edition. If Windows folds the icon into the overflow area, right-click the workspace logo and choose **Open tray menu**. Save drafts before quitting an older copy. Lefty retries busy shortcuts when it becomes the primary copy.

While Lefty is running, reopen the app or left-click its icon in the Windows system tray or macOS menu bar to bring the workspace to the front without replaying the animation. Right-click the icon for the menu.

Choose **Animated Tour** in the tray menu or **More Goodies**. Open ☰ for the lesson list. Full has 12 lessons. Lite skips translation at step 10 and has 11. Step 2 covers favorites and toolbar icons. Steps 5–6 cover dictation and steps 7–9 cover capture, markup, PNG export, scrolling and recording. The last two lessons cover typing confirmation and appearance. Use ← / → to navigate, ↻ to replay and Esc to leave the list or close the tour. Hints follow your current shortcuts. Examples never download files or start recording.

**Windows capture** · Press **Ctrl+4** to freeze the desktop. After selecting a region or while editing a finished scrolling capture, press it again to start another capture. Esc returns to the previous edit. Before selecting, press **B** to hide or show the workspace or Quick Note and refresh the frozen image. Click a window or drag across an area. **H** or **F1** toggles the toolbar. Choose **Copy Pic** (**C** or **Enter**), **Stick It Here** (**P**), **Grab Text** (**O**) or **Grab All Text** (**X**). See the [capture guide](docs/capture-tools.md). **Ctrl+Space** can still trigger an action during capture. Lefty excludes the character from captures where supported and hides it temporarily otherwise.

After selecting the area, use the dark toolbar beside the black-and-white outline to annotate in place. Choose a swatch for colored shapes, strokes, labels and arrows. Drawing ink starts red and highlighting starts gold. The tool frame stays neutral and the capture keeps its colors. Press **T**, click to start a label and drag the thin border or dotted handle to move it. Shift+Enter adds a line, Enter places the label and Esc cancels it. Press **M** and drag to apply a mosaic. For sensitive details use **Redact**. **Ctrl+Z** undoes an edit and **Ctrl+Y** restores it. Click the download icon to save the composite as a local PNG. **Ctrl+S** also works unless assigned to a capture output or global action.

After pressing **O**, click or drag across text blocks in the workspace results panel. Select additional passages in any order. Click selected blocks to deselect them. Review the text, then choose **Copy** or **Insert**.

For a [scrolling capture](docs/scroll-capture.md), press **Ctrl+Shift+4** or choose **The Long Shot** (**S**) before annotating. Leave room on the right for the preview. When the first view appears, scroll down inside the selected area. The preview grows automatically. A black-and-white dashed frame marks the latest view. Hover over the preview to auto-scroll or reselect the region. Press **Enter** once or double-click the preview to capture one last view and edit the verified continuous portion. Press **Esc** or right-click the preview to cancel. Edit directly on the finished image. Use the wheel to scroll, Ctrl+wheel to zoom, Ctrl+S to save a PNG or Ctrl+C to copy. Only **OCR in workspace** sends it to the workspace.

To [record a region](docs/recording.md), press **Ctrl+Shift+3** and drag a rectangle. In a regular snip, **R** switches modes without starting a recording. Check the live area, then press Enter once or click ● for immediate silent H.264 MP4 at 24 fps. For sound or animation, click …, choose options and click ●. The three-second countdown follows setup. Lefty offers to download and verify FFmpeg if needed. Click ■ to save in `Videos\Lefty`. Discard requires a second confirmation.

Choose **What’s New?** in the Windows tray menu or in **More Goodies**. When an update is available, click ↓ to download the ZIP. Lefty saves the matching Full or Lite ZIP directly to **Downloads** after verifying its size and SHA-256. Click the folder icon to locate it. Use the home icon to locate the current installation. Save drafts elsewhere, quit and rename the old folder as a backup. Put the extracted application back at the same path. Right-click the workspace logo to restore the tray icon or quit. Public releases download directly from GitHub. Private releases can use an authenticated GitHub CLI (`gh`) with repository access.

Extract the entire ZIP on Windows 11 x64. Open **`Lefty.exe`** in either edition. Keep `Lefty-pet.lzms` alongside it for 50 outfits and 63 actions. Right-click Lefty to choose them, or use **Ctrl+Space** to shuffle both. Lite omits translation controls, models and inference libraries. All other features are shared, including dictation with separately downloaded speech packs. For macOS 13 or later, see the [Mac guide](mac/README.md).

The seven [global shortcuts](#全局--global) are **Ctrl+1** through **Ctrl+4**, **Ctrl+Space**, **Ctrl+Shift+3** and **Ctrl+Shift+4**. If a shortcut is unavailable at launch or when starting simulated typing, the dialog lists the affected keys. Choose **Edit shortcuts** to change them. A conflict with **Go for It** prevents typing. Click the keyboard icon again after changing the shortcut. Global shortcuts can override app-specific actions such as switching browser tabs. Choose **Hotkeys** in the tray menu to change them.

1. Open the workspace, press **Ctrl+R** and select **English**, then click ✓. Use your system keyboard or IME in either interface language.
2. **Ctrl+1** shows only the Quick Note input box. Quick Note and the workspace keep separate drafts. **Ctrl+S** saves the text to recent notes and the system clipboard. An explicit save replaces existing clipboard contents, including an image or file list. Lefty retries a temporary lock briefly. If the write fails, the draft stays available and no background write follows. Paste with **Ctrl+V**. Quick Note clears and hides after saving. The workspace keeps its draft. **Esc** hides it and keeps unfinished text. Press **Ctrl+2**, scroll or use the arrow keys, then press Enter or click a note to copy it. Paste it where you need it.
3. **Ctrl+3** returns to the workspace. Edit words directly in the draft and press **Ctrl+Z** to undo. Use **Ctrl+S** to save and copy, then **Ctrl+V** to paste in another app.
4. Choose **Type for Me** in the workspace, or press **Ctrl+Shift+D** in either editor. Within 30 seconds, select a field that permits automated input, verify the destination and press your confirmation key (default **Ctrl+5**). Change focus, click ■ or press **Ctrl+3** to interrupt. Check any text already entered. The single-line hint follows your current confirmation key. An old default Ctrl+F migrates only when it was not explicitly retained and Ctrl+5 is free. A screenshot suspends confirmation. The 30-second confirmation period restarts when you return. If typing had started, confirm again in the original field. A change to its text or insertion point prevents resumption.

5. **Ctrl+W** or the **Talk to Type** microphone starts dictation. In **Voice Settings**, choose a model and a time limit of 30, 60, 120 or 300 seconds. Click ↓ next to each missing model. Choose **China mirror** (HF Mirror and GH-Proxy) or **Original source** (Hugging Face and GitHub). The download includes the shared engine if missing. Verified files import automatically. To change sources after a failure, choose again. You can also import [local files](docs/licenses/Voice.md) with the folder icon in that dialog. Click ✓ to save preferences, then press Ctrl+W to start, repeat to transcribe or press Esc to cancel. Hiding or leaving the editor stops recording and continues transcription. Check the original editor for a pending transcript if you changed the draft or moved the selection. Use Ctrl+Z to undo. Language detection is automatic. Dual mode prefers Qwen and uses Nano Q8 if only Nano is available.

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

感谢 Marcin Szeniak 和 [Bulk Crap Uninstaller](https://github.com/BCUninstaller/Bulk-Crap-Uninstaller) 的贡献者，以及 [Lertaro](https://github.com/Lertaro/Lertaro) 和 [CrispASR](https://github.com/CrispStrobe/CrispASR) 的原作者与维护者。旧版应用卸载功能曾使用 BCU 的部分代码。当前文件搜索复用 Lertaro 的部分代码，离线听写则由 CrispASR 提供支持。

Windows 使用 WPF、WinMM 录音和系统 OCR。取词首字母筛选使用 [ToolGood.Words.Pinyin](https://github.com/toolgood/ToolGood.Words.Pinyin) 3.1.0.4，模拟输入使用 [GregsStack.InputSimulatorStandard](https://github.com/GregsStack/InputSimulatorStandard) 1.3.5。两端均可按需安装[离线语音组件](docs/licenses/Voice.md)。参见[第三方许可与声明](docs/licenses/)和 [Windows SDK 许可](https://aka.ms/WinSDKLicenseURL)。
