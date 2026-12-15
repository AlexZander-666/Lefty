# Windows 滚动截图与拼接

滚动截图在本机免费使用。它适合文档、网页正文等向下滚动且内容稳定的区域。全程由用户控制翻页和拍摄时机。

1. 按默认快捷键 `Ctrl+4`。可以在右下角点「长截图」再框选正文，也可先画选区，拖动框内移动或拖动边角调整大小，再点选区旁的「长截图」。两种顺序都可以按 `S`，原工作台或快写会自动隐藏。若入口已移除，到托盘菜单的「常用功能」恢复「截图」「滚动长截图」和「复制截图」。只保留长截图模式时，可点工作台的截图图标直接进入。
2. 点「开始」拍首屏。**把鼠标移到原文档内，手动向下滚动**，保留约三分之一旧画面，停稳后点「接图」。如滚轮无效，先点正文空白处让文档获得焦点。点「开始」和「接图」不会主动夺取焦点。可拖动标题移动控制栏，选区保持原位。
3. 按需重复。整屏没有变化时会跳过。若提示找不到重叠区，请往上回滚一小段，等内容静止后再试。之前已拼好的部分仍然保留。
4. 最后一屏也要先点「接图」。点「完成」后在工作台核对长图尺寸，可手动复制或贴图，识别文字失败时仍保留原图。点「取消」放弃整次截图。点击浮窗标题可让控制栏获得键盘焦点，此时按 Esc 可以取消。

Press `Ctrl+4` and select **Scroll** or press `S` before or after drawing the region. Lefty hides the workspace or Quick Note automatically. Select **Start** for the first view. Move the pointer over your document and scroll down manually, keeping a third of the previous view visible. If needed, click a blank spot in the document first. Wait for scrolling to stop and select **Add view** for each new section, including the last one. If matching fails, scroll back up slightly and retry. **Finish** returns the full image for manual copying or pinning. **Cancel** discards it. Click the controller title for keyboard navigation.

## 边界与实现

- 每次只读取用户框选的固定屏幕坐标。移动、遮挡或切换窗口会改变该区域的内容，拍摄前请检查选区。浮窗不监听全局按键，不注入滚轮事件。原图和结果仅留在内存里，滚动截图本身不写文件、不联网、不写剪贴板。
- 单次选区最小 6 × 24 像素，单边最长 5000 像素。每张图最多 2400 万像素，成图单边最长 32767 像素。达到上限可以完成已有部分。长图可能超出系统 OCR 的尺寸限制。
- 接图时只保留各段独有的行和最新一屏，复用两块比对缓冲区。点「完成」时一次生成长图，最后一步仍需要同时容纳分段和完整图像。若合成失败，可以重试或取消。
- 先排除顶端和底端位置不变的行，再用 KMP 比对正文，按字节核对重叠。优先匹配全宽像素。若右侧紧贴边缘有纯色滚动条，可在最多 24 像素且不超过宽度 1/14 的窄带内重试，正文像素仍须完全匹配。尽量避开固定栏、滚动条和动画。
- 正文重叠至少 12 行且不少于选区高度的八分之一（向下取整），至少有四次行间变化。检测到反向滚动或匹配歧义时会拒绝接图。完全相同的两个画面无法仅凭像素分辨是否滚过一整个重复周期，建议选择包含不同正文、行号或页码的区域，并检查拼缝。
- 控制栏使用屏幕物理像素定位。提示换行、显示缩放变化或拖动结束时，会按当前工作区重新核对边界。拍摄时保留同一窗口，避免重复隐藏、显示窗口打断焦点。
- 参考 [Snow Shot 的功能范围](https://github.com/mg-chao/snow-shot)并核对了[分组件许可](https://github.com/mg-chao/snow-shot/blob/0481a9dc532b973021c66f20892ed3a5ac9ef87b/LICENSE.md)。其截图应用采用 GPL-3.0-or-later。此功能独立实现，复用项目的 Snip、PictureTools 和系统的 [WPF WriteableBitmap](https://learn.microsoft.com/dotnet/api/system.windows.media.imaging.writeablebitmap)，没有引入 Snow Shot 代码、资源或额外图像依赖。

## 复测

在 Release 目录运行 `./Lefty.exe --self-test --scroll-only --capture-fixture | Write-Output`。曾复现框选后按 S 无效、控制条夺取焦点及同形页脚误接页眉。复测覆盖选区前后入口、原生鼠标激活消息、手动滚动后的接图、受限功能恢复、OCR 失败保图、固定栏和右侧窄条。Windows 激活测试窗后可能将其加宽至 202 像素，原测试误把整个客户区当作 160 像素宽的文档。现在仅核对合成位图所在的 160 × 120 区域，两帧相差 68 行，逐像素复核 160 × 188 的成图。

在仓库根目录运行 `./scripts/test.ps1`。合成图检查位于 [ScrollCaptureChecks.cs](../tests/App/ScrollCaptureChecks.cs)，覆盖多段拼接、重复帧、分块边界、像素格式转换、透明留白、匹配歧义、空白页边距和尺寸限制。曾遇到段落上下留白使唯一正文匹配被判为重复，已用带 18 行空白边距的样例复现并修正。单独匹配到空白仍然拒绝。

旧版在空位刚好能放下控制栏、却留不出 10 像素间距时仍会遮挡选区。现在先保证控制栏能放下，再尽量保留间距。回归样例覆盖负坐标屏幕上的右侧、左侧和下方空位，以及拖动后越界、拍摄失败重试和取消未完成的读取。

实机复测使用专用测试窗口显示带行号的长文档。依次检查接图后无漏行或重行、失败重试、超限后保留已拼部分、取消无输出及退出后不再取图。混合缩放的多屏还需核对选区与浮窗位置。
