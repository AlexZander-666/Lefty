# Windows 滚动截图与拼接

滚动截图在本机免费使用。它适合文档、网页正文等向下滚动且内容稳定的区域。全程由用户控制翻页和拍摄时机。

1. 按默认快捷键 `Ctrl+4`，在框选前按 `S` 或点「长图 S」。框选正文，避开固定页眉、页脚、滚动条和动画。拖动浮窗标题可以移动控制栏，选区保持原位。
2. 点「开始」拍首屏。向下滚动，保留约三分之一旧画面，停稳后点「接图」。每次拍摄时浮窗暂时隐藏，回来后标题会显示当前长图的宽和高。
3. 按需重复。整屏没有变化时会跳过。若提示找不到重叠区，请往上回滚一小段，等内容静止后再试。之前已拼好的部分仍然保留。
4. 点「完成」交回已拍图像。最后一段也要先点「接图」。点「取消」或在控制栏有焦点时按 Esc 可放弃整次截图。

Press `Ctrl+4` (default), then `S` for **Scroll**. Select a stable area without pinned headers, scrollbars or animations. Select **Start** for the first view. Scroll down manually, keeping about a third of the previous view visible. Let scrolling settle and select **Add view** for each new section, including the last one. If matching fails, scroll back up slightly and retry. **Finish** returns the views already joined. **Cancel** discards them.

## 边界与实现

- 每次只读取用户框选的固定屏幕坐标。移动、遮挡或切换窗口会改变该区域的内容，拍摄前请检查选区。浮窗不监听全局按键，不注入滚轮事件。原图和结果仅留在内存里，滚动截图本身不写文件、不联网、不写剪贴板。
- 单次选区最小 6 × 24 像素，单边最长 5000 像素。每张图最多 2400 万像素，成图单边最长 32767 像素。达到上限可以完成已有部分。长图可能超出系统 OCR 的尺寸限制。
- 接图时只保留各段独有的行和最新一屏，复用两块比对缓冲区。点「完成」时一次生成长图，最后一步仍需要同时容纳分段和完整图像。若合成失败，可以重试或取消。
- 只自动去除等宽图像的纵向重叠。先按行计算摘要，以 KMP 前缀表比对前图尾部和新图头部，再逐字节核对重叠区域。重叠至少 12 行且不少于较短图片高度的八分之一（向下取整），至少有四次行间变化。无有效匹配或有多个符合条件的匹配时不自动拼接。过长的重复图案、视频、浮动工具条及重绘后像素变化都可能干扰判断，请检查拼缝。
- 编辑器的「向下拼接」和「向右拼接」保留两张图的完整像素范围，不缩放或去重，左上对齐，空处透明。按块复制，单个临时像素缓冲最多 512 KiB。生成新图时原图和成图可能同时占用内存。
- 参考 [Snow Shot 的功能范围](https://github.com/mg-chao/snow-shot)并核对了[分组件许可](https://github.com/mg-chao/snow-shot/blob/0481a9dc532b973021c66f20892ed3a5ac9ef87b/LICENSE.md)。其截图应用采用 GPL-3.0-or-later。此功能独立实现，复用项目的 Snip、PictureTools 和系统的 [WPF WriteableBitmap](https://learn.microsoft.com/dotnet/api/system.windows.media.imaging.writeablebitmap)，没有引入 Snow Shot 代码、资源或额外图像依赖。

## 复测

在仓库根目录运行 `./scripts/test.ps1`。合成图检查位于 [ScrollCaptureChecks.cs](../tests/App/ScrollCaptureChecks.cs)，覆盖多段拼接、重复帧、分块边界、像素格式转换、透明留白、匹配歧义、空白页边距和尺寸限制。曾遇到段落上下留白使唯一正文匹配被判为重复，已用带 18 行空白边距的样例复现并修正。单独匹配到空白仍然拒绝。

实机复测使用专用测试窗口显示带行号的长文档。依次检查接图后无漏行或重行、失败重试、超限后保留已拼部分、取消无输出及退出后不再取图。混合缩放的多屏还需核对选区与浮窗位置。
