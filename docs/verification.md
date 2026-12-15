# 纸波纹 · Zephyr v1.2 验证报告

2026-12-15，Windows 11 x64 与 macOS 26 托管构建机。仅使用合成草稿和专用测试窗口。旧版本的功能限制与备用按键不适用于 1.2。

| 环境 | 通过数 | 结果 |
| --- | ---: | --- |
| Windows 屏幕取词 | 27 | 本机 OCR、筛选和异常输入 |
| Windows 编辑引擎 | 52 | 回改、中英标点和撤销 |
| Windows 独立送达 | 60 | 写入校验、拒写、回读 |
| Windows 桌面集成 | 439 | 版本迁移、50 条记录、双语动画、三主题、键位冲突、跨进程写入与模拟输入 |
| Windows 合计 | 578 | .NET 8.0.423，Release 构建零警告、零错误，测试无跳过 |
| macOS 通用程序 | 183 | [解压验签及自测](https://github.com/AlexZander-666/Luobi/actions/runs/49487323018)，双架构编译，含 AppKit 合成按键和离屏绘制 |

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

在 Mac 上运行 `bash scripts/package-mac.sh`。脚本分别编译 arm64 和 x86_64，合成通用程序、检查两个架构、临时签名后打包、解压、验签、运行自测并输出合成界面图。对应[构建记录](https://github.com/AlexZander-666/Luobi/actions/runs/49479954798)。在 GitHub 托管的 Apple 芯片机器运行了测试，Intel 仅做编译和二进制架构校验。详见 [Mac 复核](mac-review.md)。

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
