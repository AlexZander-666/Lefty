# 听写与截图 · Windows 1.3.6 与 macOS

## 取舍

1. 左助的快写和工作台各自管理草稿。听写结果交回发起窗口。Windows 普通截图的取词结果在工作台显示，独立截图的取词结果单独显示。两者都不自动向外部应用写入。Windows 版切页、收起、最小化或失焦时会停麦并继续本机转写。需要核对的结果留在原编辑框旁，按 Esc 可取消。应用不自动切云端、不监听全局语音、不自动保存 WAV、转写历史或截图。复制操作明确写入系统剪贴板，系统可能保存历史。
2. 键盘输入交给系统输入法。移除两端的四种内置面板及 Android PinyinIME 词库。屏幕取词的首字母筛选独立实现，Windows 继续使用 ToolGood.Words.Pinyin，Mac 使用系统字符串转换。
3. [Snow Shot 的贴图交互](https://github.com/mg-chao/snow-shot/blob/0481a9dc532b973021c66f20892ed3a5ac9ef87b/snow_shot/docs/pinned-window-actions.md)把单张图片的状态留在窗口，手势和按钮共用操作，复制成功才关闭。参考了它的 [OCR 服务](https://github.com/mg-chao/snow-shot/blob/0481a9dc532b973021c66f20892ed3a5ac9ef87b/snow_shot/src/presentation/ocr/screenshotocrrecognitionservice.cpp) 与[运行时模块](https://github.com/mg-chao/snow-shot/tree/0481a9dc532b973021c66f20892ed3a5ac9ef87b/snow_shot/src/runtime)对异步任务和界面的分工。上游仓库使用[分组件许可](https://github.com/mg-chao/snow-shot/blob/0481a9dc532b973021c66f20892ed3a5ac9ef87b/LICENSE.md)，其中截图应用主要为 GPL-3.0-or-later。左助沿用 WPF、AppKit 和系统 OCR，未移入 GPL 应用代码、图标或 Qt。旧版绘图和增强识别组件仍保留在源码中，见[组件许可](licenses/Capture.md)。
4. Windows 版用「截个der」（`Ctrl+4`）定格桌面并打开[截图](capture-tools.md)。单击选窗口，拖动框选。拖动框内移动选区，拖动边角调整大小。框选前按 `B` 切换原工作台或快写的显隐并重新定格，`H` 或 `F1` 切换工具栏。选「一截到底」（`S`）进入[长截图](scroll-capture.md)，选「开录」（`R`）进入[区域录屏](recording.md)。这两项自动隐藏原窗口。录屏模式框选后按一次 `Enter` 直接录制无声 MP4，点 … 选择格式和声音后点 ● 则保留 3 秒倒计时。工具栏可选「抄张图」（`C`）复制截图、「贴这儿」（`P`）置顶、「薅文字」（`O`）取词和「全抄走」（`X`）复制识别全文。取词后在工作台面板中涂抹选择文字，再点「复制」或「插入」。
5. 关闭工具或切换草稿后到达的旧任务不得重新打开工具或占用焦点。贴图可移动和缩放，双击切换缩略，复制始终取原图。最多同时 5 张，关闭即释放，退出不恢复。
6. Windows 完整版在工作台和快写默认开启中英互译。停输约 450 毫秒后用[随包模型](licenses/Translation.md)在本机翻译。混合文本可点「中」或「EN」切换目标语言，复制译文不会覆盖原稿。按 `Ctrl+Q` 或点「啥意思」切换开关。精简版没有此功能，听写和截图与完整版相同。

## Windows 听写准备

在工作台或快写按 `Ctrl+W`，或点「听我说」。缺少引擎或模型时会先打开「语音设置」，此时不录音。按 `Ctrl+Shift+W` 也可直接打开设置。两个版本均自带 NAudio.Core，若文件缺失，可按提示下载修复。语音和截图窗口的图标支持悬停查看名称。设备、模型、时长和来源选项保留文字。

1. 选择 Qwen3-ASR、Transcribe 2 Nano Q8 或「双模型」。听写语言自动识别，旧版语言设置也会转为自动。双模型优先使用 Qwen，只有 Nano 可用时使用 Nano。需要固定使用 Nano 时请直接选它。
2. 点未安装模型右侧的 ↓ 下载，在弹窗选「国内链接」（模型用 HF Mirror，引擎用 GH-Proxy）或「国外链接」（Hugging Face 和 GitHub）。缺少共享引擎时会先下载引擎。每个文件通过大小和 SHA-256 校验后自动导入，对应行变为「已安装」。如需安装两个模型，分别操作两行。
3. 下载时可查看来源和进度。点 Ⅱ 暂停并保留断点，点 ▶ 继续，点进度条旁的垃圾桶取消并删除当前文件的下载进度。失败后可重试或改选来源，应用不会自动换源。已有文件时，在对应行点 ↓，再点弹窗下方的文件夹图标，选择[指定版本的原始 ZIP 和 GGUF](licenses/Voice.md)。
4. 点 ✓ 保存麦克风、时长和模型偏好。回到草稿框按 `Ctrl+W` 开始录音，再按一次在本机转写，按 Esc 取消。

左助沿用已配置的语音包目录。新安装默认使用 `%LOCALAPPDATA%\Luobi\Lefty Voice`，旧版 `Zephyr Voice` 目录仍可用。

「最长录音」可选 30、60、120 或 300 秒，默认 60 秒。点 ✓ 应用后对下次录音生效。收起或切页后，原草稿和选区都未变时，文字会直接填回原处，可用 `Ctrl+Z` 整段撤销。原窗口仍显示但失去焦点，或文字、选区、输入法状态等不允许直接写回时，请回到原窗口核对结果，再点「复制」「插入」或「替换选区」。退出时尚未保存的内容会清除。

**Windows dictation** — In **Voice Settings** (**Ctrl+Shift+W**), choose a microphone, model and time limit (30, 60, 120 or 300 seconds). Language detection is automatic. **Dual models** prefers Qwen and uses Nano when only Nano is available. Hover over the icons for their names. Click ↓ next to each missing model. Choose **China mirror** or **Original source**, or use the folder icon for each local archive or model. A model download includes the shared engine if needed. Lefty imports each verified file into the configured folder or the default `Lefty Voice` folder. Use Ⅱ to pause, ▶ to resume, or the trash icon beside progress to discard an unfinished download. Choose another source after a failure. Click ✓ to save preferences. Return to the draft, press **Ctrl+W** to record and again to transcribe locally, or Esc to cancel.

Switching pages, hiding the window or losing focus stops the microphone and keeps the transcription going. Lefty can insert the result into an unchanged draft while hidden. Press **Ctrl+Z** to undo the insertion. If the draft or selection changed, or the visible window lost focus, return to the original editor to review, copy or insert the result.

**Windows capture** — `Ctrl+4` opens the selector. In recording mode (`R`), press Enter once for immediate silent MP4. Choose … for settings, then click ● for a three-second countdown. See the [capture guide](capture-tools.md#截取窗口或区域) for independent snips during simulated typing.

## Windows 听写有波形却没有文字

点「听我说」或按 `Ctrl+W` 后，先核对录音条的设备名称，再到「语音设置」检查麦克风和模型。系统默认输入可能指向远程软件或混音软件的虚拟通道，波形变化不能证明人声已经传入。默认使用 WinMM 的 WAVE_MAPPER。手动选择只在「应用」后保存[音频端点 ID](https://learn.microsoft.com/windows/win32/coreaudio/endpoint-id-strings)。再次录音时按 ID 重新枚举，打开后、提交录音缓冲区前再次核对，设备不在或身份不唯一时停止。不会自动改用另一只麦克风。

旧逻辑会直接忽略绝对峰值不足 0.001 的输入，并把低电平和识别器空结果显示成同一条错误。合成普通话衰减到原振幅 0.001 倍后，旧逻辑直接返回空文本。现在复用已有 [NAudio.Core 的 BiQuadFilter](https://github.com/naudio/NAudio/blob/master/NAudio.Core/Dsp/BiQuadFilter.cs) 抑制直流偏移和低频漂移。普通电平保留原始数据，弱信号的增益上限为 32 倍。无有效信号、输入过低、收到信号但没有文字分别提示。没有额外的云服务、模型或设备权限。NAudio 的许可见[录屏说明](recording.md)。

在 Windows 上用 `dotnet run -c Release --project tests/Voice/Voice.Tests.csproj -- "<已安装语音包目录>"` 复测，使用内存中的中英文 SAPI 合成语音。包含双模型自动中文、微弱人声、直流与低频干扰、静音、常量偏移和取消。该命令不会打开麦克风，不能验证真实通道的人声转发或硬件热插拔。

## 生命周期与接口

Windows 版用系统自带的 Windows.Media.Ocr 和 UISettings。参考微软的 [OCR 示例](https://github.com/microsoft/Windows-universal-samples/tree/main/Samples/OCR) 和 [C++/WinRT](https://github.com/microsoft/cppwinrt)（[MIT 声明](licenses/CppWinRT.txt)），用 Windows SDK 自带头文件编译 x64 的 `Lefty.Windows.dll`，替代随包分发的完整托管 Windows SDK 投影。该库使用静态 C++ 运行库，随程序一起解压。无需下载 OCR 服务或另装 VC 运行库。标准包通过 [SatelliteResourceLanguages](https://learn.microsoft.com/dotnet/core/project-sdk/msbuild-props#satelliteresourcelanguages) 保留中英文资源，其他系统语言回退到默认资源。保留 WPF 和 WinForms 运行时，遵循微软的[裁剪兼容性说明](https://learn.microsoft.com/dotnet/core/deploying/trimming/incompatibilities)。

截图直接冻结为全彩 BGR24 位图，识别在后台按行复制灰度像素，结束后清空临时数组。PNG 接口继续支持独立图片测试。首字母缓存只属于当前结果面板，关闭面板时释放引用。低对比度彩色文字的 OCR 结果可能随图像和系统语言包变化。修改 C++ 源码或脚本会重新编译，切换 MSVC 或 SDK 后可用 `dotnet build src/Screen -c Release -t:Rebuild` 并检查编译输出。保留整个解压目录，缺少 `Lefty.Windows.dll` 会导致 OCR 不可用。

| 责任 | Windows | macOS |
| --- | --- | --- |
| 按键、录音状态、预览和撤销 | DictationBar、DictationAnchor | VoiceControl、VoiceTarget |
| 采集与 16 kHz 单声道 PCM | VoiceInputs / Microphone / VoiceSignal / WinMM | VoicePCM / AVFoundation |
| 文件清单、安装与校验 | VoiceStore、VoiceSettings | VoiceFile、VoicePacks |
| 识别进程 | VoiceEngine | VoiceInference |
| 选区、系统 OCR 与异步候选 | Snip、ScreenReader、PanelTools | ScreenWords、DraftTools |
| 单张置顶图片 | CapturePin | CapturePin |

[语音包清单及上游来源](licenses/Voice.md)与源码 assets/voice.json 对应。替换引擎时须核对各架构压缩包的 SHA-256、内部路径、运行库和输入输出方式。模型由应用按文件版本和摘要校验。只在转写时将已校验的引擎展开到新建的临时目录，音频通过标准输入管道传递，识别文字只从标准输出接收。标准错误不落盘。终止、任务取消或超时后释放助手。Windows 每段最长 300 秒，转写进程超时 180 秒。优先释放内存，每段都需要重新加载和校验。没有后台驻留服务或本机监听端口。

## 复测

以前窗口失焦和编辑框隐藏都会直接取消任务，切换到「最近」也会丢掉待核对的听写结果。Windows 版沿用[原生版的草稿定位检查](../native/app/draft_target.h)和[时长选项](../native/app/devices.cpp)，按收音、转写和核对三个阶段分别处理。WinMM 缓冲区在后台准备，开始采音前复查窗口、焦点和草稿。录音中离开窗口就停止收音，隐藏状态的转写回调不会激活窗口。用下方常规命令运行[合成听写检查](../tests/App/DictationChecks.cs)和[语音设置检查](../tests/App/VoiceSettingsChecks.cs)，覆盖隐藏、切页、复制到测试接收器、撤销、取消后迟到的结果和录音上限。真实麦克风及长时录音需要另测。

Windows 根目录运行 `.\scripts\test.ps1`。默认测试会检查随包翻译模型，无需下载语音包，不录音、不访问个人剪贴板。额外的真实语音模型回归需要 .NET 8、Windows SAPI 普通话与美国英语桌面语音，在单独的目录放入当前 CPU 引擎 ZIP、Qwen、Nano Q8 的原始文件。下例假定文件放在 `artifacts/voice13/Lefty Voice`，可替换为已有的语音包目录。

```powershell
. ./scripts/dotnet.ps1
& (Find-LuobiDotnet) run --project tests/Voice -c Release -- "artifacts/voice13/Lefty Voice"
```

测试用内存合成语音，逐个核对中文、英文和自动模式的关键词，不输出识别正文。显式追加 `--resume` 会联网，在临时副本中测试引擎和 Nano Q8 断点续传。该测试使用自动选源，可能访问 GH-Proxy、HF Mirror、GitHub 和 Hugging Face。日常桌面自测和打包均不带这个开关。

用 `Lefty.exe --self-test --components-only --snapshots` 可单独复测设置和安装流程。此前共享引擎已安装时，界面仍会等模型下载结束才更新引擎行。现在每个文件安装后都刷新状态。[语音设置检查](../tests/App/VoiceSettingsChecks.cs)用临时目录模拟引擎安装完成、随后模型失败，核对引擎状态及重试范围。[下载检查](../tests/App/VoiceStoreChecks.cs)在内存中模拟两组来源、断点续传、校验失败和旧设置迁移。真实网络和麦克风需要单独验证。

本次验证大文件单次传输曾遇到连接中断，未确认具体网络环节。Windows 端改用分段请求，遇中断从已写入的字节继续；若服务端回传完整文件则从头写入，最终按整份文件校验。暂停保留 .part，取消可清除。Mac 使用 URLSession，同一次会话可暂停及继续，取消或退出不保留未完成的文件。网络受限时可通过离线导入安装。若校验失败，需使用清单中的准确文件重新下载或导入，不能跳过校验。
