# 区域录屏 · Windows 11 x64 · 本地版 1.3.6

默认录制无声 MP4。左助使用 Windows 自带的 H.264 编码器，无需 FFmpeg 或录音组件。录屏工具栏和提示使用黑白灰，悬停可看操作名。录制内容保留原色。

1. 按 `Ctrl+Shift+3` 进入「开录」并框选。普通截图标注前按 `R` 只切换模式，保留已有选区。工作台或快写会隐藏。拖动框内或边角调整位置和大小，退格重选。先确认实时画面并关闭可能遮挡内容的通知。
2. **直接录制**　按一次 `Enter` 或点 ●，核验选区后立即开始无声 MP4，不打开设置，也不倒计时。准备阶段和首帧后的前半秒会忽略再次按下的 Enter，长按重复也不会立即停止。

   **更改选项**　点 … 打开录屏设置，选择格式和是否录音，再点 ●。缺少组件时需主动点 ↓ 允许下载并校验，取消下载即停止本次操作。组件就绪后倒计时 3 秒，期间可取消。
3. 默认无声 MP4 可以点 Ⅱ 暂停、点 ▶ 继续。如果正在读取画面，控制窗会先显示「正在暂停…」，这帧会被丢弃。看到「已暂停」后再切换到敏感内容。暂停期间不抓取画面，也不占用 10 分钟的录制额度。继续前请先核对选区内的内容。带声音或动图模式不提供暂停。
4. 点 ■ 停止并保存，文件会保存在系统「视频」文件夹下的 `Lefty` 目录，文件名含日期和时间。保存后可查看完整路径。若不想保留本次录制，点垃圾桶图标再点 ✓ 确认丢弃。确认前录制或暂停状态保持不变。点 ↩ 返回或按 Esc、回车收起确认栏。已保存的其他文件不受影响。

录制时点控制窗标题栏让它获得焦点，再按空格暂停或继续无声 MP4，按回车或 Esc 停止并保存。这些按键只在控制窗内生效。用 Tab 选中丢弃或确认按钮时，空格操作该按钮。

## 格式与声音

- MP4 使用 H.264，目标 24 帧/秒，最长 10 分钟。常规奇数宽高复制选区内最后一列或一行。默认无声录制遇到小于编码器下限的区域会补黑边至至少 146 × 50，长边超过 4096 时按比例缩小。需要提前查看输出尺寸时，请点 …。显示配置变化时会取消录制。点 … 后可选择默认播放设备的全部声音、默认麦克风或两者混音。更换设备后请重新录制。
- 点 … 后选择 GIF、APNG 或动态 WebP 可生成无声循环动图，目标 12 帧/秒，最长 30 秒。复杂画面和大尺寸会增加内存、文件体积和编码耗时。建议先缩小选区。所有格式上限为 900 万像素且单边不超过 8192 像素。
- 录制对象是固定屏幕区域。窗口移动、遮挡、鼠标、弹出的通知，以及系统声音中的其他应用都可能进入录制。控制窗使用 Windows 的[录制排除标记](https://learn.microsoft.com/windows/win32/api/winuser/nf-winuser-setwindowdisplayaffinity)。请先关闭不需要的窗口和通知。控制窗排除失败会阻止启动。
- 录屏不会覆盖已有文件。所有格式先在同一目录写入临时文件，完成后改名。请确认系统「视频」文件夹位于可写的本地磁盘，并留有足够空间。应用不会上传录制内容，系统同步工具可能同步该目录中的文件。中断、空间不足或编码失败可能留下不完整的文件。

## 高级选项按需下载

只有带声音的 MP4 和动图需要 [FFmpeg](https://ffmpeg.org/download.html)。在设置中点 ●时，左助先校验自己的本机副本，再查找 PATH 中支持 [gdigrab](https://ffmpeg.org/ffmpeg-devices.html#gdigrab) 的本地版本。找到可用程序就直接使用。

未找到时，点 ↓ 下载即可在应用内获取 [Gyan Essentials 9.1](https://www.gyan.dev/ffmpeg/builds/)（[GitHub 备用来源](https://github.com/GyanD/codexffmpeg/releases/tag/9.1)）。左助核对 ZIP、程序和许可文件的长度与 SHA-256，只将 `ffmpeg.exe` 和 `LICENSE` 放入 `%LOCALAPPDATA%\Luobi\ffmpeg-9.1-essentials`。无需选择目录、修改 PATH 或打开浏览器。遇到已有的未知文件会停止安装，避免覆盖。

只有录制声音才需要 NAudio.Wasapi。缺失时可按提示从 NuGet 直接下载，左助会核对包和 DLL 的 SHA-256。便携目录需要写入权限。停用录屏时，左助保留听写共用的 NAudio.Core。动图不使用音频组件。

## 组件来源与历史复测

早期实测机器的第一个 FFmpeg 禁用了设备，第二个为 Gyan Essentials 9.0.1，约 103 MB。直接使用首个程序会导致无法录屏，增加设备检查后第二个可用于合成视频测试。FFmpeg 作为独立程序运行，未随主程序打包或链接。不同构建的[许可条件](https://ffmpeg.org/legal.html)不同，带 libx264 的测试版本启用了 GPL。

声音使用 [NAudio.Wasapi 2.4.0](https://www.nuget.org/packages/NAudio.Wasapi/2.4.0) 及 [NAudio.Core 2.4.0](https://www.nuget.org/packages/NAudio.Core/2.4.0)，两份 DLL 共约 371 KB，支持本项目的 .NET 8。通过 Windows WASAPI 获取用户选择的声音，输出设备静音时按时钟补零，以当前用户专用管道传递给本次 FFmpeg 进程。不会写 WAV 或保存设备列表。上游[组件源码与许可](https://github.com/naudio/NAudio/tree/7c855e6737435f781dcbac782930a0de7a13cb2b)。

## 开发复测

在仓库根目录运行 `./scripts/test.ps1`。复测默认流程时，使用合成画面检查无声 MP4 的编码格式、分辨率、方向、帧率和时长，并分别检查 Enter 直录、设置内倒计时取消及同名文件保护。录制控制参考本仓库 [Windows C++ 控制栏](../native/app/snip.cpp) 的暂停、停止和取消操作，沿用 WPF 的 Esc 保存习惯。丢弃确认放在已经排除的控制窗内，编码器仅清理本次临时文件。用合成帧复测暂停时丢弃、按键重复、同名文件竞争和开始生成最终文件后的迟到操作。

曾用合成帧复现两处时序问题。系统编码器尚在准备时立刻停止可能没有样本，现先取得首帧再开放保存。5 帧样本中刻意暂停 350 毫秒，旧版始终只保存 208 毫秒。现在时间戳跳过错过的采样点，单独用可控的 24 fps 时钟核对精确帧数、方向和末帧。停止带声音的录制会拒收后续样本并请求设备停采，已排队的声音继续交给编码器收尾。此项使用合成音频测试，未启动个人设备。

此前默认 MP4 在时钟锁内读取屏幕，慢帧可能卡住控制窗刷新和暂停操作。自动停止还按自然时间倒计时，暂停会消耗录制额度。现在读帧在锁外执行，暂停请求先停表，等在途帧退出并丢弃后再显示「已暂停」。继续时根据已录时长重新计算剩余额度。等待在途帧期间保留自动停止期限。停止录制时仍保留编码器 4 秒和控制窗 6 秒的超时保护。运行上方测试命令时，[慢帧检查](../tests/App/NativeMp4Checks.cs)用合成阻塞读取验证控制窗无需等待读帧即可请求暂停，检查继续时重新读帧。[录屏控制检查](../tests/App/RecorderChecks.cs)覆盖剩余时长、暂停和达到上限的边界。

复测高级编码时，将命令中的 gdigrab 输入整体替换成 FFmpeg 的 `-re -readrate_initial_burst 0.001 -f lavfi -i testsrc=s=213x157:r=24`，动图改为 12 帧。通过同一管道传入合成 PCM，约 4 秒后请求停止，用 ffprobe 检查各轨道时长和帧数。

Gyan 9.0.1 遇到已有文件时即使拒绝写入也可能返回 0，现同时检查错误输出和帧计数，复测原文件未被覆盖。默认 H.264 缓冲使合成片段尾部的音频比视频短约 0.7 秒，加 zerolatency 后在一次复测中缩小到约 0.08 秒。WebP 动画可能只报告一个输出包，需以实际解码帧数核实。未用真实桌面、麦克风或扬声器验证录制效果。

## Recording a region

Press `Ctrl+Shift+3` to open **Roll Camera**. In a regular snip, `R` switches to recording without starting it. Drag the region or its handles to adjust, or press Backspace to reselect. Check the live area first, including notifications. Hover over the monochrome controls for their labels. Video keeps its original colors.

**Start immediately** with Enter or ●. Lefty checks the region and records silent MP4 without opening settings or starting a countdown. Held Enter and a second Enter during setup or within half a second of the first frame do not stop the recording.

**For other options**, click …, choose a format and audio inputs, then click ●. A three-second countdown starts once any required components are ready. You can cancel during the countdown. Click ■ to stop and save in the `Lefty` subfolder of your Windows Videos folder.

Click the control window title bar to focus it. Space pauses or resumes silent MP4. Enter or Esc stops and saves. To discard only this recording, click the trash icon, then ✓ to confirm. Recording stays active or paused while the confirmation is open. ↩, Esc or Enter dismisses the confirmation. When a discard or confirmation button has keyboard focus, Space operates that button.

By default, Windows encodes silent H.264 MP4 at 24 fps for up to 10 minutes without FFmpeg or audio components. For silent MP4, click Ⅱ to pause and ▶ to resume. Lefty discards any frame being read when you pause. Wait until the controls say **Paused** before displaying sensitive content, and check the region before resuming. While paused, Lefty takes no new frames and preserves the remaining recording time. Lefty repeats the last selected row or column for odd sizes. The silent encoder pads small selections to at least 146 × 50 and scales down sides longer than 4096 pixels. Open … to check output size before starting. GIF, APNG and animated WebP are silent, looping, 12 fps and limited to 30 seconds. Check whether your Videos folder syncs to cloud storage. An interrupted recording can leave a partial file.

For audio or animation, Lefty checks its verified local FFmpeg first, then looks for a local build with gdigrab on PATH. If neither is available, click ↓ to fetch and verify Gyan Essentials 9.1 in the app. Only the encoder and its license are installed. Recording audio also requires NAudio.Wasapi. If missing, Lefty offers to download and verify it from NuGet. Removing recording leaves NAudio.Core available for dictation. Cancelling a download stops this recording attempt.

## NAudio.Wasapi and NAudio.Core · MIT

Copyright 2020 Mark Heath

Copyright © Mark Heath 2026

Permission is hereby granted, free of charge, to any person obtaining a copy of this software and associated documentation files (the "Software"), to deal in the Software without restriction, including without limitation the rights to use, copy, modify, merge, publish, distribute, sublicense, and/or sell copies of the Software, and to permit persons to whom the Software is furnished to do so, subject to the following conditions:

The above copyright notice and this permission notice shall be included in all copies or substantial portions of the Software.

THE SOFTWARE IS PROVIDED "AS IS", WITHOUT WARRANTY OF ANY KIND, EXPRESS OR IMPLIED, INCLUDING BUT NOT LIMITED TO THE WARRANTIES OF MERCHANTABILITY, FITNESS FOR A PARTICULAR PURPOSE AND NONINFRINGEMENT. IN NO EVENT SHALL THE AUTHORS OR COPYRIGHT HOLDERS BE LIABLE FOR ANY CLAIM, DAMAGES OR OTHER LIABILITY, WHETHER IN AN ACTION OF CONTRACT, TORT OR OTHERWISE, ARISING FROM, OUT OF OR IN CONNECTION WITH THE SOFTWARE OR THE USE OR OTHER DEALINGS IN THE SOFTWARE.
