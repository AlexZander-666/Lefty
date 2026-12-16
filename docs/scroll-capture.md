# Windows 滚动截图与拼接

Windows [完整版和精简版](../README.md#选择安装包)都支持本机滚动截图。在「动画教程」第 8 步可查看演示。选择内容稳定的文档或网页正文，你控制滚动速度，左助自动接图。长截图无需翻译模型、FFmpeg 或录音组件。

1. 按 `Ctrl+Shift+4` 直接进入「一截到底」。已用 `Ctrl+4` 打开普通截图时，可在标注前按 `S` 或点长截图图标，保留已画的选区。工作台或快写会自动隐藏。若功能已移除，可到托盘菜单「好喜欢」给「一截到底」加星并应用。
2. 框选正文，尽量在右侧留出预览空间，避开动画、固定栏和滚动条。首屏自动出现后，将鼠标留在左侧选区内，**向下滚动滚轮**。无需再点任何按钮。每次尽量保留约三分之一旧画面。
3. 右侧蓝框显示已拼接的长图，浅绿色框标出最近接入的一屏。空间不足时预览会改放到其他位置。没有变化的画面会跳过，取图中断后会自动重试。若提示重叠不足，慢慢向上滚回预览底部附近，再缓慢向下滚。已经接好的部分会保留。
4. 停稳后按 `Enter` 或双击预览完成。按 `Esc` 或右击预览取消。左助仅在本次长截图期间尝试注册这两个临时快捷键。若未能注册，请按预览下方的鼠标操作提示完成或取消。
5. 完成时会尝试接入末屏。若提示末屏未接入，可滚回重叠处自动重试，也可再次完成，仅保留当前预览。达到尺寸上限时只能保留已有部分或取消。完成后回到工作台，可选「标注」「保存 PNG…」、复制或贴图。即使文字识别失败，图片仍会保留。

Both Windows editions support scrolling capture without translation models. See step 8 of **Animated Tour** for a demonstration.

Press `Ctrl+Shift+4` for **The Long Shot**. In the regular capture overlay (`Ctrl+4`), you can also press `S` before annotating. Drag around the document and leave space on the right. Lefty hides the workspace or Quick Note and captures the first view automatically. Scroll down inside the selection, keeping about a third of the previous view visible. No extra clicks are needed.

The blue preview grows on the right when there is room. A green outline marks the latest view. Lefty skips duplicates and retries interrupted captures automatically. If the overlap is too small, scroll back to the bottom of the preview, then slowly down again.

Press `Enter` or double-click the preview to finish. Use `Esc` or right-click the preview to cancel. These temporary shortcuts apply only during capture. If a key is unavailable, follow the mouse hint under the preview. If the final view fails, return to the overlap to retry or finish again to keep only the preview. In the workspace choose **Annotate**, **Save PNG…**, **Copy Pic** or **Stick It Here**. Capture works offline without FFmpeg.

## 边界与实现

- 进入截图时，左助将桌面定格在内存中供框选。长截图开始后只读取选区内的实时画面，自动检测变化并接图。移动、遮挡或切换窗口会改变该区域的内容。仅在预览窗打开时尝试注册 `Enter` 和 `Esc`，不记录按键，不注入滚轮事件。滚动截图本身不写文件、不联网、不写剪贴板。
- 单次选区最小 6 × 24 像素，单边最长 5000 像素。每张图最多 2400 万像素，成图单边最长 32767 像素。达到上限可以完成已有部分。长图可能超出系统 OCR 的尺寸限制。
- 接图时只保留各段独有的行和最新一屏，复用两块比对缓冲区。完成时一次生成长图，最后一步仍需要同时容纳分段和完整图像。若合成失败，可以重试或取消。
- 先排除顶端和底端位置不变的行，再用 KMP 比对正文，按字节核对重叠。优先匹配全宽像素。若右侧紧贴边缘有纯色滚动条，可在最多 24 像素且不超过宽度 1/14 的窄带内重试。列表中鼠标悬停的行会改变底色。连续匹配失败时，拼接器会尝试从两屏中都唯一的行段推算位移，再核对变化范围和像素。动态内容或过多变化仍可能阻止接图。
- 正文重叠至少 12 行且不少于选区高度的八分之一（向下取整），至少有四次行间变化。检测到反向滚动或匹配歧义时会拒绝接图。完全相同的两个画面无法仅凭像素分辨是否滚过一整个重复周期，建议选择包含不同正文、行号或页码的区域，并检查拼缝。
- 预览窗按物理像素定位，尺寸或显示缩放变化后重新核对工作区。优先放到右侧。系统允许时从截图中排除预览窗。如果无法排除且预览遮挡选区，取图期间会暂时把预览设为透明。
- 旧版等画面停稳或连续变化超过 220 毫秒才接图，快速滚动时可能错过重叠区。现在活动时约每 40 毫秒尝试取样，连续六次稳定后调至 90 毫秒。实际间隔还取决于硬件和拼接耗时。静止时比对横竖窄条，并定期检查完整选区。窄条读取失败时回退到整帧检测，取图失败会延迟重试。取图和接图串行执行，取消或切换会话后丢弃未完成的结果。
- 参考 [Snow Shot 的功能范围](https://github.com/mg-chao/snow-shot)并核对了[分组件许可](https://github.com/mg-chao/snow-shot/blob/0481a9dc532b973021c66f20892ed3a5ac9ef87b/LICENSE.md)。其截图应用采用 GPL-3.0-or-later。此功能独立实现，复用项目的 Snip、PictureTools 和系统的 [WPF WriteableBitmap](https://learn.microsoft.com/dotnet/api/system.windows.media.imaging.writeablebitmap)，没有引入 Snow Shot 代码、资源或额外图像依赖。

## 复测

在完整版和精简版的程序目录中分别运行 `./Lefty.exe --self-test --scroll-only --capture-fixture | Write-Output`。曾复现框选后按 S 无效、浮窗夺取焦点及同形页脚误接页眉。复测覆盖选区前后入口、浮窗无按钮和右侧定位、滚轮自动接图、取图失败自动重试、末屏确认、受限功能恢复、OCR 失败保图、固定栏和右侧窄条。Windows 激活测试窗后可能将其加宽至 202 像素，原测试误把整个客户区当作 160 像素宽的文档。现在仅核对合成位图所在的 160 × 120 区域，向专用文档控件投递两次滚轮消息，各下移 34 行。最后一帧让预览窗遮挡右侧，逐像素复核 160 × 188 的成图。[连续滚动检查](../tests/App/ScrollControllerChecks.cs)每次下移 32 行，核对 11 帧拼接后的 160 × 416 成图。

在仓库根目录运行 `./scripts/test.ps1`。合成图检查位于 [ScrollCaptureChecks.cs](../tests/App/ScrollCaptureChecks.cs)，覆盖多段拼接、重复帧、分块边界、像素格式转换、透明留白、匹配歧义、空白页边距和尺寸限制。曾遇到段落上下留白使唯一正文匹配被判为重复，已用带 18 行空白边距的样例复现并修正。单独匹配到空白仍然拒绝。

预览窗与选区之间会尽量留出 10 像素间距。空间刚好够时优先避免遮挡选区。位置测试覆盖负坐标屏幕上的右侧、左侧和下方空位。

实机复测可使用专用测试窗口显示带行号的长文档。连续下滚，检查预览自动增长、静止时不重复接图，停稳后按 Enter 完成，逐行核对接缝。另检查快捷键冲突时双击预览完成、右击预览取消、失败重试、超限后保留已拼部分及退出后不再取图。混合缩放的多屏仍需核对选区与浮窗位置。
