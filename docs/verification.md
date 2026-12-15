# 纸波纹 · Zephyr v1.3 验证报告

## 2026-12-15 · 资源占用与稳定性

Windows 11 x64，.NET 8.0.423。以本轮开始时的集成试用版和对应代码为基线。除另有说明，数字为本机合成负载的三轮中位数。托管分配按累计新分配的字节统计，峰值工作集按进程统计，两者不可互换。

应用代码对应 `9bb8424`。Windows 最后连续三次完整运行通过，每次 Screen 40、Thought 54、Delivery 62、桌面 593，共 749 项，构建零警告、零错误。集成试用目录独立通过 593 项桌面自测、15 项启动检查，附加专用窗口取图和快照时通过 594 项。确认 A、W、F、D、S、R 的模式切换及取消，实际系统取图仅限合成接收窗。中英文三主题均已渲染，复查了米白窄窗和暗色标注层。测试时 Ctrl+1、Ctrl+2、Ctrl+3 已占用，Ctrl+4 注册成功，另测替代组合注册和释放。

[macOS 26 构建记录](https://github.com/AlexZander-666/Zephyr/actions/runs/49511737835) 完成 arm64、x86_64 编译、通用包合并、临时签名、解压验签，arm64 运行器自测输出 217 条 PASS。下载 ZIP 后复核 SHA-256、CRC、Info.plist 1.3.0 和两个 Mach-O 架构。macOS 14 及以上的动图采集直接请求长边最多 960 像素，普通静态截图保持原分辨率。离屏测试覆盖尺寸换算、画笔、撤销、遮挡、GIF/APNG 编解码。没有测量真实 Mac 屏幕采集的峰值内存。未在 Intel 硬件运行，未做开发者公证、真实录屏权限、麦克风权限及第三方写入验证。

| 操作 | 原版 | 优化后 |
| --- | ---: | ---: |
| 同样捆绑 .NET 运行时、PaddleOCR 的本机目录，compact 报告存储字节 | 176,715,006 | 94,752,221 |
| 启动动画结束，快写工作集 / 专用字节 | 111.79 / 55.37 MiB | 108.32 / 52.07 MiB |
| 查看历史并隐藏 1.5 秒后，工作集 / 专用字节 | 114.16 / 55.75 MiB | 114.10 / 55.41 MiB |
| 3840 × 2160 白板连续加 24 个箭头，每次渲染 960 × 600 编辑器预览，最后合成，进程峰值工作集 | 1777.2 MiB | 249.0 MiB |
| 同一标注操作，墙钟耗时 / CPU 时间 | 4.928 / 5.297 秒 | 0.504 / 0.578 秒 |
| 30 帧长截图，完成前峰值工作集 / 含最终合成峰值 | 276.5 / 276.5 MiB | 141.2 / 274.4 MiB |
| 同一长截图，拼接耗时 / 线程托管分配 | 1087 毫秒 / 58.52 MiB | 235 毫秒 / 0.50 MiB |
| 分割 ZIP，两个 1024 × 768 随机 BGR24 图像，预热后单次线程托管分配 | 21,379,648 字节 | 13,056,344 字节 |
| 1080p MP4 合成 72 帧，FFmpeg 峰值工作集 / CPU 时间 / 峰值线程 | 98.5 MiB / 2.953 秒 / 72 | 88.6 MiB / 2.141 秒 / 19 |
| 4K MP4 合成 48 帧，FFmpeg 峰值工作集 / CPU 时间 / 峰值线程 | 298.1 MiB / 10.297 秒 / 87 | 286.7 MiB / 7.062 秒 / 31 |

- 在新旧试用目录分别执行 `compact.exe /A /S /Q`。新版逻辑长度共 176,728,989 字节，321 个文件逐个复核 SHA-256 通过。节省的是本机 NTFS 存储，不含旧版本、开发缓存或用户另行安装的语音模型。交替运行 `ZBW.exe --self-test --startup-only` 各三次，隐藏后的内存变化很小，不代表长期驻留或所有设备的表现。
- 标注使用相同的独立 WPF 驱动，逐次更新并离屏渲染，最终 BGRA 像素 SHA-256 六次相同。长图是 1601 × 900 的合成视图，每次下移 420 行，最终 1601 × 13080，逐行验证，交替五轮。真实鼠标节奏、屏幕取图和 OCR 时间另计。
- 32 逻辑核机器上以合成 BMP 管道输入测编码，保留 24 fps、CRF 20 和原分辨率。以合成 PCM 检查 H.264 / AAC，另解码 GIF、APNG 和动态 WebP。测试不代表实机持续录屏帧率。用本机已校验语音包运行 `dotnet run --project tests/Voice/Voice.Tests.csproj -c Release -- "artifacts/voice13/Zephyr Voice"`，四个模型的中文、英文、自动模式共 12 组通过。
- WPF PNG 编码器直接写 ZIP 条目会因不可定位流而抛出 NotSupportedException。改为复用一块可定位缓冲，直接向用户确认的导出文件写 ZIP。自测覆盖锁定目标、成功覆盖、裁片像素、遮挡、撤销以及关闭截图抽屉后取消后续 OCR 分块。正在执行的系统识别调用仍需返回。
- 教程自测改为等待 Loaded。独立送达曾因未取得前台或前台与剪贴板联合检查失败而停止，已将两项断言分开。测试接收器在确认焦点后仅向配对的测试程序交还激活权限。WPF 写入偶发拒绝，按 [Windows 跨线程前台激活说明](https://devblogs.microsoft.com/oldnewthing/20161118-00/?p=94745) 执行限时 WM_NULL 同步，然后完整核验目标。原因尚未唯一确定。禁止自动重写，桌面受干扰时仍须拒绝。
- 复测依次使用 `./scripts/test.ps1`、`./scripts/package.ps1 -LocalTrial` 和新目录内的 `.\ZBW.exe --self-test --snapshots --capture-fixture | Write-Output`。不同运行的检查数不相加。保留真实麦克风、系统回环、多屏混合缩放、长时间录制和第三方应用写入的实机验证缺口。

## 2026-12-15 · 截图、标注、表格与区域录制

[入口与依赖](capture-tools.md) · [长图](scroll-capture.md) · [录屏](recording.md) · [组件许可](licenses/Capture.md)

Windows 11 x64，.NET SDK 8.0.423。使用 `.\scripts\build-paddle.ps1` 验证本机增强识别组件，`.\scripts\test.ps1` 一次完整通过 Screen 40、Thought 54、Delivery 60、桌面 576 项，主程序零警告。自包含的 Windows 试用目录单独加入了可选 OCR，`ZBW.exe --self-test --startup-only` 通过 15 项，`ZBW.exe --self-test --snapshots --capture-fixture` 通过 577 项。源码版最后一次相同取图检查通过 573 项，少计的四条为启动动画条件检查。各次运行的检查数不相加。

检查包含专用测试窗取图、中文和英文系统 OCR、PaddleOCR 管道、二维码纯文本、Markdown 表格、长图连续像素与分块识别、标注撤销和扁平化遮挡、分割 ZIP。窄窗测试发现适应模式可能显示双滚动条，改为只在原大模式启用滚动，复查 480 × 525 窗口及三主题中英文渲染。FFmpeg 使用合成源和合成音频。未采集个人窗口、真实麦克风或系统声音，未验证异构显示器实际滚动。Mac 仅通过 22 个 Swift 文件的语法解析，仍需在 Mac 上运行 `bash scripts/package-mac.sh` 并检查屏幕权限。

整套脚本重复运行时，「keyboard returns to draft after reading」曾间歇失败。独立接收窗仍在前台，控件检查通过，没有按住鼠标，工作台未能重新取得前台。多等 140 毫秒也未解决，已撤回临时等待和诊断。另一轮通过了双光标检查，但在「foreground WPF write」安全拒绝写入。独立运行桌面自测可以通过。具体系统原因未确认，未放松写入或焦点检查，复测时请避免并行操作桌面。

## 2026-12-15 · GitHub 更新下载

仓库已更名为 [AlexZander-666/Zephyr](https://github.com/AlexZander-666/Zephyr)。采用仍在维护的 [GitHub CLI](https://github.com/cli/cli)（MIT）和系统文件、哈希接口，复用已登录账号，不随应用分发 CLI，不读取或保存令牌。普通启动和本地编辑不依赖网络。仅手动调用 [gh api](https://cli.github.com/manual/gh_api) 查询[最新正式版](https://docs.github.com/en/rest/releases/releases#get-the-latest-release)，按固定仓库和[资产 ID](https://docs.github.com/en/rest/releases/assets#get-a-release-asset)获取 ZIP。

发布时将正式 Release 标为 Latest。标签用 `v1.4` 或 `v1.4.1` 等两段或三段数字，可省略标签开头的 v。ZIP 名须保留 v 和相同的数字段，例如 `ZBW-v1.4-win-x64.zip`、`ZBW-v1.4-win-x64-lite.zip`、`ZBW-v1.4-macos-universal.zip`。每个平台只匹配唯一的同版包，要求 GitHub 提供 SHA-256 和有效大小，单包上限为 1 GiB。仅推送代码、草稿和预发布版不会触发下载。

用 `.\scripts\test.ps1` 复测 Windows 版本排序、平台匹配、损坏与取消清理、同名文件保护及双语三主题界面。用 `bash scripts/package-mac.sh` 在 macOS 上复测通用包。真实仓库当时最新为 v1.1，Windows 隔离构建模拟 1.0 获取轻量 ZIP 校验通过，1.3 不提示降级。Mac ZIP 仅核对远端大小和哈希，未在本机运行 AppKit。

Windows 两种 ZIP 解压后各通过 566 项自测。多次运行中曾遇到接收窗口未获焦、双光标未能返回草稿和 WPF 写入时焦点校验失败，未确认单一原因。分开构建目录仍会共享桌面焦点。复测前等待其他桌面测试结束，再依次运行 `.\scripts\test.ps1`、`.\scripts\package.ps1`、`.\scripts\package-lite.ps1`，运行时避免切换窗口。两种包均已单独通过，未修改写入条件。

## 2026-12-15 · 居中启动动画复测

Windows 冷启动使用透明、不可激活的独立小窗。窗口在鼠标所在显示器的物理中心定位，首次绘制后启动 WPF 计时。前 0.4 秒淡入，中间 0.7 秒按原始 SVG 的三笔依次扫光，最后 0.5 秒与快写或教程交叉淡化。首次教程在启动窗口消失后才开始计时。沿用 [WPF 动画示例](https://github.com/microsoft/WPF-Samples/tree/main/Animation/AnimationExamples)的原生时间线和项目自有图形，无新增运行依赖。

此前 21 像素的小标志在 0.68 秒内播放，容易错过。复测时发现直接给非透明 WPF 窗口增加分层透明样式，显示后读取不到设置的透明度。现在仅在启动期间用空窗口区域遮住原生背景，淡入时还原圆角并显示内容。专用窗口已复测空区域、按键中断和圆角恢复。测试机常规启动使用 WPF 透明回退，未实测开启真实桌面毛玻璃的设备或混合 DPI 多屏。

用下方命令的 `--startup-only` 复查居中、可见像素、透明角、焦点、交叉淡化、关闭及唤回。用 `--snapshots --capture-fixture` 检查三种底色的 `launch.png`。仅在新进程启动时播放，系统关闭动画或高对比度时直接显示目标窗口。下节 0.68 秒动效和性能数据属于上一版。

## 2026-12-15 · 历史基线 · 性能与小标志动效

Windows 11 x64、.NET 8.0.423、MSVC 14.44、Windows SDK 10.0.26100.0。本轮基线为优化前同机 v1.3。以下是合成数据结果，时间受缓存和负载影响。

| 检查 | 结果 |
| --- | --- |
| Windows Release | `scripts/test.ps1` 通过 640 项，Screen 38，Thought 54，Delivery 60，桌面 488。零警告、零错误 |
| 动效 | 首次教程折翼合拢，常规启动银光沿 Z 掠过，680 ms。检查三套主题的关键帧、隐藏中断、静态回退、焦点和快捷键唤回。预览按比例放大，实际标志是 20 或 21 个设备无关像素 |
| 截图 | 1920 × 1080 已取到的 BGR24 合成文字画面转可贴图位图，预热后 9 次中位数 25.8 → 1.4 ms。原图逐像素相同。此项不含系统取图和 OCR |
| OCR | 对 1151 × 220 中英样本交替调用 PNG 和 Gray8 接口 100 次，输出一致。另测损坏图片、非对齐行、超限和重复搜索。系统仅安装简体中文 OCR |
| 语音 | 4 个模型各跑中、英、自动模式，新旧各 12 次关键词检查通过。按同轮 12 次总耗时计，34.040 → 24.360 秒。含完整校验、解包、加载与识别。引擎和 Nano Q5 的 HTTPS 续传及整文件校验另测通过 |
| macOS | 16 个 Swift 文件仅检查语法树。折翼和扫光、OCR 候选复用、录音样本释放尚未通过 macOS 编译和实机验证 |

复测用下方及[技术说明](voice-and-capture.md)中的命令。两个 Windows 包均应包含 `Zephyr.Windows.dll`，不再分发 `Microsoft.Windows.SDK.NET.dll` 和 `WinRT.Runtime.dll`。桌面检查使用专用测试窗口，启动检查中快写和历史分别显示及收起，读到的工作集包含共享页，不能等同于私有内存。未验证实体麦克风、真实剪贴板及所有系统主题组合。

```powershell
.\scripts\test.ps1
.\scripts\package.ps1
.\scripts\package-lite.ps1
.\dist\ZBW-v1.3-win-x64\ZBW.exe --self-test --startup-only | Write-Output
.\dist\ZBW-v1.3-win-x64\ZBW.exe --self-test --snapshots --capture-fixture | Write-Output
. ./scripts/dotnet.ps1
& (Find-LuobiDotnet) run --project tests/Voice -c Release -- "artifacts/voice13/Zephyr Voice" --verify-only
& (Find-LuobiDotnet) run --project tests/Voice -c Release -- "artifacts/voice13/Zephyr Voice" --resume
```

## v1.3 初版基线

2026-12-15，Windows 11 x64，.NET SDK 8.0.423。新版加入可选离线听写、框选后立即贴图与复制，移除双端内置输入面板。详见[技术取舍、复测和下载问题记录](voice-and-capture.md)。

| 验证 | 结果 |
| --- | --- |
| Windows Release | `scripts/test.ps1` 共 616 项通过，Screen 27，Thought 52，Delivery 60，桌面 477。构建 0 警告、0 错误 |
| 取图与渲染 | `--self-test --snapshots --capture-fixture` 478 项通过。专用窗口取图，中英文及三套主题，含 390 × 420 语音设置、录音、转写、选区改变后的预览、空识别和缩略贴图 |
| 离线 ASR | Qwen3-ASR 0.6B Q4、Transcribe 2 Nano Q5 / Q8、Transcribe 2 2B Q4 各跑中文、英文、自动三种模式，合成语音 12 项关键词检查通过 |
| 安装与恢复 | Windows 引擎和 Nano Q5 从缺最后 1 MiB 的部分文件完成真实 HTTPS 续传，整文件 SHA-256 通过。2B 文件通过应用下载实现获取。另验导入篡改、取消及原文件保留 |
| macOS | 本机检查 16 份 Swift 语法树、Info.plist、两个引擎归档及脚本语法。尚未验证本版 AppKit 编译、签名、原生测试、录音、权限及公证 |

测试仅向本机引擎传入内存中生成的 SAPI 合成语音，普通话和美国英语各一句。自动模式用英语样本。结果不能作为实际麦克风、混说、噪声或方言准确率评估。桌面测试不改个人剪贴板，贴图复制功能使用隔离的写入目标验证成功、失败和关闭行为。本机 Ctrl+1、2、3 仍被其他程序占用，保留冲突提示、托盘菜单和改键入口。

## 历史记录 · v1.2

2026-12-15，Windows 11 x64 与 macOS 26 托管构建机。仅使用合成草稿和专用测试窗口。旧版本的功能限制与备用按键不适用于 1.2。

| 环境 | 通过数 | 结果 |
| --- | ---: | --- |
| Windows 屏幕取词 | 27 | 本机 OCR、筛选和异常输入 |
| Windows 编辑引擎 | 52 | 回改、中英标点和撤销 |
| Windows 独立送达 | 60 | 写入校验、拒写、回读 |
| Windows 桌面集成 | 439 | 版本迁移、50 条记录、双语动画、三主题、键位冲突、跨进程写入与模拟输入 |
| Windows 合计 | 578 | .NET 8.0.423，Release 构建零警告、零错误，测试无跳过 |
| macOS 通用程序 | 183 | [解压验签及自测](https://github.com/AlexZander-666/Zephyr/actions/runs/49487323018)，双架构编译，含 AppKit 合成按键和离屏绘制 |

### 功能与回归

- 两端均移除版本选择及降级删除。旧版配置按当前语言和主题恢复暂存颜色与轮廓。新配置无版本字段。第 51 条只替换最早一条，切换外观保留记录。退出仍清除全部内存草稿。
- Windows 七步，Mac 六步。两端演示均使用合成文字。检查中英文、明亮 / 暗黑 / 米白主题、前后翻页、跳过、重开和减少动态效果。Windows 另测真实计时推进、结束清理、只读偏好目录、前台焦点恢复和快捷键中断。Mac 检查各步起止画面差异和按钮对比度。Mac 托管环境使用减少动态效果，未验证实体设备连续动画与权限。
- Windows 测试机的 Ctrl+1、Ctrl+2、Ctrl+3 已被占用。产品固定默认布局，在托盘提示冲突，教程显示菜单路径。已验证 Ctrl+4、Ctrl+5 能注册。早期自测固定的替代组合也被占用，导致跳过注册释放检查。现先实测默认键，遇冲突时单独探测六组空闲的测试组合，验证用户改键与释放，测试配置不落盘。Ctrl+D 必须在草稿获焦、有落点时确认，按住不重复，写入后解绑。
- 首次英文教程渲染发现语言切换按钮混入中文，改用 English / Chinese，并复测英文界面。Mac 原生按钮离屏文字缺失的修复和复测见 [Mac 复核](mac-review.md)。Mac 的 Control+Q/W/R 在面板内生效，保留系统的 Control+B/E 文本导航和 Command 编辑键。全局组合仍可能与其他应用或自定义系统设置冲突。参见 [Windows 快捷键](https://support.microsoft.com/en-us/accessibility/windows/keyboard-shortcuts-in-windows)和 [Mac 快捷键](https://support.apple.com/en-us/102650)。

Mac 从快写按 Control+Q 进工作台，不保存或清除原文。继续按打开输入面板，并按拼音、英文、手写、符号的顺序轮换。测试覆盖完整循环、未提交拼音的保留和 Esc 返回草稿。英文界面初次打开输入面板仍从英文开始。

### 动画实现与复测

参考 [Microsoft WPF-Samples](https://github.com/microsoft/WPF-Samples) 的 Animation 示例（MIT）和 [WPF 动画时间线](https://learn.microsoft.com/en-us/dotnet/desktop/wpf/graphics-multimedia/storyboards-overview)。Windows 使用 WPF 的 DoubleAnimation，Mac 使用 AppKit 的 NSView 和可取消的短时任务。也评估了 [Lottie](https://github.com/airbnb/lottie-ios)，原生绘制能直接复用现有主题及实时快捷键，无需另加播放器、动画文件或联网依赖。

在仓库根目录依次执行。附加启动测试单独计 7 项，带实际取图的桌面测试共 440 项，均不叠加到 578 项。Mac 运行 `bash scripts/package-mac.sh`。Windows 未签名，Mac 只做临时签名，未做 Apple 公证、实体机录屏和辅助功能授权测试。实际使用请先保存重要文字。

```powershell
.\scripts\test.ps1
.\scripts\package.ps1
.\scripts\package-lite.ps1
.\dist\ZBW-v1.2-win-x64\ZBW.exe --self-test --startup-only | Write-Output
.\dist\ZBW-v1.2-win-x64\ZBW.exe --self-test --snapshots --capture-fixture | Write-Output
```

---

## 历史记录 · v1.1

2026-12-15，Windows 11 x64，.NET 8 SDK 8.0.423，macOS 26 GitHub 托管构建机。两个平台都使用合成草稿，未读取用户的个人窗口、剪贴板或历史。测试结果针对本次版本与环境。

| 环境 | 检查数 | 范围 |
| --- | ---: | --- |
| Windows 屏幕取词 | 27 | 本地 OCR、中英混排、拼音首字母、空白、损坏和超限输入 |
| Windows 编辑引擎 | 52 | 停顿、意群、回改、中文及英文标点、撤销、组合字符 |
| Windows 独立送达 | 60 | 目标进程、控件内容和选区复核、拒写、回读 |
| Windows 桌面集成 | 302 | 快写、历史、滚轮、快捷键、语言和主题、原生手写、拼音、模拟输入、外形、托盘和跨进程 |
| Windows 合计 | 441 | Release 构建零警告、零错误，本轮无跳过 |
| macOS 原生应用 | 132 | 通用包解压自测、快捷键、语言、主题、快写、历史、编辑、Vision、轮廓和版本切换 |

## 复现

从仓库根目录依次执行以下 PowerShell 命令。测试会激活专用接收窗口，期间不应切换应用。完整包与轻量包共用逐文件 SHA-256 解压核对和桌面测试。附加的启动自测和实际取图各自单独统计，不累加到 441 项。

```powershell
.\scripts\test.ps1
.\scripts\package.ps1
.\scripts\package-lite.ps1
.\dist\ZBW-v1.1-win-x64\ZBW.exe --self-test --startup-only | Write-Output
.\dist\ZBW-v1.1-win-x64\ZBW.exe --self-test --snapshots --capture-fixture | Write-Output
```

在 Mac 上运行 `bash scripts/package-mac.sh`。脚本分别编译 arm64 和 x86_64，合成通用程序、检查两个架构、临时签名后打包、解压、验签、运行自测并输出合成界面图。对应[构建记录](https://github.com/AlexZander-666/Zephyr/actions/runs/49479954798)。在 GitHub 托管的 Apple 芯片机器运行了测试，Intel 仅做编译和二进制架构校验。详见 [Mac 复核](mac-review.md)。

## 本轮发现和回归

- 首次启动仅创建快写和托盘，展示历史也不会创建工作台。单独的启动测试覆盖打开、保存并收起、查最近记录、按需加载工作台、返回并恢复焦点。普通模式的快捷键注册测试发现本机 Ctrl+1、2、3 已占用，随后验证备用的 Ctrl+4、Ctrl+5、Ctrl+Alt+Q、Ctrl+Alt+E，以及 Ctrl+Alt+V 均成功注册并释放。自定义键优先。
- 默认渲染和软件渲染各进行一次相同启动抽样。启动后约 1.5 秒，进程专用字节从 80,211,968 降至 54,300,672，工作集从 155,111,424 降至 125,333,504。选择软件渲染，减少小窗的常驻图形资源。此处是该机器的进程抽样，不能推算长期峰值或其他硬件表现。透明回退和对比度见[快写外观](quick-appearance.md)。
- 曾出现接收窗口尚未获焦而开始校验的失败。测试改为核对专用进程，等待 WinForms 与 WPF 接收器明确报告焦点并复核前台句柄。未放宽产品写入判断。复测覆盖真实 WinForms 和 WPF 跨进程回读。模拟输入另外验证了中文、英文、表情各只进入专用文本框一次，以及未授权版本、取消、后台、只读和密码框拒绝。
- 英文界面曾沿用拼音页、系统识别器名称、中文全角标点及测试样例。现以纯英文合成数据验证按钮、工具提示、无障碍名称、弹窗、空状态与编辑菜单。界面语言切换不翻译已写的草稿、选区、真实识别结果或主动选择的拼音候选。
- 旧的 Mac 打包参数顺序曾令 lipo 把二进制路径当作架构。已改为先传文件再传检查参数，并在新构建机完整复测。回改预览保留完整单词或加省略号，取词列表按整行显示。
- 这台 Windows 只有用户目录安装了 .NET 8 桌面运行时。Lite 入口 `Start-ZBW.cmd` 在启动子进程时设置临时运行时目录，不改系统环境变量。Windows 标准包无需运行时安装。

## 仍需注意

- 最近记录只在进程内，退出清空。Pro 预览用于体验差异，未上线真实计费。切回免费版时先提示会移除的数量。
- 本轮未在微信、浏览器、Office 等第三方应用中逐个验证控件，也未进行长时间压力测试。双光标和模拟输入均受前台与系统权限限制。用户主动搜索会交给默认浏览器。
- Windows 没有代码签名。Mac 使用临时签名，未做开发者签名和公证，未在用户实体 Mac 上授予辅助功能、录屏权限或向第三方应用实际发送文字。系统文件选择器和权限提示可能随操作系统语言显示。
- v1.0 验证记录可从原始标签读取，旧版结果不计入本轮。[旧版模块复核](modules-check.md)保留历史背景。
