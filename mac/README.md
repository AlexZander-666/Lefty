# 左助 · Lefty 1.3 · macOS 开发版

[公开下载的 v1.1](https://github.com/AlexZander-666/Lefty/releases/tag/v1.1) 使用旧名 `ZBW.app`，操作见 [v1.1 Mac 指南](https://github.com/AlexZander-666/Lefty/blob/v1.1/mac/README.md)。下文介绍开发版。

支持 macOS 13 及以上的 Apple 芯片与 Intel Mac。解压后从 Finder 启动 Lefty.app。开发包使用临时签名，无 Apple 开发者签名及公证，系统可能限制打开。

## 检查更新

右击菜单栏图标，选择「检查更新…」。此功能免费，仅在主动检查或下载时访问 GitHub。发现更新的正式版后，点「下载并校验」获取 Mac 通用 ZIP。文件大小和 SHA-256 与 GitHub 一致后，点「在访达中显示」即可定位文件。若「下载」中已有同名文件，请先移走或重命名。不会自动安装，退出换版前请先另存草稿。

应用内下载复用已登录的 [GitHub CLI](https://cli.github.com/)（`/opt/homebrew/bin/gh`、`/usr/local/bin/gh` 或 `/opt/local/bin/gh`）。未安装或未登录时，可点「GitHub 发布页」从浏览器下载。浏览器下载无需登录。

## 启动与工作台

每次启动都直接进入工作台，首次使用也一样。左助运行时，再次打开应用或单击菜单栏图标会将工作台带到前台。右击图标可打开菜单。

从完全退出状态启动时，鼠标所在屏幕中央会出现一次银白色标志。它用 1.6 秒淡入、掠过一道银光并淡出。可以直接在工作台打字或按快捷键跳过。开启系统「减弱动态效果」后不播放。切换到其他应用会取消启动动画，左助不会自动切回前台。

想看演示时，右击菜单栏图标选择「新手教程」，或在工作台点「更多」→「新手教程」。用 ← / → 翻页，底部语言按钮可切换中英文。点「跳过」或按 Esc 关闭。

Mac 教程共 9 步。第 3 步介绍工作台布局和窗口缩放，第 5 步演示语音模型下载与校验，第 6–7 步演示截图工具栏、系统录屏和取词。演示只用示例数据，不下载模型、申请权限或开始录制。

## 快写和最近记录

按 Control+1 会收起工作台，只打开快写输入框。也可以右击菜单栏图标选择「快写」。系统开启「减少透明度」时会使用实色底。快写、工作台草稿互相独立，切换时各自保留。

- 在快写或工作台按 Control+S「保存并复制」，原文会进入本次运行的最近记录并覆盖系统剪贴板。到目标输入框按 ⌘V 即可粘贴，左助不会代按粘贴或回车。快写保存后清空并收起，工作台保留原稿。系统和其他应用可能在退出后保留剪贴板内容。每条最多 32,767 个 UTF-16 单元。空白或过长的记录会提示修改。Esc 只收起，下一次可续写。
- Control+2 打开最近记录。滚轮或上下键逐条选择，按回车或点按记录复制并收起。到目标输入框自行粘贴。复制会覆盖剪贴板，左助不会自动写入或发送。
- 所有用户均可保留最近 50 条，超限会移除最早的记录。点「清空」确认删除历史。
- 点快写左侧图标也能保存并复制，即使没有分配保存快捷键。若已移除「保存并复制」，请先从「常用功能与快捷键」恢复。
- 菜单和工具按钮在名称旁显示首个可用快捷键。将指针停在图标或菜单项上可查看全部组合。点工作台齿轮进入「常用功能与快捷键」，修改、移除或恢复默认后点「应用」，已打开的工作台和快写会同步更新。截图模式中的单字母键只在相应界面生效。Control 加数字可能与系统切换桌面等操作冲突，左助不会修改系统设置。注册失败的组合标记为 ⚠︎，功能仍可点按。自定义方案与现有注册冲突时会保留原方案。

## 常用功能与快捷键（免费）

工作台标志右侧默认是「语言与主题」、置顶和「常用功能与快捷键」。点实心图钉可取消置顶。长按图标约半秒，拖到同一区域的另一图标上松开，即可调整顺序。顶部和底部常用区分别排序，松开后自动记住，按 Esc 取消。手绘轮廓上的图标可长按后直接拖到新位置。

点标志旁的齿轮或右击菜单栏图标进入「常用功能与快捷键」。左侧勾选常用功能，点名称再用「前移」「后移」排序，点「应用」。工作台左下角显示常用图标，悬停可查看名称，放不下的收进下拉菜单。「复制草稿」可从更多菜单使用，也可加入常用。快写、最近记录、回改和截图结果的子功能保留在对应窗口，勾选子功能会带上所属入口，取消父项会同时取消其子项。

「更多」列出「离线听写设置」「新手教程」「检查更新」「恢复默认外观」等工具，加入常用后会排到菜单上方。显示或收起工作台、保存并复制仍可使用各自的快捷键。截图和录屏工具共用一个截图图标。若已移除截图但保留了录屏等工具，点图标会列出仍启用的工具。

在「语言与主题」中画出闭合轮廓，再拖动边缘圆点捏形，松手后可撤销。应用后，常用按钮自动分布到书写区外的可用空间。按住 Option 拖动图标调整位置，按住 Option 双击取消该定位。在「常用功能与快捷键」点「重排按钮」清空定位，或取消「按钮贴合手绘轮廓」恢复普通工具栏，然后点「应用」。空间不足或展开面板时自动使用普通布局。开启系统「减弱动态效果」后不播放回弹。

- 点功能名称，在右侧添加任意多组不同的快捷键，点「−」可逐组移除，允许全部清空。至少选择 Ctrl、Option 或 Cmd 之一，可叠加 Shift，支持字母、数字和 F1 至 F20。默认组合见下文。全局键按美式键位注册，其他组合按标明的窗口生效。系统编辑键、Esc、记录列表回车和鼠标手势仍保留原用途。模拟键盘输入快捷键只开启原有流程，仍需核对目标和确认输入。
- 仅取消勾选并应用会从常用区移除入口。要停用所有未勾选工具，点「移除不常用」。看到「这样会移除所有‘常用功能’以外的所有功能哦」后，点「确认移除」会立即保存并生效。取消不会改变当前配置。停用的入口从工作台和菜单栏菜单移除，快捷键停止响应。菜单栏左击、基础编辑、窗口收起、设置、退出和恢复入口始终保留。移除前请先保存仍需使用的截图或编辑预览。
- 选择已移除功能，点「重新添加」即可离线恢复该项。也可勾选多项并应用，或点「恢复全部功能」保留自定义键并恢复所有工具。「恢复默认」会重置快捷键和常用列表，需再点「应用」。草稿和最近记录仍仅在本次运行期间保留。
- 内置工具与签名应用一同分发。移除会停用有关入口和快捷键，减少控件及部分监听，不会缩小应用包或删除语音文件。需要释放模型占用的磁盘空间时，从同一窗口进入「管理语音包」，在已安装列表中选中文件，点「删除…」并确认。以后可在此选择模型并「下载并校验」或导入本地包。移除听写后仍可管理语音文件。
- 快写和历史仅在内存中保留。退出即清除，请先把需要长期保留的文字复制到文档。

## 工作台

- 使用手绘轮廓时，外圈已容纳的图标不会在内栏重复。工作台按剩余图标与正文调整空间，所有图标都在外圈时内栏自动收起，拖出文字按钮移至右上方。
- 常用图标增多时，工作台会先加宽，再换行。写长文时会随排版增高，删减后自动收紧。达到屏幕可用空间上限后，正文可滚动，余下图标收进下拉菜单。
- 拖动书写区右下角的双向箭头可固定本次运行的大小。圆角窗口可分别调整宽高，异形窗口沿原轮廓等比缩放。回改或取词需要更大空间时会临时展开。双击箭头恢复自动调整，重新启动也会恢复自动模式。
- 按 Control+3 唤起或收起工作台。也可从快写按 Control+Q 进入工作台。输入文字请使用系统输入法。
- 快写和工作台都可按 Control+E 回改、Control+D 仅复制当前草稿、Control+F 打开模拟输入确认。快写回改时按 Esc 关闭回改面板，两份草稿互不覆盖。Control+4 启动框选识别，需允许屏幕录制。可直接置顶原图或复制截图，识别完成后可复制全文。最多同时置顶 5 张图。拖动移动，滚轮缩放，双击切换缩略，Esc 关闭，⌘C 复制，⇧⌘C 复制成功后关闭。退出后不保留贴图。
- 复制或拖放到目标应用。「拖出文字」会跳过开头的空行，保留正文缩进、段落和结尾，原稿保持不变。单行模拟输入需辅助功能权限。先选择普通可编辑文本框，再点确认输入。切换焦点可中止。请只在有权输入且允许自动输入的场景使用，并核对结果。
- 在快写或工作台按 Control+R 切换简体中文或 English 界面、明亮 / 暗黑 / 米白主题及预设轮廓。还可以手绘轮廓或导入素描。选择本地图片时请使用纯色背景、清晰闭合的外轮廓。升级时恢复旧版暂存的自定义轮廓，并沿用当前主题和语言。
- 以上组合用的是 Control（⌃）。复制、粘贴、撤销等系统编辑操作仍用 Command（⌘）。旧版自定义键优先，若占用了新加入的窗口快捷键，可以从菜单或按钮使用对应功能。

## 截图与录屏

点工作台的「截图」或按 **Control+4** 启动截图。右下角可以切换框选、窗口、整屏、延时、长图和录屏，点「工具」可录制动图、操作剪贴板、整理贴图或打开画板。下列字母只在截图会话中使用，已移除的工具不会响应。操作按美式键位识别，无需持续按住 Control。

| 阶段 | 按键与操作 |
|---|---|
| 拖动前 | A 框选、W 点窗口、F 点显示器、D 切换 3 秒延时、S 或 L 长图、R 打开系统录屏控件 |
| 普通框选松开后 | 拖动框内移动，拖动四边或四角调整大小，在框外重新画框。按回车或双击框内确认，Esc 或右击取消 |
| 截图结果 | C 或回车复制图片、P 贴图、E 标注、O 进入取词搜索、S 存储 PNG、T 识别表格、Q 只查看二维码、L 向下续接 |

选择长图后拖出首屏范围，在 3 秒内向下滚动并保留重叠内容。截图结果面板还支持 ⌘C、⌘T、⌘S 或相应的 Control 组合。点入草稿或搜索框后，单字母恢复输入，Control+S 在编辑器中保存并复制文字。Esc 退出当前截图或结果，二维码只显示文本。

- 按 Control+4 后拖动框选，按住 ⌥ 点窗口可截取它在当前显示器上的可见区域，画面可能包含遮挡物。⌘ 点按截取整个显示器。松开鼠标时按住 ⇧ 可延时 3 秒，选择中按 Esc 或右键取消。文字及二维码用本机 Vision 识别，二维码内容作为文字显示，不主动打开链接。
- 在结果面板点「编辑 ▾」→「标注、拼接与导出」。可添加箭头、形状、画笔、文字、序号和高亮，也能裁剪、取原图颜色或打码。模糊和马赛克仍可能泄露信息，敏感处请用「实心遮挡」。⌘Z 撤销，⇧⌘Z 重做。复制和存储输出合成图。点「应用并识别」替换面板里的原图并重新识别，点「取消」保留原图。
- 「拼接」会把剪贴板图片接到当前编辑结果下方或右侧并重新识别。结果面板的「编辑 ▾」也能把图片等分为两张贴图，需留出两个空位。
- 只框选表格，点「编辑 ▾」→「识别表格 · Markdown」。本机 Vision 需将每个单行单元格识别为独立文字框，至少两行两列，行列须对齐且无空缺。首行用作表头，结果以纯文本预览，核对后点「插入完整 Markdown 表格」或「复制全文」。无法可靠区分行列时保留原结果。可在「编辑 ▾」中返回文字识别。
- 滚动长图请先框选不含固定栏的区域，点「编辑 ▾」→「向下滚动，3 秒后续接」。面板收起后，在原窗口向下滚动一次，保留约三分之一重叠区域。左助在 3 秒后对同一位置取图并匹配，期间请勿切换页面或窗口。可多次续接。重复白边不会单独构成第二个有效匹配。左助会核对重叠区全部像素，重复正文、动画、重绘变化、重叠不足或超出 2400 万像素上限时可能无法拼接，原图仍可使用。
- 右击菜单栏图标打开「截图与录屏」，可整理贴图、置顶剪贴板图片或短文字、编辑已复制的 PNG/TIFF 图片、打开画板。只有主动点按相应命令才读取剪贴板。复制会写入系统剪贴板，系统或其他软件可能保留内容。
- 选录制 GIF 或 APNG 后框选，开始最长 5 秒的无声录制。长边最大 960 像素，最多 20 帧。点菜单栏中红色倒计时可取消。APNG 使用 .png 扩展名。截图与动图在内存中处理，仅确认存储才导出。拍摄前请清理敏感内容。
- 需要视频或麦克风时选「打开系统录屏工具」，由 macOS 的「截屏」工具控制录制。先在「选项」核对音频和保存位置，再点「录制」。音频选项因系统版本而异。系统录屏工具有自己的自动保存设置，可能将视频存到桌面。

## 离线听写

- 在快写或工作台点麦克风，或按 **⌃W**。缺少语音包时先打开「离线听写」，也可右击菜单栏图标打开。下载会连接 GitHub 和 Hugging Face。支持在本次下载中暂停和继续，关闭并取消会丢弃未完成的文件。也可导入对应架构的原始 tar.gz 与 GGUF 文件。文件须与应用内清单完全一致。
- 中文推荐默认的 Qwen3-ASR 0.6B Q4（约 669 MB），英文推荐 Transcribe 2 Nano Q8（约 504 MB）。点模型旁的「浏览器下载」可单独下载 GGUF，再点「导入文件…」校验。点「下载并校验」可补齐引擎。双模型模式的「英语」使用 Nano Q8，「自动识别」和「中文」使用 Qwen。旧版的其他 Transcribe 2 选择会切换到 Nano Q8，原文件保留在原目录。
- 安装后再次点麦克风开始录音，首次需允许麦克风权限。再点一次结束并转写，最长 60 秒。Esc 或切换窗口可取消。识别只在本机进行，插入原草稿，选择位置发生变化时先核对。⌘Z 可撤销。录音不写入文件，不自动写入其他软件。
- 语音设置自动保存，默认目录为 `~/Library/Application Support/Luobi/Voice`。选择新的存放位置后，语音包放在 `Lefty Voice` 子目录。升级会沿用已选目录，换目录不会自动搬移旧文件。退出后已安装的语音包保留，可从设置删除。

## English

On macOS 13 or later, unzip the archive and open `Lefty.app` in Finder. This preview is ad hoc signed and has not been notarized. macOS may prevent it from opening.

Right-click the menu bar icon and choose **Check for Updates…**. With a signed-in GitHub CLI, choose **Download & Verify** to save the universal ZIP in Downloads after size and SHA-256 checks. Without the CLI, choose **GitHub Releases** to download in your browser. Browser downloads require no sign-in. Installation is manual. Save your notes before quitting.

Lefty opens directly in the workspace, including on first use. Click the menu bar icon or reopen Lefty to bring the workspace to the front. Right-click the icon for options.

On a cold launch, a silver logo fades in, catches the light and fades out over 1.6 seconds at the center of the display under the pointer. Start typing in the workspace or use a shortcut to skip it. Reduce Motion disables the animation. Switching to another app cancels it and leaves focus there.

To watch the nine-step Mac tour, right-click the menu bar icon and choose **Getting Started**, or choose **More → Getting Started** in the workspace. Step 3 shows the workspace layout and resizing. Step 5 covers voice downloads and verification. Steps 6–7 show the capture toolbar, macOS recording controls and text recognition. Use ← / → to navigate and Esc to close. The examples never request permissions, download models or start recording.

Press Control+1 to hide the workspace and show only Quick Note. You can also right-click the menu bar icon and choose **Quick Note**. Switching preserves each draft separately. Control+S saves the exact text to Recent Notes and replaces the system clipboard in either editor. Paste with ⌘V in the destination. The workspace keeps its draft. Quick Note clears and hides. Each note can contain up to 32,767 UTF-16 units. Other apps may keep clipboard contents after you quit. Esc hides unfinished text. Press Control+2 for recent notes, then scroll or use ↑ and ↓. Click a note or press Return to copy it. Paste it yourself.

### Favorites & Shortcuts (free)

Menus and tool buttons show the first available shortcut beside the action. Hover over an icon or menu item to see all its bindings. Use the gear to open **Favorites & Shortcuts**. Click **Apply** after changing, clearing or resetting keys to refresh the workspace and Quick Note immediately. Capture letters work only in the relevant capture view. A ⚠︎ marks a shortcut that could not be registered. You can still click the action.

Language & Theme, Pin Window and Favorites & Shortcuts appear beside the workspace logo by default. Click the filled pin to unpin the window. Hold an icon for about half a second, then drag it onto another icon in the same group. The header and favorites keep their own order. Release to save or press Esc to cancel. On custom outlines, hold and drag a button to place it.

Dictation Settings, Getting Started, Check for Updates and Reset Appearance appear in More. Adding them to Favorites moves them up in the menu. Toggle Workspace and Save & Copy keep their shortcuts. Capture and recording tools share a single Capture icon. If you remove Capture and keep related tools, the icon opens a list of the remaining tools.

Icons placed in the outer shape do not repeat in the toolbar. Only the remaining icons affect toolbar sizing. When all fit outside, the toolbar collapses and Drag Text moves to the top right.

The workspace widens and wraps favorite icons as needed. It grows with longer drafts and shrinks after edits. Text scrolls and extra icons move into the overflow menu when space runs out. Drag the double arrow at the lower right of the writing area to set a size for this session. Rounded windows resize on each axis. Other outlines keep their proportions. Tool panels can temporarily expand the workspace. Double-click the arrow or relaunch to restore automatic sizing.

Pull the dots on a hand-drawn outline in Language & Theme. After applying, favorites fill available space around the editor. Option-drag a button to reposition it, or Option-double-click it to reset. Choose Reset Positions or turn off Fit buttons to custom shapes and apply to return to automatic placement or the regular toolbar. Reduce Motion disables spring feedback. Hover over an icon for its name. Copy Draft is available from More or as a favorite.

Open **Favorites & Shortcuts** from the gear beside the logo or by right-clicking the menu bar icon. Check your favorites, select a name to move it up or down, then click Apply. Extra tools appear in the overflow menu. Quick Note and Recent Notes actions stay in their own windows. Selecting one adds its parent. Removing the parent also removes those selections.

- Select a tool to add or remove shortcuts. Each tool can have multiple distinct bindings or none. Choose Ctrl, Option or Cmd with a letter, number or F1–F20. Shift is optional. Global keys use US key positions. Other shortcuts work only in the indicated windows. Keyboard navigation, standard editing and gestures keep their normal behavior. Click the icon at the left of Quick Note to save and copy without a shortcut. Simulate Typing still requires destination verification and confirmation.
- Uncheck an item and apply to unpin it. To disable everything outside Favorites, click **Remove Unused** and confirm. This applies the current selection, removes the corresponding menu entries and releases disabled shortcuts. Click Cancel to keep the active configuration. Save any important capture or editing preview first. Basic editing, window controls, the menu bar route to the workspace, settings, recovery and quit remain available.
- Select a removed tool and click **Reinstall Tool** to restore it offline. Check several items and apply, or choose **Restore All Tools** to reactivate everything while keeping your shortcuts. **Restore Defaults** resets favorites and bindings after you apply. Lefty keeps previous bindings if new shortcut registration fails. Check for macOS desktop shortcut conflicts.
- Bundled tools are part of the signed app. Removing them reduces controls and active shortcuts while preserving the app bundle, session drafts and speech files. For disk space, open **Speech Files** here, select an installed file, choose **Delete** and confirm. Use **Download & Verify** or **Import File** to reinstall a model, even if dictation was removed.

All features are free. The latest 50 notes stay in memory until you clear the list or quit. The separate workspace draft is lost when you quit.

Press Control+R and select English to change the interface. You can draw an outline or import a sketch. Control+3 opens the workspace. In Quick Note, press Control+Q for the workspace. Type with the system keyboard or IME. In either editor, use Control+E for revision, Control+D to copy the current draft, Control+F to begin the typing confirmation process and Control+4 for local OCR. Esc closes revision. The two drafts stay separate. Standard editing commands still use Command. Copy or drag your draft into the destination. Drag Text skips leading blank lines and preserves indentation. Simulated typing requires Accessibility permission and an editable non-password field.

Press Control+W in either editor to set up offline dictation. Qwen3-ASR 0.6B Q4 is recommended for Chinese and Transcribe 2 Nano Q8 for English. Choose Browser download next to a model, then Import File to verify it. Download & Verify also installs the local engine. Older Transcribe 2 selections switch to Nano Q8 without deleting files. Use Control+W to start and stop recording. Allow microphone access when prompted. Each clip is limited to one minute. Press Esc to cancel or Command+Z to undo an insertion. With Control+4 you can also pin or copy the image before text recognition finishes. Double-click a pin to shrink or restore it. Shift+Command+C copies and closes it on success.

### Capture & Record

Click **Capture** or press **Control+4**, then release Control. Use the bottom-right controls to choose a capture mode, or open Tools for GIF, APNG, clipboard, pin and whiteboard actions. Before selecting, use A for an area, W for a window, F for a display, D to toggle a three-second delay, S or L for a scrolling capture, or R for macOS recording controls. For a scrolling capture, select the first area, then scroll down within three seconds and keep some overlap.

After drawing an area, drag inside to move it, drag any edge or corner to resize it, or drag outside to redraw. Press Return or double-click inside to capture.

In the focused capture results, C or Return copies the image, P pins it, E opens annotation, O focuses text search, S saves a PNG, T reads a table, Q shows QR text only and L extends the captured area. Command or Control with C, T or S also copies, pins or saves the image. Disabled tools stay inactive. Letter shortcuts stop when you focus a text field or leave capture. In an editor, Control+S saves and copies text.

- After Control+4, drag a region, Option-click a window’s visible bounds on the current display, or Command-click the whole display. Hold Shift when releasing the mouse for a three-second delay. Esc or right-click cancels selection. Vision reads text and QR codes locally. QR results are plain text.
- Choose **Edit → Annotate, stitch & export**. Add shapes, arrows, steps or text, highlight, crop or sample a color. Use **Redact** for private details, as blur and mosaic can expose information. ⌘Z undoes and ⇧⌘Z redoes. Copy or save a flattened PNG. **Apply & OCR** replaces the capture and reads it again. **Stitch** appends a copied PNG or TIFF below or to the right and reads the result. Cancel keeps the original. The Edit menu also splits the image into two pins.
- For scrolling captures, exclude fixed bars. Choose **Edit → Scroll down to stitch in 3 seconds** and scroll once, leaving about one third of the original visible. The same screen area is captured after three seconds. Stay on that page. Repeat as needed. Lefty checks every overlapping pixel and ignores competing matches made of blank margins alone. Ambiguous or changed overlaps and results over 24 megapixels leave the previous image intact.
- Select just the table and choose **Edit → Read Table · Markdown**. Local Vision must detect one text box per single-line cell, with at least two aligned rows and columns and no missing cells. The first row becomes the header. Review the plain text before choosing **Insert Markdown table** or **Copy Text**. Ambiguous layouts preserve your previous results. Choose **Edit → Return to Text Recognition** to run ordinary OCR again.
- Right-click the menu bar icon and choose **Capture & Record** to arrange pins, pin copied text or images, edit a clipboard image or open the whiteboard. Clipboard access is manual. Other apps may retain copied data. ⌘C copies a pin.
- Choose GIF or APNG, then select an area to record a silent loop of up to five seconds, 20 frames and 960 pixels on the longer side. Click the red timer in the menu bar to cancel. APNG uses the .png extension. Images and loops remain in memory until you explicitly export them. For video, **Open macOS Recording Controls** opens Apple’s Screenshot app. Check audio options and the automatic save location before recording.

## 构建与本地数据

所有功能均可免费使用。退出前请保存重要文字。草稿不写入磁盘。外观和快捷键偏好保存在本机。当前为独立草稿工具，使用系统输入法。Windows 专有的双光标和跨进程写入逻辑不适用于 Mac。

快写复用 AppKit 的 [NSVisualEffectView](https://developer.apple.com/documentation/appkit/nsvisualeffectview) 和 NSPanel。调研了 [FloatingFilter](https://github.com/CleanCocoa/FloatingFilter) 的面板交互，原生控件可直接满足语言、键盘和系统透明度偏好，无需打包第三方显示框架。快写面板在首次打开快写或最近记录时加载。

工作台为无边框面板。参考 [NSWindowStyles](https://github.com/lukakerr/NSWindowStyles) 的原生工具栏示例（Apache-2.0），标准标题栏难以兼顾手绘轮廓和底部换行图标，因此沿用现有按钮和 AppKit [局部拖动事件](https://developer.apple.com/documentation/appkit/nsresponder/mousedragged(with:))。排序仅在本机保存命令顺序和轮廓位置，截图框调整只保留当前选择的坐标，不增加外部依赖或全局鼠标监听。

截图功能参考 [Snow Shot](https://github.com/mg-chao/snow-shot) 的交互。Mac 端延续 AppKit 和 ScreenCaptureKit，使用 [Vision](https://developer.apple.com/documentation/vision/vndetectbarcodesrequest) 识别二维码，Core Image 生成效果，[Image I/O](https://developer.apple.com/documentation/imageio/cgimagedestination) 编码动图，[系统截屏工具](https://support.apple.com/en-us/102618) 处理视频。沿用 macOS 13 目标，未复制 Snow Shot 的源码或资源，未增添 Qt、Rust 或其他运行时。

快捷键参考 [KeyboardShortcuts](https://github.com/sindresorhus/KeyboardShortcuts) 和 [HotKey](https://github.com/soffes/HotKey) 的原生快捷键机制，二者均为 MIT 许可。截图交互参考 [PixPin 快速上手](https://pixpin.cn/docs/getting-started/quick-start) 的分阶段操作。沿用项目已有的 Carbon 注册和 AppKit 控件，可复用注册失败回滚及旧版设置迁移，无新增库、网络依赖或全局键盘监听。

源码仓库根目录执行 `bash scripts/package-mac.sh` 可构建通用应用，需 Xcode 命令行工具。脚本校验两个架构和签名并解压运行自测。应用包的 Resources 内含 voice.json 和 Voice.md 语音组件说明。
