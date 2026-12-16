# 左助 · Windows 原生媒体

在仓库根目录执行 `.\native\media\tests\run.ps1`。它以 MSVC x64、C++20 和 C11、`/MT /O2 /W4 /WX` 在 `artifacts/media` 构建并运行独立测试。需要 Windows SDK、Media Foundation、Windows 中英文 OCR 及系统字体。测试使用离屏 DIB、D3D11 WARP 软件纹理、合成视频与 PCM，不抓取真实桌面，不打开音频端点或系统剪贴板。合成媒体成功校验后会删除。另可用 `python .\native\media\tests\verify_animation.py` 调用 Pillow 独立逐帧核验动图朝向、变色、帧数、循环与时长。

## 接口与生命周期

- 宿主在 MTA 工作线程调用 [media.h](media.h)。`Source` 只能指定一个窗口或显示器，裁剪框使用相对捕获源左上角的物理像素。静态截图的全零区域表示全幅。录屏必须明确选区，拒绝空矩形和越界矩形。图像为自顶向下的紧密 BGRA8。失去目标、帧尺寸变化、设备丢失或首帧超过三秒会失败。禁止自动切换为其他捕获目标。
- `scroll` 复用同一 WGC 会话和 D3D11 暂存纹理。以选择器隐藏后的有效实时画面为第一屏，按负载调整采样间隔；静止时等待最长 110 ms，新帧可提前唤醒。回调在工作线程同步运行，转移图像所有权后应尽快返回。调用方应先等待末帧再结束长截图。请求停止会唤醒等待线程并返回 `HRESULT_FROM_WIN32(ERROR_CANCELLED)`。
- 按显示器匹配 DXGI 适配器，使用 PMv2 物理坐标并校验源范围。仅在已建立 WGC 显示器目标且图形桥接报 `DXGI_ERROR_UNSUPPORTED` 时，允许对同一非旋转显示器尝试 Desktop Duplication。权限失败、失去目标、超时、空白画面和窗口捕获均不触发回退。若 DXGI 报告保护内容，立即停止。保留 Windows 系统捕获指示边框。参考 [Win32CaptureSample](https://github.com/robmikh/Win32CaptureSample) 和 [DXGI 帧信息](https://learn.microsoft.com/en-us/windows/win32/api/dxgi1_2/ns-dxgi1_2-dxgi_outdupl_frame_info)。
- OCR 与静音编码复用 [Ocr.cpp](../../src/Screen/Ocr.cpp) 和 [Mp4.cpp](../../src/Screen/Mp4.cpp)。原接口已同步等待系统识别完成，取消可丢弃迟到结果，不能中断已进入的系统 OCR 调用。表格识别沿用 [TableLayout.cs](../../src/Screen/TableLayout.cs) 的规则，单行或不规则表格返回 `S_FALSE`。
- 静音是录屏默认值。用户明确选择系统声音或麦克风后才打开对应 WASAPI 端点。Media Foundation 写入 H.264 和 AAC，音频按 QPC 时间对齐，缺失的回环包以静音填充。暂停关闭采集会话并清除端点缓冲，恢复后在下一视频时间戳续录。听写走独立的 16 kHz 单声道 PCM16 接口，默认最长 60 秒。
- 录屏仅接受新文件，正常结束通过 `finish`，取消通过 `stop_token`。编码失败或取消时删除本次创建的文件，清理失败返回对应的 Windows 错误。进程被强制终止时无法保证清理。
- MP4 最长 600 秒，奇数边长通过复制选区内最末行或列补齐。GIF、APNG、WebP 为无声动画，每秒 12 帧，最长 30 秒。指定音频端点缺失时报告失败，不自动切换设备。按路径后缀选择编码器，输出目录限本地。
- [imageload.h](imageload.h) 提供本地图片首帧和剪贴板 PNG、DIB 的读取接口。位图只保存在内存中，透明图像先与白底合成。[pins.h](pins.h) 的贴图在 UI 线程管理，最多保留五张。右击打开菜单，滚轮缩放，双击切换缩略图，放大时拖动图像平移，拖动标题栏移动。按 Ctrl+C 复制、Ctrl+Shift+C 复制并关闭、Ctrl+S 保存 PNG，R 旋转，H 和 V 翻转。点击穿透后，右击托盘选择「恢复贴图」。
- 截图浮层的 O 调出取词面板，X 复制全文。长图 OCR 在内存中按阅读顺序分块，每块的宽和高最多 4000 像素，边界处的字可能被截断。拼音筛选使用 GB2312 一级汉字的声母和常见词读音修正，生僻字与多音字仍建议按原文搜索。二维码和表格识别保留为库接口，截图工具栏按基准版仅展示活动命令。

## 许可和可选编码器

- 离线二维码识别采用 [quirc 92ebeb5](https://github.com/dlbeer/quirc/tree/92ebeb5430247769c13c7836e6855fd75b75c850/lib) 的四个 C 源文件和两个头文件，固定版本，未修改内容。该库无需托管运行时，适合只读 QR 需求。分发时附带 [ISC 许可](quirc/LICENSE.txt)。二维码仅返回文字，不自动打开网址。
- GIF 和 APNG 依赖 Windows WIC。WebP 使用 [libwebp 1.6.0](https://github.com/webmproject/libwebp/tree/v1.6.0) 的可选编码器。执行 `.\native\media\build-webp.ps1` 在缺少缓存时下载并校验源归档，使用 MSVC、CMake 和 Ninja 生成 `artifacts/media/WebP`。分发该目录时保留 COPYING、PATENTS、AUTHORS。主程序只在录制 WebP 时读取旁边的 `WebP/LeftyWebP.dll`，校验大小和 SHA-256 后加载。工具链差异可能改变输出哈希，只接受经过复核、与宿主固定值相符的构建。没有组件时其余功能仍可使用。

## 回归记录

1. 静音编码曾输出上下颠倒的画面。仅解码纯色帧无法发现此问题。改用上亮下暗测试图，通过 WIC 读取解码缩略图上下采样值。对 MediaStreamSource 的 BGRA 输入倒序提交扫描行，Media Foundation 路径显式设置正步幅。本机两条路径复测均为上亮下暗。
2. 带声编码曾在所有帧写入后返回 `0x80070057`。定位为 sink writer 完成并释放后再次关闭字节流。去掉重复关闭后，合成一秒视频可回读，AAC 解码得到 48,128 个立体声帧。两种编码路径还要验证已有文件保护、第 5 帧取消和未完成文件清理。
3. 合成表格使用 36 px Segoe UI 时，本机系统 OCR 会将 Project 识别为 Pr0Ject。测试改用 46 px Arial，并保留对 Markdown 结果的精确比较。此调整只提高测试样本的可读性，实际识别准确率取决于系统语言包、字体与清晰度。
4. WIC 使用固定 GIF 调色板和有序抖动时返回 `0x80070057`。改为误差扩散后，GIF、APNG、WebP 合成样本均可独立解码出 12 帧、总时长 1000 ms，且上亮下暗和循环标志正确。
5. 录屏边界测试在 384 × 224 的合成纹理上选取偏离原点的 319 × 181 区域，外圈为高蓝色值的警戒像素。初次检查错误地把 H.264 解码器分配的 192 行对齐缓冲当作有效画面，已改为按有符号步幅读取实际的 182 行。两条 MP4 路径和 GIF、APNG、WebP 均逐帧验证。运行本页第一段的两个命令复测。
6. 首次冻结的全屏画面可能与真实文档不一致。长截图移除浮层、释放鼠标，并在选区三个位置确认同一个文档窗口，再用实时首屏启动拼接。纯色帧和重叠不足会提示恢复操作。自动滚动仅由用户开启，限当前目标窗口。参考 [Snow Shot 0481a9d](https://github.com/mg-chao/snow-shot/tree/0481a9dc532b973021c66f20892ed3a5ac9ef87b/snow_shot) 的区域调整和预览交互，未引入其 GPLv3 代码。

实际显示器、真实麦克风、系统回环、权限拒绝、拔插设备、长时间音画同步、个人剪贴板和贴图交互需单独验证。上述命令验证贴图的中英文离屏绘制、缩放、按钮区域与多屏坐标。
