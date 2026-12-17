# 链接下载 · Download from Link

Windows 默认全局快捷键为 Ctrl+Shift+X，已有自定义绑定优先。粘贴一条有权保存的公开 HTTP(S) 链接，按回车，选择视频、音频、字幕或全部。默认保存到系统「下载」文件夹。选择时按 Esc 返回输入框，下载中按 Esc 取消。从工作台「还有呢」打开「链接下载」可直接点文件夹图标更换目录。Windows 完整版、精简版及 macOS 均无需 Pro。

On Windows, press Ctrl+Shift+X, paste a public link, press Enter and choose what to save to Downloads. Press Esc to go back or cancel a transfer. Use the workspace menu to choose another folder.

Open **More → Download from Link**, paste one public media page URL you have permission to download, choose Video, Audio or Subtitles and select a destination. Press Esc to cancel. Existing files are preserved.

macOS 默认快捷键为 Control+Shift+B。两端均可通过右上角「…」调整保存位置和画质。支持最高、2160p、1440p、1080p、720p 和 480p。画质是视频高度上限，低于上限的可用档位也可以下载；无匹配时可以手动切回最高。音频和单独字幕不受画质限制。保存设置后，快捷输入与完整窗口共用该选择。

下载期间，六个圆点依次跳动。选择「后台下载」后窗口隐藏，传输继续。使用原快捷键或菜单可再次查看进度并取消。退出程序会终止未完成的任务。

Use **…** to choose the video resolution limit and output folder. **Download in background** hides the window and keeps the job running. Reopen the tool to check or cancel it.

两端若需同时下载三项，选择「全部」。Lefty 只解析一次页面，保存合并视频、从同一视频提取的 MP3 和可用的中英文人工字幕，优先 SRT。无可用人工字幕时只保存视频与 MP3。要尝试自动字幕，请单选「字幕」。平台验证可能导致相同链接在不同时间返回不同结果。

On macOS, press Control+Shift+B for quick access. **All** saves the video, an MP3 extracted from it and available Chinese or English manual captions in one operation. Use **Subtitles** separately for automatic captions.

- 视频保留下载或合并后的容器格式。音频转为 MP3。字幕只取可用中英文轨道，含自动字幕，可能保存多个文件。字幕模式不下载视频，不做语音转写。
- 不支持批量、直播、付费、登录或 DRM 内容。链接交给本机进程并访问来源网站，可能出现在进程参数中。不要粘贴私密链接。入口过滤显式本机和常见私网 IP，后续 DNS 解析和重定向由引擎处理。
- 不保存链接历史。临时文件在所选目录，正常完成或取消时清理。异常断电后可能残留。

## 组件

本地 Windows 试用包 Lefty-Full 和 Lefty-Lite 已包含 .NET 8 桌面运行时、yt-dlp、FFmpeg、ffprobe 和 Node.js。先完整解压，再打开 Lefty.exe，不能仅复制一个 EXE。Node.js 仅在处理 YouTube 页面时指定。平台可能要求登录、会话验证或限制访问，即使浏览器里可播放也不保证能公开下载。此功能不读取浏览器登录状态。B 站画面内嵌字幕不属于独立字幕轨。

开发时 `dotnet build` 的产物依赖系统运行时。请用 `dotnet publish src/Luobi -c Release -r win-x64 --self-contained true` 构建独立版本，精简版追加 `-p:LeftyLite=true`。两个版本应使用不同的输出目录。可用 `Lefty.exe --self-test --link-only` 无窗口检查下载界面与快捷键。

独立调用 [yt-dlp](https://github.com/yt-dlp/yt-dlp/releases) 和 [FFmpeg](https://ffmpeg.org/download.html)。Windows 将 yt-dlp.exe、ffmpeg.exe、ffprobe.exe 放到 Lefty.exe 同目录或本机 PATH。macOS 可执行 `brew install yt-dlp ffmpeg`，程序查找 /opt/homebrew/bin 和 /usr/local/bin。仅下载字幕时只需 yt-dlp。获取媒体需要联网，转码在本机进行。

参考 [link-downloader](https://github.com/MoyerZhang-Claude/link-downloader/tree/fa17df19774f73cc96d92a87db25f4fed6041fe9) 的功能范围和引擎选择。其源码采用 GPL-3.0，未复制源码或界面。复用 yt-dlp 提取器及 FFmpeg 合并和转码能力，避免引入 Python GUI、站点账号及浏览器会话。测试的 yt-dlp 2026.12.12 Windows 单文件为 23,676,803 字节。项目打包脚本未增加外部组件，分发前应另行核对各二进制所含依赖和许可。

## 复测

在 Windows 仓库根目录、.NET 8 环境下运行 `dotnet run --project tests/LinkDownload`。可选的 `python tests/LinkDownload/fixture.py` 需要 PATH 中的 yt-dlp、具备 lavfi 和 MP3 编码能力的 FFmpeg、ffprobe。它仅在回环地址提供合成媒体，直接调用下载执行层，测试 MP4、MP3、VTT 和取消清理。面向用户的入口仍拒绝回环地址。

若合成测试报 Unknown input format: lavfi，用 `where.exe ffmpeg` 核对 PATH 顺序。本机首个精简构建缺少 lavfi，将 Gyan Essentials 的 bin 目录置于测试进程 PATH 首位后复测通过。
