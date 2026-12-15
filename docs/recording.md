# 区域录屏 · Windows 11 x64

录屏免费使用。选择录屏并框选后，检查选区尺寸、格式与声音来源。选择一个新的本地文件，3 秒倒计时之后开始。倒计时期间可以取消。开始后点「停止并保存」或在控制窗内按 Esc 结束。录制期间控制窗保持置顶，不注册额外的全局按键。

- MP4 使用 H.264，目标 24 帧/秒，最长 10 分钟。保留选区分辨率，奇数宽高在右边或底边补 1 个黑色像素。默认无声，可单独选择默认播放设备的全部声音、默认麦克风或两者混音。更换设备后请重新录制。
- GIF、APNG 和动态 WebP 为无声循环动图，目标 12 帧/秒，最长 30 秒。复杂画面和大尺寸会增加内存、文件体积和编码耗时。建议先缩小选区。所有格式上限为 900 万像素且单边不超过 8192 像素。
- 录制对象是固定屏幕区域。窗口移动、遮挡、鼠标、弹出的通知，以及系统声音中的其他应用都可能进入录制。控制窗使用 Windows 的[录制排除标记](https://learn.microsoft.com/windows/win32/api/winuser/nf-winuser-setwindowdisplayaffinity)。请先关闭不需要的窗口和通知。控制窗排除失败会阻止启动。
- 只向指定文件输出，不生成其他录制文件，不覆盖旧文件。请避免选择同步盘、映射目录和链接。应用不会上传录制内容。系统同步工具可能上传所选目录中的文件。中断、磁盘空间不足或编码失败可能在所选位置留下不完整的文件。

## 可选依赖

需要独立安装[完整 FFmpeg](https://ffmpeg.org/download.html)，将可信的本地安装目录加入 PATH，重启纸波纹。无需网络服务或账号。纸波纹依次检查 PATH 下本机磁盘上的 ffmpeg.exe，使用第一个提供 [gdigrab](https://ffmpeg.org/ffmpeg-devices.html#gdigrab) 的版本。若系统安装了多个精简版，请确认支持所需的编码器。可在 PowerShell 中执行以下只读检查。

```powershell
Get-Command ffmpeg.exe -All | ForEach-Object {
    $_.Source
    & $_.Source -hide_banner -devices | Select-String 'gdigrab'
    & $_.Source -hide_banner -encoders | Select-String 'libx264|aac|gif|apng|libwebp_anim'
}
```

实测机器的第一个 FFmpeg 禁用了设备，第二个为 Gyan Essentials 9.0.1，约 103 MB。直接使用首个程序会导致无法录屏，增加设备检查后第二个可用于合成视频测试。FFmpeg 作为独立程序由用户安装，未随包分发或链接。不同构建的[许可条件](https://ffmpeg.org/legal.html)不同，带 libx264 的测试版本启用了 GPL。

声音使用 [NAudio.Wasapi 2.4.0](https://www.nuget.org/packages/NAudio.Wasapi/2.4.0) 及 [NAudio.Core 2.4.0](https://www.nuget.org/packages/NAudio.Core/2.4.0)，两份 DLL 共约 371 KB，支持本项目的 .NET 8。通过 Windows WASAPI 获取用户选择的声音，输出设备静音时按时钟补零，以当前用户专用管道传递给本次 FFmpeg 进程。不会写 WAV 或保存设备列表。上游[组件源码与许可](https://github.com/naudio/NAudio/tree/7c855e6737435f781dcbac782930a0de7a13cb2b)。

## 开发复测

运行 `./scripts/test.ps1` 中的录屏自测时只检查参数、拒绝覆盖、路径边界、双路混音和静音填充，不启动实际采集。复测编码时，将命令中的 gdigrab 输入整体替换成 FFmpeg 的 `-re -readrate_initial_burst 0.001 -f lavfi -i testsrc=s=213x157:r=24`，动图改为 12 帧。通过同一管道传入合成 PCM，约 4 秒后请求停止，用 ffprobe 检查各轨道时长和帧数。

Gyan 9.0.1 遇到已有文件时即使拒绝写入也可能返回 0，现同时检查错误输出和帧计数，复测原文件未被覆盖。默认 H.264 缓冲使合成片段尾部的音频比视频短约 0.7 秒，加 zerolatency 后在一次复测中缩小到约 0.08 秒。WebP 动画可能只报告一个输出包，需以实际解码帧数核实。未用真实桌面、麦克风或扬声器验证录制效果。

## Recording a region

Install a trusted FFmpeg build with gdigrab on the local PATH and restart Zephyr. Check your selected area and choose a new local file. Cancel during the three-second countdown or select **Stop and save** once recording starts. Pressing Esc in the control window also stops recording. MP4 uses H.264 at 24 fps for up to 10 minutes. System output and microphone audio are opt-in. GIF, APNG and animated WebP are silent, looping, 12 fps and limited to 30 seconds. Everything shown in the selected region, including notifications, may be captured. Avoid synced folders. An interrupted recording can leave a partial file at the chosen location.

## NAudio.Wasapi and NAudio.Core · MIT

Copyright 2020 Mark Heath

Copyright © Mark Heath 2026

Permission is hereby granted, free of charge, to any person obtaining a copy of this software and associated documentation files (the "Software"), to deal in the Software without restriction, including without limitation the rights to use, copy, modify, merge, publish, distribute, sublicense, and/or sell copies of the Software, and to permit persons to whom the Software is furnished to do so, subject to the following conditions:

The above copyright notice and this permission notice shall be included in all copies or substantial portions of the Software.

THE SOFTWARE IS PROVIDED "AS IS", WITHOUT WARRANTY OF ANY KIND, EXPRESS OR IMPLIED, INCLUDING BUT NOT LIMITED TO THE WARRANTIES OF MERCHANTABILITY, FITNESS FOR A PARTICULAR PURPOSE AND NONINFRINGEMENT. IN NO EVENT SHALL THE AUTHORS OR COPYRIGHT HOLDERS BE LIABLE FOR ANY CLAIM, DAMAGES OR OTHER LIABILITY, WHETHER IN AN ACTION OF CONTRACT, TORT OR OTHERWISE, ARISING FROM, OUT OF OR IN CONNECTION WITH THE SOFTWARE OR THE USE OR OTHER DEALINGS IN THE SOFTWARE.
