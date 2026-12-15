# 左助 1.3 · 截图工具

Windows 11 x64 标准版和轻量版共用「截图」入口。截图、贴图和取词免费使用，无需登录。macOS 的按键、权限和录制范围见 [Mac 指南](../mac/README.md)。

## 截取窗口或区域

1. 按 `Ctrl+4` 打开截图浮层，工具栏出现在鼠标所在屏幕的右下角。可在「快捷键 → 截图」修改这个快捷键。
2. 如果工作台或快写挡住目标，按 `B` 隐藏原窗口，再按一次恢复。按 `H` 或 `F1` 隐藏或显示工具栏。
3. 单击鼠标下方的窗口，或按住左键拖出矩形。普通截图可以截取原来显示的工作台、快写或贴图。窗口截图只记录该矩形内实际可见的画面，其他窗口遮挡的部分也会入图。按退格键重选，Esc 或右键取消。

4. 普通框选后，按住框内拖动可以移动整个选区，拖动任意一条边或四角可以调整大小。松开后仍可继续调整。按回车或双击框内复制截图，也可以从工具栏选择操作。想先微调位置时，请在调整完毕后再选操作。

| 时机 | 按键 | 作用 |
| --- | --- | --- |
| 选择前 | `A` | 返回普通截图模式 |
| 普通截图选择前或后 | `S` | [滚动长截图](scroll-capture.md)，保留已画选区，自动隐藏工作台或快写 |
| 普通截图选择前或后 | `R` | [区域录屏](recording.md)，自动隐藏工作台或快写 |
| 普通截图选择前或后 | `C` | 复制截图，选好后也可按回车 |
| 普通截图选择前或后 | `P` | 置顶贴图 |
| 普通截图选择前或后 | `O` | 在本机取词 |
| 普通截图选择前或后 | `X` | 在本机识别并复制全文 |

选择前点「复制」「贴图」「取词」或「复制识别全文」，选定区域后即执行。选区前再次点同一按钮可取消预选。

当前 Windows 版只保留上述截图流程。旧版的窗口、显示器、延时等独立入口，以及白板、图片编辑、表格、二维码、保存 PNG 和单独 OCR 等工具已隐藏。需要识别文字时，在截图浮层按 `O` 即可。

## 贴图和取词

- **贴图**可拖动移动、滚轮缩放，双击切换缩略和还原。按 `Ctrl+C` 复制原图，`Ctrl+Shift+C` 复制成功后关闭，Esc 关闭。最多同时保留 5 张，退出后清除。
- **取词**使用 Windows 系统 OCR。可按原文、英文片段或拼音首字母筛选，点选插入或回车取首项。单张图片上限为 2400 万像素，单边最多 32767 像素。系统识别对超过 4000 像素的图像分块处理，跨边界的字可能被截断。
- **隐私**　复制和贴图无需等文字识别。截图和识别结果只在内存中处理，不自动上传或写入其他应用。选择复制后，系统或其他软件可能保留剪贴板历史。录屏会生成文件。

## 旧版开发工具与组件来源

以下是仓库保留的编辑和增强识别组件的开发记录，当前 Windows 界面不提供这些入口。基础截图交互参考 [PixPin 的截图操作](https://pixpin.cn/docs/screenshot/basics)。

Windows 的笔迹防抖移植自 [Snow Draw Engine](https://github.com/mg-chao/snow-draw-engine/blob/bc38fa1feb67396874147b498a226cf70aa71dce/crates/snow-draw-engine-core/src/stroke.rs)。原库可独立编译，测试生成的静态库约 33 MB，静态库尺寸不能直接推算发布包增量。只移植空间采样及平滑逻辑，以便直接使用 WPF 的矢量、撤销和像素接口。未链接整个绘图引擎或 Qt。二维码使用 [ZXing.Net 0.16.11](https://www.nuget.org/packages/ZXing.Net/0.16.11)，本机构建的 DLL 约 515 KB。来源与许可见[组件说明](licenses/Capture.md)。

在仓库根目录运行以下可选命令，要求 Windows x64、MSVC、Rustup、.NET 8 SDK。构建脚本首次会联网，Rustup 按上游配置安装指定 nightly 工具链，不修改默认工具链。普通编译和默认发布无需安装 Rust。

```powershell
.\scripts\build-paddle.ps1
.\scripts\test.ps1
.\scripts\package.ps1 -LocalTrial
```

最后一条在 NTFS 上生成独立的本地集成试用目录 `artifacts\Lefty-Capture-Windows-日期-时间`，包含本机编译的增强识别组件和 .NET 桌面运行时。仅对新目录内的 DLL 和 EXE 使用 Windows [compact](https://learn.microsoft.com/windows-server/administration/windows-commands/compact) 的 XPRESS8K 压缩，压缩前后逐文件核对 SHA-256，随后运行桌面和启动自测。复制到其他位置可能失去文件系统压缩。保留旧目录，每次生成都会额外占用空间。普通发布包和轻量包仍使用原命令。

脚本校验源码归档和模型 SHA-256 后构建，产物在 `artifacts\lefty-ocr`，合计约 19.5 MB。后续本机编译会复制到程序旁的 `LeftyOCR` 目录，入口为 `LeftyOCR\lefty-ocr.exe`，常规 publish 不含该目录。仅从可信本机构建使用，程序不会搜索 PATH 加载增强识别器。需要重新分发时先核对模型及第三方许可。助手每次只接收一张图，RGB 像素从标准输入传送，UTF-8 结果从标准输出返回，错误输出丢弃，关闭面板时取消。普通 OCR 不启动助手。

## 复测记录

- 直接在后台冻结由 WPF BitmapFrame 转换的图像时，解码器仍可能绑定原线程。仅冻结转换对象曾在跨线程测试中失败。当前先将解码后的像素复制到独立位图，再冻结输入和多次异步读写的转换对象。自测使用合成的 PNG 和跨 4000 像素边界的长图。
- 桌面测试与其他任务争用焦点或自测互斥量时，可能返回退出码 2、拒绝前台写入或无法恢复键盘焦点。核实没有其他自测实例后串行重跑 `.\scripts\test.ps1`，保留前台校验，不能强行写入。
- 以 `--self-test --snapshots --capture-fixture` 启动本机构建的 `Lefty.exe` 可生成仅含合成素材的布局检查图，并通过专用窗口验证取图。检查中英文界面、单击窗口、拖动框选、原窗口显隐、取消后恢复焦点及贴图移动缩放。录屏的合成媒体复测方法见[录屏文档](recording.md)。

## Windows quick guide

Press **Ctrl+4**, then click a visible window or drag across a region. The original workspace or Quick Note can be captured too. **B** hides or shows that window, and **H** or **F1** toggles the toolbar. Press **Backspace** to reselect or **Esc** to cancel.

Drag inside a regular selection to move it, or drag an edge or corner to resize it. Press **C** or **Enter** to copy, **P** to pin, or **O** to extract text locally. Press **S** for a scrolling capture or **R** to record. Choosing an action before drawing runs it immediately on release. Scrolling capture and recording automatically hide the original workspace or Quick Note.

Drag a pin to move it, scroll to zoom and double-click to toggle its thumbnail. **Ctrl+C** copies the original image. **Ctrl+Shift+C** also closes the pin after a successful copy. The clipboard may retain a history.
