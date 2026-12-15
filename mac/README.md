# 纸波纹 · Zephyr 1.3 · macOS 预览版

支持 macOS 13 及以上的 Apple 芯片与 Intel Mac。解压后从 Finder 启动 ZBW.app。开发包使用临时签名，无 Apple 开发者签名及公证，系统可能限制打开。

## 检查更新

右击菜单栏图标，选择「检查更新…」。此功能免费，仅在主动检查或下载时访问 GitHub。发现更新的正式版后，点「下载并校验」获取 Mac 通用 ZIP。文件大小和 SHA-256 与 GitHub 一致后，点「在访达中显示」即可定位文件。若「下载」中已有同名文件，请先移走或重命名。不会自动安装，退出换版前请先另存草稿。

应用内下载复用已登录的 [GitHub CLI](https://cli.github.com/)（`/opt/homebrew/bin/gh`、`/usr/local/bin/gh` 或 `/opt/local/bin/gh`）。未安装或未登录时，可点「GitHub 发布页」从浏览器下载。两种方式都需要账号有权访问私有仓库。

## 快写和最近记录

从完全退出状态启动时，鼠标所在屏幕中央会出现一次银白色标志。它用 1.6 秒淡入、掠过一道银光并淡出。可以直接打字或按快捷键跳过。开启系统「减弱动态效果」后不播放。切换到其他应用会取消启动动画，纸波纹不会自动切回前台。

首次使用时会自动显示「新手教程」。点「下一步」继续，用 ← / → 翻页，底部语言按钮可切换中英文。点「跳过」或按 Esc 可直接开始快写。右击菜单栏图标，或在工作台点「更多」→「新手教程」即可重看。演示只使用示例文字。

再次打开应用、左击菜单栏图标或按 Control+1 即可在毛玻璃输入框中写字。系统开启「减少透明度」时会使用实色底。快写、工作台草稿互相独立。

- 按 Control+S 将快写存到本次运行的最近记录，清空并隐藏快写框。每条最多 32,767 个 UTF-16 单元。空白或过长的记录会提示修改。Esc 只收起，下一次可续写。
- Control+2 打开最近记录。滚轮或上下键逐条选择，按回车或点按记录复制并收起。到目标输入框自行粘贴。复制会覆盖剪贴板，纸波纹不会自动写入或发送。
- 所有用户均可保留最近 50 条，超限会移除最早的记录。点「清空」确认删除历史。
- 右击菜单栏图标选择「快捷键…」，可分别自定义快写、最近记录、工作台、屏幕取词、听写和快写内保存。任选 Ctrl、Option 或 Cmd，可叠加 Shift，再选字母或数字。点击「应用」保存，点击「恢复默认」后仍需应用。保存键仅在快写框中生效。快捷键按美式键位注册。
- Control 加数字可能与系统切换桌面等操作冲突，纸波纹不会修改系统设置。启动时不可用的键会在菜单标记，仍可点按对应菜单项。自定义方案与现有注册冲突时会保留原方案。
- 快写和历史仅在内存中保留。退出即清除，请先把需要长期保留的文字复制到文档。

## 工作台

- 按 Control+3 唤起工作台。也可从快写按 Control+Q 进入工作台。输入文字请使用系统输入法。
- 按 Control+R 回改。Control+4 启动框选识别，需允许屏幕录制。可直接置顶原图或复制截图，识别完成后可复制全文。最多同时置顶 5 张图。拖动移动，滚轮缩放，双击切换缩略，Esc 关闭，⌘C 复制，⇧⌘C 复制成功后关闭。退出后不保留贴图。
- 复制或拖放到目标应用。单行模拟输入需辅助功能权限。先选择普通可编辑文本框，再点确认输入。切换焦点可中止。请只在有权输入且允许自动输入的场景使用，并核对结果。
- 在快写或工作台按 Control+W 切换简体中文或 English 界面、明亮 / 暗黑 / 米白主题及预设轮廓。还可以自定义强调色、手绘轮廓和导入素描。选择本地图片时请使用纯色背景、清晰闭合的外轮廓。升级时恢复旧版暂存的自定义颜色和轮廓，并沿用当前主题和语言。
- 以上组合用的是 Control（⌃）。复制、粘贴、撤销等系统编辑操作仍用 Command（⌘）。旧版自定义键优先，若占用了新加入的窗口快捷键，可以从菜单或按钮使用对应功能。

## 截图与录屏

- 按 Control+4 后拖动框选，按住 ⌥ 点窗口可截取它在当前显示器上的可见区域，画面可能包含遮挡物。⌘ 点按截取整个显示器。松开鼠标时按住 ⇧ 可延时 3 秒，选择中按 Esc 或右键取消。文字及二维码用本机 Vision 识别，二维码内容作为文字显示，不主动打开链接。
- 在结果面板点「编辑 ▾」→「标注、拼接与导出」。可添加箭头、形状、画笔、文字、序号和高亮，也能裁剪、取原图颜色或打码。模糊和马赛克仍可能泄露信息，敏感处请用「实心遮挡」。⌘Z 撤销，⇧⌘Z 重做。复制和存储输出合成图。点「应用并识别」替换面板里的原图并重新识别，点「取消」保留原图。
- 「拼接」会把剪贴板图片接到当前编辑结果下方或右侧并重新识别。结果面板的「编辑 ▾」也能把图片等分为两张贴图，需留出两个空位。
- 只框选表格，点「编辑 ▾」→「识别表格 · Markdown」。本机 Vision 需将每个单行单元格识别为独立文字框，至少两行两列，行列须对齐且无空缺。首行用作表头，结果以纯文本预览，核对后点「插入完整 Markdown 表格」或「复制全文」。无法可靠区分行列时保留原结果。可在「编辑 ▾」中返回文字识别。
- 滚动长图请先框选不含固定栏的区域，点「编辑 ▾」→「向下滚动，3 秒后续接」。面板收起后，在原窗口向下滚动一次，保留约三分之一重叠区域。纸波纹在 3 秒后对同一位置取图并匹配，期间请勿切换页面或窗口。可多次续接。重复行、动画、重叠不足或超出 2400 万像素上限时可能无法拼接，原图仍可使用。
- 右击菜单栏图标打开「截图与录屏」，可整理贴图、置顶剪贴板图片或短文字、编辑已复制的 PNG/TIFF 图片、打开画板。只有主动点按相应命令才读取剪贴板。复制会写入系统剪贴板，系统或其他软件可能保留内容。
- 选录制 GIF 或 APNG 后框选，开始最长 5 秒的无声录制。长边最大 960 像素，最多 20 帧。点菜单栏中红色倒计时可取消。APNG 使用 .png 扩展名。截图与动图在内存中处理，仅确认存储才导出。拍摄前请清理敏感内容。
- 需要视频或麦克风时选「打开系统录屏工具」，由 macOS 的「截屏」工具控制录制。先在「选项」核对音频和保存位置，再点「录制」。音频选项因系统版本而异。系统录屏工具有自己的自动保存设置，可能将视频存到桌面。

## 离线听写

- 在快写或工作台点麦克风，或按 **⌃⇧A**。缺少语音包时先打开「离线听写」，也可右击菜单栏图标打开。下载会连接 GitHub 和 Hugging Face。支持在本次下载中暂停和继续，关闭并取消会丢弃未完成的文件。也可导入对应架构的原始 tar.gz 与 GGUF 文件。文件须与应用内清单完全一致。
- 默认 Qwen3-ASR 0.6B Q4 约 669 MB，轻量版 Transcribe 2 Nano Q5 约 339 MB。两者都支持中英文。双模型模式的「英文」使用 Nano Q8，「自动」和「中文」使用 Qwen。另可选择 Transcribe 2 2B Q4。
- 安装后再次点麦克风开始录音，首次需允许麦克风权限。再点一次结束并转写，最长 60 秒。Esc 或切换窗口可取消。识别只在本机进行，插入原草稿，选择位置发生变化时先核对。⌘Z 可撤销。录音不写入文件，不自动写入其他软件。
- 语音设置自动保存，默认目录为 `~/Library/Application Support/Luobi/Voice`。换目录不会自动搬移旧文件。退出后已安装的语音包保留，可从设置删除。

## English

Right-click the menu bar icon and choose **Check for Updates…**. With a signed-in GitHub CLI, choose **Download & Verify** to save the universal ZIP in Downloads after size and SHA-256 checks. Without the CLI, choose **GitHub Releases** to download in your browser. Both options require access to the private repository. Installation is manual. Save your notes before quitting.

On a cold launch, a silver logo fades in, catches the light and fades out over 1.6 seconds at the center of the display under the pointer. Start typing or use a shortcut to skip it. Reduce Motion disables the animation. Switching to another app cancels it and leaves focus there.

The animated tour opens on first use. Use the arrow keys to move between steps. Choose Skip or press Esc to start writing. Reopen Getting Started from the menu bar icon’s right-click menu or More in the workspace.

Open Quick Note with Control+1 or click the menu bar icon. Control+S saves up to 32,767 UTF-16 units to memory and hides the editor. Esc hides unfinished text. Press Control+2 for recent notes, then scroll or use ↑ and ↓. Click a note or press Return to copy it. Paste it yourself.

Right-click the menu bar icon and choose Keyboard Shortcuts to change any of the four global shortcuts or the local Save and Dictate keys. Combine Ctrl, Option or Cmd with a letter or number. Shift is optional. Click Apply to save changes or confirm restored defaults. Check for conflicts with macOS desktop shortcuts. Zephyr leaves system shortcuts unchanged and keeps your previous bindings if registration fails.

All features are free. The latest 50 notes stay in memory until you clear the list or quit. The separate workspace draft is lost when you quit.

Press Control+W and select English to change the interface. You can customize colors, draw an outline or import a sketch. Control+3 opens the workspace. In Quick Note, press Control+Q for the workspace. Type with the system keyboard or IME. Use Control+R for revision and Control+4 for local OCR. Standard editing commands still use Command. Copy or drag your draft into the destination. Simulated typing requires Accessibility permission and an editable non-password field.

Press Control+Shift+A in either editor to set up offline dictation. Download or import the matching engine and model, then use the shortcut to start and stop recording. Allow microphone access when prompted. Each clip is limited to one minute. Press Esc to cancel or Command+Z to undo an insertion. With Control+4 you can also pin or copy the image before text recognition finishes. Double-click a pin to shrink or restore it. Shift+Command+C copies and closes it on success.

### Capture & Record

- After Control+4, drag a region, Option-click a window’s visible bounds on the current display, or Command-click the whole display. Hold Shift when releasing the mouse for a three-second delay. Esc or right-click cancels selection. Vision reads text and QR codes locally. QR results are plain text.
- Choose **Edit → Annotate, stitch & export**. Add shapes, arrows, steps or text, highlight, crop or sample a color. Use **Redact** for private details, as blur and mosaic can expose information. ⌘Z undoes and ⇧⌘Z redoes. Copy or save a flattened PNG. **Apply & OCR** replaces the capture and reads it again. **Stitch** appends a copied PNG or TIFF below or to the right and reads the result. Cancel keeps the original. The Edit menu also splits the image into two pins.
- For scrolling captures, exclude fixed bars. Choose **Edit → Scroll down to stitch in 3 seconds** and scroll once, leaving about one third of the original visible. The same screen area is captured after three seconds. Stay on that page. Repeat as needed. Ambiguous overlaps or results over 24 megapixels leave the previous image intact.
- Select just the table and choose **Edit → Read Table · Markdown**. Local Vision must detect one text box per single-line cell, with at least two aligned rows and columns and no missing cells. The first row becomes the header. Review the plain text before choosing **Insert Markdown table** or **Copy Text**. Ambiguous layouts preserve your previous results. Choose **Edit → Return to Text Recognition** to run ordinary OCR again.
- Right-click the menu bar icon and choose **Capture & Record** to arrange pins, pin copied text or images, edit a clipboard image or open the whiteboard. Clipboard access is manual. Other apps may retain copied data. ⌘C copies a pin.
- Choose GIF or APNG, then select an area to record a silent loop of up to five seconds, 20 frames and 960 pixels on the longer side. Click the red timer in the menu bar to cancel. APNG uses the .png extension. Images and loops remain in memory until you explicitly export them. For video, **Open macOS Recording Controls** opens Apple’s Screenshot app. Check audio options and the automatic save location before recording.

## 构建与本地数据

所有功能均可免费使用。退出前请保存重要文字。草稿不写入磁盘。外观、快捷键偏好和是否关闭过教程保存在本机。当前为独立草稿工具，使用系统输入法。Windows 专有的双光标和跨进程写入逻辑不适用于 Mac。

快写复用 AppKit 的 [NSVisualEffectView](https://developer.apple.com/documentation/appkit/nsvisualeffectview) 和 NSPanel。调研了 [FloatingFilter](https://github.com/CleanCocoa/FloatingFilter) 的面板交互，原生控件可直接满足语言、键盘和系统透明度偏好，无需打包第三方显示框架。工作台与离线语音组件按需加载。

截图功能参考 [Snow Shot](https://github.com/mg-chao/snow-shot) 的交互。Mac 端延续 AppKit 和 ScreenCaptureKit，使用 [Vision](https://developer.apple.com/documentation/vision/vndetectbarcodesrequest) 识别二维码，Core Image 生成效果，[Image I/O](https://developer.apple.com/documentation/imageio/cgimagedestination) 编码动图，[系统截屏工具](https://support.apple.com/en-us/102618) 处理视频。沿用 macOS 13 目标，未复制 Snow Shot 的源码或资源，未增添 Qt、Rust 或其他运行时。

源码仓库根目录执行 `bash scripts/package-mac.sh` 可构建通用应用，需 Xcode 命令行工具。脚本校验两个架构和签名并解压运行自测。应用包的 Resources 内含 voice.json 和 Voice.md 语音组件说明。
