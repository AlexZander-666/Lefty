# 1.3 的听写与截图

## 取舍

1. 纸波纹的快写和工作台各自管理草稿。语音识别与取词只向发起窗口交回结果，不访问送达模块。选区或草稿已经变化时听写先预览，窗口失焦或收起则取消。应用不自动切云端、不监听全局语音、不自动保存 WAV、转写历史或截图。复制操作明确写入系统剪贴板，系统可能保存历史。
2. 键盘输入交给系统输入法。移除两端的四种内置面板及 Android PinyinIME 词库。屏幕取词的首字母筛选独立实现，Windows 继续使用 ToolGood.Words.Pinyin，Mac 使用系统字符串转换。
3. [Snow Shot 的贴图交互](https://github.com/mg-chao/snow-shot/blob/0481a9dc532b973021c66f20892ed3a5ac9ef87b/snow_shot/docs/pinned-window-actions.md)把单张图片的状态留在窗口，手势和按钮共用操作，复制成功才关闭。参考了它的 [OCR 服务](https://github.com/mg-chao/snow-shot/blob/0481a9dc532b973021c66f20892ed3a5ac9ef87b/snow_shot/src/presentation/ocr/screenshotocrrecognitionservice.cpp) 与[运行时模块](https://github.com/mg-chao/snow-shot/tree/0481a9dc532b973021c66f20892ed3a5ac9ef87b/snow_shot/src/runtime)对异步任务和界面的分工。上游仓库使用[分组件许可](https://github.com/mg-chao/snow-shot/blob/0481a9dc532b973021c66f20892ed3a5ac9ef87b/LICENSE.md)，其中截图应用主要为 GPL-3.0-or-later。纸波纹沿用 WPF、AppKit 和系统 OCR，未移入 GPL 应用代码、图标或 Qt。Windows 移植了独立绘图引擎的 Apache-2.0 笔迹算法，增强识别可选用单独构建的 Rust 组件，见[截图工具和许可](capture-tools.md)。
4. 框选后先交付图像操作，再更新识别候选。关闭工具或切换草稿后到达的旧任务不得重新打开工具或占用焦点。每张贴图仅依赖原始像素，按比例展示、双击缩略及恢复不改变复制内容。最多同时 5 张，关闭即释放，退出不恢复。[滚动长图](scroll-capture.md)与[区域录屏](recording.md)按需启动，没有接入联网翻译。导出 PNG、分割 ZIP、录屏或动图须由用户明确选择。

## 生命周期与接口

Windows 版用系统自带的 Windows.Media.Ocr 和 UISettings。参考微软的 [OCR 示例](https://github.com/microsoft/Windows-universal-samples/tree/main/Samples/OCR) 和 [C++/WinRT](https://github.com/microsoft/cppwinrt)（[MIT 声明](licenses/CppWinRT.txt)），用 Windows SDK 自带头文件编译 x64 的 `Zephyr.Windows.dll`，替代随包分发的完整托管 Windows SDK 投影。该库使用静态 C++ 运行库，随程序一起解压。无需下载 OCR 服务或另装 VC 运行库。标准包通过 [SatelliteResourceLanguages](https://learn.microsoft.com/dotnet/core/project-sdk/msbuild-props#satelliteresourcelanguages) 保留中英文资源，其他系统语言回退到默认资源。保留 WPF 和 WinForms 运行时，遵循微软的[裁剪兼容性说明](https://learn.microsoft.com/dotnet/core/deploying/trimming/incompatibilities)。

截图直接冻结为全彩 BGR24 位图，识别在后台按行复制灰度像素，结束后清空临时数组。PNG 接口继续支持独立图片测试。首字母缓存只属于当前结果面板，关闭面板时释放引用。低对比度彩色文字的 OCR 结果可能随图像和系统语言包变化。修改 C++ 源码或脚本会重新编译，切换 MSVC 或 SDK 后可用 `dotnet build src/Screen -c Release -t:Rebuild` 并检查编译输出。保留整个解压目录，缺少 `Zephyr.Windows.dll` 会导致 OCR 不可用。

| 责任 | Windows | macOS |
| --- | --- | --- |
| 按键、录音状态、预览和撤销 | DictationBar、DictationAnchor | VoiceControl、VoiceTarget |
| 采集与 16 kHz 单声道 PCM | Microphone / WinMM | VoicePCM / AVFoundation |
| 文件清单、安装与校验 | VoiceStore、VoiceSettings | VoiceFile、VoicePacks |
| 识别进程 | VoiceEngine | VoiceInference |
| 选区、系统 OCR 与异步候选 | Snip、ScreenReader、PanelTools | ScreenWords、DraftTools |
| 单张置顶图片 | CapturePin | CapturePin |

[语音包清单及上游来源](licenses/Voice.md)与源码 assets/voice.json 对应。替换引擎时须核对各架构压缩包的 SHA-256、内部路径、运行库和输入输出方式。模型由应用按文件版本和摘要校验。只在转写时将已校验的引擎展开到新建的临时目录，音频通过标准输入管道传递，识别文字只从标准输出接收。标准错误不落盘。终止、任务取消或超时后释放助手。当前每段上限 60 秒，进程任务超时 180 秒。优先释放内存，每段都需要重新加载和校验。没有后台驻留服务或本机监听端口。

## 复测

Windows 根目录运行 `.\scripts\test.ps1`。默认测试无需模型，不录音、不访问个人剪贴板。额外的真实模型回归需要 .NET 8、Windows SAPI 普通话与美国英语桌面语音，在单独的目录放入当前 CPU 引擎 ZIP、Qwen、Nano Q5、Nano Q8 的原始文件。若有完整 2B 模型则一起验证。

```powershell
. ./scripts/dotnet.ps1
& (Find-LuobiDotnet) run --project tests/Voice -c Release -- "artifacts/voice13/Zephyr Voice"
```

测试用内存合成语音，逐个核对中文、英文和自动模式的关键词，不输出识别正文。显式追加 `--resume` 会连接 GitHub 和 Hugging Face，在临时副本中测试引擎和 Nano Q5 断点续传。追加 `--download-full` 会另行下载约 1.25 GB 的可选 2B 模型。日常桌面自测和打包均不带这些开关。

本次验证大文件单次传输曾遇到连接中断，未确认具体网络环节。Windows 端改用分段请求，遇中断从已写入的字节继续；若服务端回传完整文件则从头写入，最终按整份文件校验。暂停保留 .part，取消可清除。Mac 使用 URLSession，同一次会话可暂停及继续，取消或退出不保留未完成的文件。网络受限时可通过离线导入安装。若校验失败，需使用清单中的准确文件重新下载或导入，不能跳过校验。
