# 左助 1.3.6 · Windows 截图工具

Windows 11 x64 [完整版和精简版](../README.md#选择安装包)都能用「截个der」截图、标注、保存 PNG、贴图和取词，也都支持[滚动长截图](scroll-capture.md)。这些功能免费使用，无需登录或翻译模型。在「动画教程」中，第 7–9 步分别演示截图、长截图和区域录屏。macOS 的按键、权限和录制范围见 [Mac 指南](../mac/README.md)。

普通截图、贴图、长截图和默认无声 MP4 都无需 FFmpeg。只有开始录制带声音的 MP4 或动图时，左助才会检查对应组件，缺少时可按提示在应用内直接下载。详见[录屏与组件说明](recording.md#高级选项按需下载)。

## 截取窗口或区域

普通截图完成框选、长截图进入编辑后，可再按 `Ctrl+4` 截取当前桌面。改过「截个der」的快捷键时，请用新组合键。上一张编辑窗会暂时隐藏，完成或取消后恢复原选区、焦点、未提交的文字和撤销记录。新选区也可以继续标注和截图。为限制多屏位图占用，最多同时打开五个独立截图。等待框选、拖动、保存对话框或滚动采集期间不会叠开。

录屏、听写、文件搜索、快捷键设置或语音设置进行时，按 `Ctrl+4` 可单独截图。录入新键时优先接收按键。独立截图可以标注、保存、复制、贴图和取词，识别结果单独显示，不能直接插入草稿。录屏时排除截图遮罩，保存对话框和贴图仍可能被录进去。按 `O` 取词后可涂抹选择，`Ctrl+F` 可按原文或拼音首字母筛选，点击候选或按回车复制。清空筛选可恢复原选区。

模拟输入等待确认时可按 `Ctrl+4` 独立截图，请求会保留。若已经在输入，截图后须回到原目标再次按当前确认键（默认 `Ctrl+5`）。正文或插入位置变化时，左助不会继续输入。截图时可按 `Ctrl+Space` 让角色执行动作。系统允许时，角色会从采集画面中排除。

After selecting a region or finishing a scrolling capture, press **Ctrl+4** or your custom **Snap It** shortcut to capture again. Finishing or cancelling restores the prior selection, unfinished label and undo history. Up to five independent snips may be open. This also works during recording, dictation, file search and settings, except when recording a new shortcut. Press **O** for text selection and **Ctrl+F** to filter the result. Independent OCR results open separately without editing your draft. The selector is excluded from recording. Save dialogs and pins can still appear in the video.

A screenshot preserves a pending **Type for Me** request. If typing has already started, return to the original target and confirm again with the current key (default `Ctrl+5`). A change to its text or insertion point prevents resumption. During capture, `Ctrl+Space` can trigger a character action. Lefty excludes the character where supported.

1. 按 `Ctrl+4` 定格桌面，深色图标工具栏出现在鼠标所在屏幕的右下角。悬停可查看每个图标的名称和按键。可在「一键搞定 → 截个der」修改这个快捷键。按 `Ctrl+Shift+4` 直接进入长截图，按 `Ctrl+Shift+3` 直接进入区域录屏。
2. 如果工作台或快写挡住目标，框选前按 `B` 隐藏原窗口，再按一次恢复。每次切换都会重新定格。按 `H` 或 `F1` 隐藏或显示工具栏。
3. 单击鼠标下方的窗口，或按住左键拖出矩形。普通截图可以截取原来显示的工作台、快写或贴图。窗口截图只记录该矩形内实际可见的画面，其他窗口遮挡的部分也会入图。按退格键重选，Esc 或右键取消。

4. 普通框选后，黑白双线框显示选区，选区旁的工具栏切换到标注和输出工具。标注前可拖动框内移动选区，拖动边或角调整大小。按回车或双击框内复制原图，也可以选择工具栏上的操作。

| 时机 | 按键 | 作用 |
| --- | --- | --- |
| 选择前 | `A` | 「截个der」返回普通截图模式 |
| 普通截图标注前 | `S` | 「一截到底」[滚动长截图](scroll-capture.md)，保留已画选区，自动隐藏工作台或快写 |
| 普通截图标注前 | `R` | 「开录」[区域录屏](recording.md)，保留选区并隐藏原窗口。按 Enter 或点 ● 立即录制无声 MP4。点 … 选择格式和声音后点 ●，倒计时 3 秒再开始 |
| 普通截图选择前或后 | `C` | 「抄张图」复制截图，选好后也可按回车 |
| 普通截图选择前或后 | `P` | 「贴这儿」置顶截图 |
| 普通截图选择前或后 | `O` | 「薅文字」在本机取词 |
| 普通截图选择前或后 | `X` | 「全抄走」在本机识别并复制全文 |

选择前点「抄张图」「贴这儿」「薅文字」或「全抄走」，选定区域后即执行。选区前再次点同一按钮可取消预选。

## 原位标注与本地保存

框选后直接在图上操作，不用另开编辑器。工具栏提供矩形、椭圆、画笔、箭头、文字、序号、高亮、马赛克和实色遮挡。点圆形色点选择 9 种彩色或 7 档灰阶，也可调整粗细。画笔、箭头、形状、文字和序号默认红色，高亮默认金黄，在同一次编辑中分别记住画笔和高亮用色。编辑器取色器直接使用采样的 RGB。实色遮挡固定为不透明黑色。选框、手柄和文字输入底板保持黑白灰，原图保留色彩。再次点同一工具即可退出绘制。

| 操作 | 使用方法 |
| --- | --- |
| 插入文字 | 按 `T` 后点图输入，拖动细边框或点状手柄移动。用 `Shift+回车` 换行，回车放置，Esc 只取消本次文字。框内右击可粘贴 |
| 马赛克 | 按 `M` 并拖出矩形。马赛克只降低可辨认度，敏感内容请用「实色遮挡」 |
| 撤销、重做 | 按 `Ctrl+Z` 撤销，`Ctrl+Y` 重做。输入文字时由文字框处理编辑快捷键 |
| 保存 PNG | 点下载图标或按 `Ctrl+S`，在本地选择保存位置。若把此键分配给了截图结果操作或全局功能，请用下载图标。图片包含已经画好的标注，不含工具栏或选框 |

标注后选区固定。需要改选区域、切换长截图或录屏时，先按 Ctrl+Z 撤销全部标注，再按退格键重选。复制、贴图及取词使用合成后的图片。

## 贴图和取词

长截图完成后在原屏幕上直接编辑整张图。滚轮浏览，Ctrl+滚轮缩放，点「查看全图」检查拼接处。按 T 后点在图上输入文字，按 M 拖出马赛克，Ctrl+Z 撤销，Ctrl+Y 重做。Ctrl+S 保存 PNG，Ctrl+C 复制完整成图。关闭画布会放弃尚未导出的内容。只有点「取词到工作台」才把成图交给工作台。

普通截图和长截图使用相同的文字框，边框、提示和拖动手柄不会导出。输入法选词时先完成候选确认。截图期间如果听写窗口失焦，麦克风会停止，已录内容继续在本机转写。

在工作台的截图结果中，按 `Ctrl+Shift+C` 复制图片，`Ctrl+Shift+T` 置顶截图，`Ctrl+Shift+S` 复制识别全文。框选后同样支持这三项操作的自定义组合键。文字标注输入期间优先编辑文字。

普通截图按 `O` 取词后，工作台会展开「涂抹选择文字」面板。点一个文字块可选中它，按住左键划过多个文字块可连选。松开后能再选另一段。点已选块可取消选择，从已选块开始拖动可连续取消。所选内容按原文顺序排列，同一段内保留原空格、标点和换行。

核对后点「复制」放进剪贴板，或点「插入」写入工作台草稿。若草稿已变化，请重新取词。点放大镜可按原文、英文片段或拼音首字母筛选。要直接复制全部识别文字，框选前后按 `X`。

键盘焦点在文字块上时，方向键移动，空格切换选中状态，按住 Shift 配合方向键连选。`Ctrl+A` 全选，`Ctrl+C` 复制所选文字，回车插入草稿。

- **贴图**可拖动移动、滚轮缩放，双击切换缩略和还原。右键或点「…」可旋转、翻转、适应屏幕、调透明度，开启点击穿透后从托盘「恢复贴图点击」。按 Ctrl+S 保存 PNG，按 `Ctrl+C` 复制当前方向的全分辨率图片，`Ctrl+Shift+C` 复制成功后关闭，Esc 关闭。最多同时保留 5 张，退出后清除。
- **取词**使用 Windows 系统 OCR。可按原文、英文片段或拼音首字母筛选，点选插入或回车取首项。单张图片上限为 2400 万像素，单边最多 32767 像素。系统识别对超过 4000 像素的图像分块处理，跨边界的字可能被截断。
- **隐私**　复制和贴图无需等文字识别。截图和识别结果默认在内存中处理，不自动上传或写入其他应用。选择复制后，系统或其他软件可能保留剪贴板历史。主动保存 PNG 或录屏会生成文件。

## 编辑与增强识别组件来源

内联标注和截图结果编辑器复用项目已有的绘制、撤销与像素处理逻辑。以下还包含开发用的增强识别组件记录。基础截图交互参考 [PixPin 的截图操作](https://pixpin.cn/docs/screenshot/basics)。

Windows 的笔迹防抖移植自 [Snow Draw Engine](https://github.com/mg-chao/snow-draw-engine/blob/bc38fa1feb67396874147b498a226cf70aa71dce/crates/snow-draw-engine-core/src/stroke.rs)。原库可独立编译，测试生成的静态库约 33 MB，静态库尺寸不能直接推算发布包增量。只移植空间采样及平滑逻辑，以便直接使用 WPF 的矢量、撤销和像素接口。未链接整个绘图引擎或 Qt。二维码使用 [ZXing.Net 0.16.11](https://www.nuget.org/packages/ZXing.Net/0.16.11)，本机构建的 DLL 约 515 KB。来源与许可见[组件说明](licenses/Capture.md)。

在仓库根目录运行以下可选命令，要求 Windows x64、MSVC、Rustup、.NET 8 SDK。构建脚本首次会联网，Rustup 按上游配置安装指定 nightly 工具链，不修改默认工具链。普通编译和默认发布无需安装 Rust。

```powershell
.\scripts\build-paddle.ps1
.\scripts\test.ps1
.\scripts\package.ps1 -LocalTrial
```

最后一条在 NTFS 上生成独立的本地集成试用目录 `artifacts\Lefty-Capture-Windows-日期-时间`，包含本机编译的增强识别组件和 .NET 桌面运行时。仅对新目录内的 DLL 和 EXE 使用 Windows [compact](https://learn.microsoft.com/windows-server/administration/windows-commands/compact) 的 XPRESS8K 压缩，压缩前后逐文件核对 SHA-256，随后运行桌面和启动自测。复制到其他位置可能失去文件系统压缩。保留旧目录，每次生成都会额外占用空间。正式打包流程见[完整版和精简版打包说明](verification.md#主程序双版本打包)。

脚本校验源码归档和模型 SHA-256 后构建，产物在 `artifacts\lefty-ocr`，合计约 19.5 MB。后续本机编译会复制到程序旁的 `LeftyOCR` 目录，入口为 `LeftyOCR\lefty-ocr.exe`，常规 publish 不含该目录。仅从可信本机构建使用，程序不会搜索 PATH 加载增强识别器。需要重新分发时先核对模型及第三方许可。助手每次只接收一张图，RGB 像素从标准输入传送，UTF-8 结果从标准输出返回，错误输出丢弃，关闭面板时取消。普通 OCR 不启动助手。

## 复测记录

- 直接在后台冻结由 WPF BitmapFrame 转换的图像时，解码器仍可能绑定原线程。仅冻结转换对象曾在跨线程测试中失败。当前先将解码后的像素复制到独立位图，再冻结输入和多次异步读写的转换对象。自测使用合成的 PNG 和跨 4000 像素边界的长图。
- 桌面测试与其他任务争用焦点或自测互斥量时，可能返回退出码 2、拒绝前台写入或无法恢复键盘焦点。核实没有其他自测实例后串行重跑 `.\scripts\test.ps1`，保留前台校验，不能强行写入。
- 以 `--self-test --snapshots --capture-fixture` 启动本机构建的 `Lefty.exe` 可生成仅含合成素材的布局检查图，并通过专用窗口验证取图。检查中英文界面、单击窗口、拖动框选、原窗口显隐、取消后恢复焦点及贴图移动缩放。录屏的合成媒体复测方法见[录屏文档](recording.md)。

## Windows quick guide

[Full and Lite](../README.md#english-quick-start) share the same capture, annotation, PNG export, pinning and OCR tools. These work without translation models. In both editions, steps 7–9 of **Animated Tour** cover screenshots, scrolling capture and recording.

Captures, pins, scrolling captures and silent MP4 work without FFmpeg. For audio or animated recordings, click ↓ if prompted to fetch missing components directly in the app. See the [recording guide](recording.md#recording-a-region).

Choose **Snap It** (**Ctrl+4**) to freeze the desktop, then click a visible window or drag across a region. The original workspace or Quick Note can be captured too. Before selecting, press **B** to hide or show that window and refresh the frozen image. **H** or **F1** toggles the toolbar. Press **Backspace** to reselect or **Esc** to cancel.

Adjust the black-and-white outline before drawing. Drag inside to move it, or drag an edge or corner to resize. The dark toolbar lets you annotate directly on the image with boxes, ellipses, a pen, arrows, labels, numbers, highlighting, mosaic or solid redaction. Hover for names and keys. The dot offers nine colors, seven grays and stroke widths. Drawing ink starts red and highlighting starts gold. These selections are independent. The editor picker uses the sampled RGB value. Solid redaction remains opaque black. Controls stay neutral and unmarked source pixels retain their colors.

Press **M** and drag to pixelate an area. Use **Redact** for sensitive information. **Ctrl+Z** and **Ctrl+Y** undo and redo edits. Click the download icon to save a PNG. **Ctrl+S** also works unless assigned to a capture output or global action.

Press **T** and click the image to type. Drag the border or handle to reposition the text, press **Shift+Enter** for a new line, **Enter** to place or **Esc** to discard that label. Editing controls stay out of the exported image. If dictation loses focus, the microphone stops and local transcription continues.

Choose **Copy Pic** (**C** or **Enter**) to copy, **Stick It Here** (**P**) to pin or **Grab Text** (**O**) to recognize text locally. Choosing an output before selecting runs it immediately on release. Before annotating, choose **The Long Shot** (**S**) or **Roll Camera** (**R**) for live capture. Undo all marks before pressing Backspace to reselect. Scrolling capture and recording automatically hide the original workspace or Quick Note. In recording mode, Enter or ● immediately records silent MP4. For other formats or sound, open … and click ● after choosing options. Recording starts after a three-second countdown once setup finishes.

Use **Ctrl+Shift+4** to open scrolling capture directly or **Ctrl+Shift+3** to select a recording region. For a [scrolling capture](scroll-capture.md), scroll down inside the selection. A preview appears on the right when space allows. A dashed black-and-white frame marks the latest view. Enter or a double-click on the preview finishes. Esc or a right-click on the preview cancels. Annotate directly on the finished image. Use Ctrl+wheel to zoom, Ctrl+S to save or Ctrl+C to copy. If you choose **OCR in workspace**, press **Ctrl+Shift+C** to copy the image, **Ctrl+Shift+T** to pin it or **Ctrl+Shift+S** to copy all recognized text.

After **O**, click or drag across text blocks in the workspace panel. Start another selection to add a passage, or start on a selected block to deselect it and its neighbors as you drag. Passages follow the original reading order. Choose **Copy** or **Insert**. The magnifier lets you filter by text or pinyin initials. To copy all recognized text directly, choose **Grab All Text** (**X**) when selecting the capture area.

With the text blocks focused, use the arrow keys to move, Space to toggle a block and Shift with an arrow key to select a range. Press **Ctrl+A** to select all, **Ctrl+C** to copy selected text or **Enter** to insert it in the draft.

Drag a pin to move it, scroll to zoom and double-click to toggle its thumbnail. Right-click to rotate, flip, fit, set opacity or enable click-through. Choose **Restore pin interaction** in the tray to reverse click-through. **Ctrl+S** saves a PNG. **Ctrl+C** copies the full-resolution image in its current orientation. **Ctrl+Shift+C** also closes the pin after a successful copy. The clipboard may retain a history.
