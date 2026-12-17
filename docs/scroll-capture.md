# Windows 滚动截图与拼接 · 1.3.6

Windows [完整版和精简版](../README.md#选择安装包)都支持本机滚动截图。在「动画教程」第 8 步可查看演示。选择内容稳定的文档或网页正文，你控制滚动速度，左助自动接图。长截图无需翻译模型、FFmpeg 或录音组件。

1. 按 `Ctrl+Shift+4` 直接进入「一截到底」。已用 `Ctrl+4` 打开普通截图时，可在标注前按 `S` 或点长截图图标，保留已画的选区。工作台或快写会自动隐藏。若功能已移除，可到托盘菜单「好喜欢」给「一截到底」加星并应用。
2. 框选正文，尽量在右侧留出预览空间，避开动画、固定栏和滚动条。首屏自动出现后，将鼠标留在左侧选区内，**向下滚动滚轮**。无需再点任何按钮。每次尽量保留约三分之一旧画面。选区过矮时可拖动边缘调整至至少 24 像素，再确认。也可把鼠标移到预览上，点「自动下滚」。目标窗口变更、失去前台、接图失败或页面不再前进时自动停止。按钮不可用或页面不响应时，请手动滚动。
3. 右侧预览显示已拼接的长图，黑白虚线框标出最近接入的一屏。空间不足时预览会改放到其他位置。没有变化的画面会跳过，取图中断后会自动重试。若预览停止增长，慢慢向上滚回预览底部附近，再缓慢向下滚。已经接好的部分会保留。若首屏未能接上第二屏，可点「重取首屏」从当前画面重新开始。该按钮只在尚无拼接结果时出现。
4. 停稳后按一次 `Enter` 或双击预览确认，按 `Esc` 或右击预览取消。预览下方的浅灰色「ESC 取消」和「ENTER 确认」也可直接点击。左助仅在本次长截图期间尝试注册这两个临时快捷键。若未能注册，请按预览下方的鼠标操作提示完成或取消。
5. 确认时会自动补读末屏。无法核实接缝时只导出已经接好的部分，无需再次确认。请在确认前检查预览是否已包含所需内容。达到尺寸上限时可以保留已有部分、重新框选或取消。完成后直接在长图上标注。工具栏使用黑白灰，标注支持彩色和灰阶，悬停可查看图标功能，原图保留色彩。滚轮浏览，Ctrl+滚轮缩放，点「查看全图」检查拼接处。按 T 后点在图上写字，按 M 拖出马赛克。Ctrl+S 保存完整 PNG，Ctrl+C 复制成图。需要识别时再点「取词到工作台」。关闭前请先保存或复制。

**改选区域**　鼠标移到预览上点「重选区域」，左助会停止自动下滚，处理完已读取的画面后暂停取图。点「确认重选」会丢弃本次预览，重新框选长截图区域。想保留原图，点「返回」、右击预览或按可用的 Esc，原区域会继续取图。自动下滚需手动重新开启。确认期间按回车不会丢弃或导出图片。

Both Windows editions support scrolling capture without translation models. See step 8 of **Animated Tour** for a demonstration.

Press `Ctrl+Shift+4` for **The Long Shot**. In the regular capture overlay (`Ctrl+4`), you can also press `S` before annotating. Drag around the document and leave space on the right. Lefty hides the workspace or Quick Note and captures the first view automatically. Scroll down inside the selection, keeping about a third of the previous view visible. Hover over the preview to choose **Auto-scroll**. It stops if the target changes, loses focus, fails to match or stops advancing. Scroll manually if unavailable.

The preview grows on the right when there is room. A dashed black-and-white frame marks the latest view. Lefty skips duplicates and retries interrupted captures automatically. If the preview stops growing, scroll back to the bottom of the preview, then slowly down again. If the second view cannot be matched, **Retake first view** restarts from the current screen before any rows have been added.

Press Enter once or double-click the preview to finish. Press Esc or right-click to cancel. You can also click the light gray labels below the preview. These temporary shortcuts apply only during capture. If a key is unavailable, follow the mouse hint under the preview. Check that the preview includes the content you need. Lefty retries the last view automatically and keeps only verified rows without asking again. Edit on the finished image. Hover over icons for labels. The controls stay neutral. Annotations support color and grayscale, and the original image retains its colors. Use the wheel to scroll and Ctrl+wheel to zoom. Press T and click to type, or M to pixelate. Save with Ctrl+S or copy with Ctrl+C before closing. Choose **OCR in workspace** only if you want text recognition. Capture works offline without FFmpeg.

Choose **Reselect area** to pause capture and stop auto-scroll. Choose **Reselect** to discard this preview and draw a new region. Choose **Back**, right-click the preview or press Esc when available to keep capturing the original region. Turn auto-scroll back on manually if needed. Enter has no effect while the confirmation is open.

## 边界与实现

- 进入截图时，左助将桌面定格在内存中供框选。长截图开始后只读取选区内的实时画面，自动检测变化并接图。移动、遮挡或切换窗口会改变该区域的内容。仅在预览窗打开时尝试注册 `Enter` 和 `Esc`，不记录按键。默认手动滚动，只有启用「自动下滚」后才向核实的前台目标投递滚轮消息，不移动鼠标。滚动截图本身不写文件、不联网、不写剪贴板。
- 单次选区最小 6 × 24 像素，单边最长 5000 像素。每张图最多 2400 万像素，成图单边最长 32767 像素。达到上限可以完成已有部分。长图可能超出系统 OCR 的尺寸限制。
- 接图时只保留各段独有的行和最新一屏，复用两块比对缓冲区。完成时一次生成长图，最后一步仍需要同时容纳分段和完整图像。若合成失败，可以重试或取消。
- 先核对整行和固定区域。遇到圆角滚动条、悬停、字形重绘或小数位移时，从变化列选取分散的采样点，比对正反方向位移，分区确认内容和接缝。光标闪烁、轻微颜色变化不会增加图像高度。过渡画面会复读，持续不匹配时暂停自动下滚，保留已核实的预览。
- 保留足够多的不同文字或图案。检测到反向滚动或匹配歧义时会拒绝接图。完全相同的两个画面无法仅凭像素分辨是否滚过一整个重复周期，建议选择包含不同正文、行号或页码的区域，并检查拼缝。
- 预览窗按物理像素定位，尺寸或显示缩放变化后重新核对工作区。优先放到右侧。系统允许时从截图中排除预览窗。如果无法排除且预览遮挡选区，取图期间会暂时把预览设为透明。
- 活动时采样定时器间隔为 18 毫秒，空闲后调到 42 毫秒。可排除预览窗时，后台读取间隔随选区大小调整为 16–40 毫秒。队列按分辨率缓存 1–4 帧，满时等到有空位再取图。实际速度取决于硬件与拼接开销。确认时停止采集，按顺序处理在途画面，再补读末屏。
- 参考 [Snow Shot 的功能范围](https://github.com/mg-chao/snow-shot)并核对了[分组件许可](https://github.com/mg-chao/snow-shot/blob/0481a9dc532b973021c66f20892ed3a5ac9ef87b/LICENSE.md)。其截图应用采用 GPL-3.0-or-later。此功能独立实现，复用项目的 Snip、PictureTools 和系统的 [WPF WriteableBitmap](https://learn.microsoft.com/dotnet/api/system.windows.media.imaging.writeablebitmap)，没有引入 Snow Shot 代码、资源或额外图像依赖。

## 复测

「重选区域」参考本仓库 [C++ 长图控制栏](../native/app/snip.cpp)，复用 WPF 预览窗、取图和框选流程。用 [合成控制器测试](../tests/App/ScrollControllerChecks.cs) 检查暂停期间无新增采样、返回后接缝连续、确认只回调一次、在途读取结束前不进入新选区，以及关闭确认窗不会触发重选。上述场景使用合成像素，不向实际窗口发送滚轮消息。

在完整版和精简版的程序目录中分别运行 `./Lefty.exe --self-test --scroll-only --capture-fixture | Write-Output`。曾复现框选后按 S 无效、浮窗夺取焦点及同形页脚误接页眉。复测覆盖选区前后入口、预览提示和位置、滚轮自动接图、取图失败自动重试、末屏确认、受限功能恢复、长图直接标注和完整导出、OCR 失败保图、固定栏和右侧窄条。Windows 激活测试窗后可能将其加宽至 202 像素，原测试误把整个客户区当作 160 像素宽的文档。现在仅核对合成位图所在的 160 × 120 区域，向专用文档控件投递两次滚轮消息，各下移 34 行。最后一帧让预览窗遮挡右侧，逐像素复核 160 × 188 的成图。[连续滚动检查](../tests/App/ScrollControllerChecks.cs)每次下移 32 行，核对 11 帧拼接后的 160 × 416 成图。

在仓库根目录运行 `./scripts/test.ps1`。合成图检查位于 [ScrollCaptureChecks.cs](../tests/App/ScrollCaptureChecks.cs)，覆盖多段拼接、重复帧、分块边界、像素格式转换、透明留白、匹配歧义、空白页边距和尺寸限制。曾遇到段落上下留白使唯一正文匹配被判为重复，已用带 18 行空白边距的样例复现并修正。单独匹配到空白仍然拒绝。

预览窗与选区之间会尽量留出 10 像素间距。空间刚好够时优先避免遮挡选区。位置测试覆盖负坐标屏幕上的右侧、左侧和下方空位。

实机复测可使用专用测试窗口显示带行号的长文档。连续下滚，检查预览自动增长、静止时不重复接图，停稳后按一次 Enter 确认，逐行核对接缝。另检查快捷键冲突时双击预览完成、右击预览取消、失败重试、超限后保留已拼部分及退出后不再取图。混合缩放的多屏仍需核对选区与浮窗位置。
