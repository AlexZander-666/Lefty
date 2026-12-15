# 纸波纹 1.3 · 截图工具

截图、标注、识别和录制免费使用。标准版和轻量版沿用同一套入口，无需登录。下文介绍 Windows 11 x64，Mac 的按键、权限和录制范围见 [Mac 指南](../mac/README.md)。

## 从截图到文字

按 `Ctrl+4`，直接拖动仍是框选取词。选区上方可切换操作。工具栏挡住目标时按 `H` 隐藏，再按恢复。按 Esc 或右键取消。窗口与整屏模式在单击时确认范围，其他模式拖动确认。

| 按键 | 操作 |
| --- | --- |
| A | 框选屏幕区域 |
| W | 自动标出鼠标下方窗口，截取该矩形内实际可见的画面，包含遮挡物 |
| F | 单击选择所在显示器 |
| D | 框选后倒计时 3 秒，点击倒计时可取消 |
| S | [手动滚动，按次接图](scroll-capture.md) |
| R | [录制视频、GIF、APNG 或动态 WebP](recording.md) |

框选结束后可立即置顶、复制图片或点「标注」。识别完成后可筛选候选、插入草稿或复制全文。截图操作不会向目标窗口写入。再次按系统识别可以回到普通取词。

- **工具 → 识别二维码** 只把内容作为文字交回，不自动打开链接。
- **工具 → 识别表格 · Markdown** 适合左右留白充足、列对齐且每个单元格只有一行的表格。请只框选表格，首行视作表头。至少两行两列。空单元格、合并单元格、倾斜或错列可能造成失败或误识别。请核对后复制全文。
- **工具 → 增强识别** 使用可选本机 PaddleOCR。默认系统 OCR 不需要该组件。系统识别对超过 4000 像素的图像分块处理，跨边界的字可能被截断。图片总上限 2400 万像素，单边最多 32767 像素。增强引擎单边最多 8192 像素，超时或未得到文字时保留原结果。
- **更多 → 截图与录屏** 可打开本地 PNG、JPEG、BMP，编辑剪贴板图片、置顶图片或短文字、显示与隐藏贴图、打开 1920 × 1080 白板。剪贴板仅在主动选择相关命令时读取。隐藏的贴图仍占用五张限额，退出后清除。

## 标注与导出

选图后点「标注」。可拖动绘制箭头、形状、画笔或高亮。文字先输入再点击放置，序号按点击顺序增加。取色器点击当前合成图后显示 HEX 并选中该颜色。拖动滑块调粗细。适应窗口或切到原大查看长图。Ctrl+Z 撤销，Ctrl+Y 重做。撤销历史只保留在本次编辑中，最多 64 步，栅格操作另有 4800 万像素的历史预算。

- 裁切保留选区。向下或向右拼接会选择另一张本地图片。上下或左右分割后点击切点，明确选择保存位置，得到含两张 PNG 的 ZIP。
- 「应用并取词」将成图送回面板重新识别。「复制成图」和「保存 PNG」导出当前合成像素。「置顶成图」另建独立贴图，原面板仍保留编辑前的图片和文字。取消编辑不会撤销已经完成的复制、置顶或保存操作。
- **敏感内容请用实色遮挡并检查导出图。** 马赛克、模糊和高亮不保证隐藏信息。不要从原面板复制未处理的图或旧识别结果。先前的剪贴板记录、存储在其他应用中的内容和已保存的文件不会被自动清理。
- 工作区不保留截图历史，不将识别结果发送给在线服务。录屏和显式保存会写入所选路径。使用系统文件对话框、剪贴板或同步文件夹时，请注意操作系统及其他软件的历史与同步行为。
- Windows 标注以矢量叠层预览，取色、裁切、栅格变化和导出时合成原尺寸像素。确认导出后，成品先写入目标目录里的随机文件，成功后再移动或替换，常规失败会清理该文件。强制结束进程或设备断开可能留下未完成文件。

## 依赖及构建

Windows 的笔迹防抖移植自 [Snow Draw Engine](https://github.com/mg-chao/snow-draw-engine/blob/bc38fa1feb67396874147b498a226cf70aa71dce/crates/snow-draw-engine-core/src/stroke.rs)。原库可独立编译，测试生成的静态库约 33 MB，静态库尺寸不能直接推算发布包增量。只移植空间采样及平滑逻辑，以便直接使用 WPF 的矢量、撤销和像素接口。未链接整个绘图引擎或 Qt。二维码使用 [ZXing.Net 0.16.11](https://www.nuget.org/packages/ZXing.Net/0.16.11)，本机构建的 DLL 约 515 KB。来源与许可见[组件说明](licenses/Capture.md)。

在仓库根目录运行以下可选命令，要求 Windows x64、MSVC、Rustup、.NET 8 SDK。构建脚本首次会联网，Rustup 按上游配置安装指定 nightly 工具链，不修改默认工具链。普通编译和默认发布无需安装 Rust。

```powershell
.\scripts\build-paddle.ps1
.\scripts\test.ps1
.\scripts\package.ps1 -LocalTrial
```

最后一条在 NTFS 上生成独立的本地集成试用目录 `artifacts\Zephyr-Capture-Windows-日期-时间`，包含本机编译的增强识别组件和 .NET 桌面运行时。仅对新目录内的 DLL 和 EXE 使用 Windows [compact](https://learn.microsoft.com/windows-server/administration/windows-commands/compact) 的 XPRESS8K 压缩，压缩前后逐文件核对 SHA-256，随后运行桌面和启动自测。复制到其他位置可能失去文件系统压缩。保留旧目录，每次生成都会额外占用空间。普通发布包和轻量包仍使用原命令。

脚本校验源码归档和模型 SHA-256 后构建，产物在 `artifacts\zephyr-ocr`，合计约 19.5 MB。后续本机编译会复制到程序旁的 `ZephyrOCR`，常规 publish 不含该目录。仅从可信本机构建使用，程序不会搜索 PATH 加载增强识别器。需要重新分发时先核对模型及第三方许可。助手每次只接收一张图，RGB 像素从标准输入传送，UTF-8 结果从标准输出返回，错误输出丢弃，关闭面板时取消。普通 OCR 不启动助手。

## 复测记录

- 直接在后台冻结由 WPF BitmapFrame 转换的图像时，解码器仍可能绑定原线程。仅冻结转换对象曾在跨线程测试中失败。当前先将解码后的像素复制到独立位图，再冻结输入和多次异步读写的转换对象。自测使用合成的 PNG 和跨 4000 像素边界的长图。
- 桌面测试与其他任务争用焦点或自测互斥量时，可能返回退出码 2、拒绝前台写入或无法恢复键盘焦点。核实没有其他自测实例后串行重跑 `.\scripts\test.ps1`，保留前台校验，不能强行写入。
- 以 `--self-test --snapshots --capture-fixture` 启动本机构建的 ZBW.exe 可生成仅含合成素材的布局检查图，并通过专用窗口验证取图。检查编辑器三种主题和中英文、窄窗换行、遮挡导出及回到草稿的行为。录屏的合成媒体复测方法见[录屏文档](recording.md)。

## Windows quick guide

Press **Ctrl+4** and drag for text or an image. Before dragging, choose **W** for visible window bounds, **F** for a monitor, **D** for a delay, **S** to stitch manually or **R** to record. Press **H** to toggle the toolbar. **Annotate** opens drawing, crop, color, split and join tools. **Redact** covers pixels with solid black. Blur and mosaic are unsuitable for secrets. **Apply & OCR** replaces the displayed capture and reads it again. **Pin result** keeps the original in the workspace. Copying or saving changes the clipboard or writes a file only on your command.

Use **Tools** for QR text, a Markdown table or optional PaddleOCR. Select an aligned grid with at least two rows and two columns. Review the first row as the header. **More → Capture & record** opens the board, image import and pin controls. The app never follows QR links or uploads captures. Copying data to the clipboard or exporting to a synced folder may expose it to other applications.
