# 左助 · Lefty Windows 验证记录

## Windows 1.3.7 · 彩色标注与中性控件

1.3.6 在选色、取色及合成三处都对画笔执行灰度转换，导致输出丢失颜色。本版在截图、长图与图片编辑器共用 16 种颜色，恢复彩色文字、图形、画笔、序号和半透明高亮。高亮与其余标注独立选色。遮挡仍固定为不透明黑色，马赛克和模糊沿用原逻辑，画面外框、文字输入底板、手柄和光标保持黑白灰。

串行运行 `./Lefty.exe --self-test --capture-ui-only --snapshots | Write-Output`，用调色菜单选中黑色后逐像素检查灰底选区，再用红箭头核对复制和 PNG 回读。用 `--scroll-only --capture-fixture` 检查长图末端的紫色笔迹、金黄高亮、黑色遮挡和撤销重做。全套另核对编辑器取色保持原 RGB，双语、三主题和教程样例保持一致。

## Windows 1.3.6 · 并行操作、灰阶控件与窄窗口

- 已移除第三方软件卸载逻辑、工作线程、界面、教程和默认组合键，保留旧配置枚举值，避免后续编号变化。检查从旧配置载入后无入口，原 Ctrl+Shift+G 可以重新分配。
- 原先打开截图和切换桌宠会取消模拟输入。现在使用独立选择器，桌宠临时不取焦点，无法排除时隐藏。输入进行中截图会在受核验的字符边界暂停。再次确认时校验原窗口、输入框、内容和选区，无法验证立即停止。测试仅用专用接收窗。旧默认 Ctrl+F 若未占用新键则迁移为 Ctrl+5，其他自定义保留。
- Ctrl+S 主动覆盖剪贴板。先准备 UTF-16 数据，再通过 Windows [OpenClipboard](https://learn.microsoft.com/windows/win32/api/winuser/nf-winuser-openclipboard) 获取写入权，短暂占锁时有限重试，成功后才交给 [SetClipboardData](https://learn.microsoft.com/windows/win32/api/winuser/nf-winuser-setclipboarddata)。只在发布成功后记入最近。清空后若系统拒绝接收，原剪贴板内容无法保证恢复，草稿会保留。后台 OCR、图片复制仍检查剪贴板版本。
- 录屏框选按一次 Enter 直接开始无声 MP4，点 … 才进设置。设置不再显示固定说明文字，保留进度、错误和丢弃确认。截图选区、浮动工具条与文字框使用灰阶，输入底板不再半透明，从而避免底图颜色透出。「赏你了」爱心保留原红色。使用现有矢量图标和 WPF 模板，无新增运行库。系统高对比度保留原生辅助设置。
- 工作台缩窄会多次重排。旧版横向放宽后会把被撑开的高度当作用户指定高度。按物理像素向下取整测量宽度，最后核对视口高度，先利用草稿空余空间再增高，达到屏幕上限时保留滚动。单独拖左右边缘不覆盖原高度。310 DIP 宽度复测顶部三行、底部两行，240 DIP 延迟约束、228 DIP 极短工作区和小数宽度均有单独断言。
- 用 `--self-test` 分别加 `--typing-only`、`--quick-only`、`--avatar-only`、`--capture-ui-only`、`--record-only`、`--home-only`、`--shortcuts-only`、`--components-only`、`--tour-only` 复测。首页、更多、常用和快捷键页验证单击退出、Shift 范围、Ctrl 增减及组合追加。专用送达窗口在运行中的置顶程序下曾出现命中及焦点失败。现仅将合成目标置顶，保持真实命中、前台、焦点和正文检查。窗口受干扰时仍会拒绝写入。

## Windows 1.3.5 · 托盘、版本并存与左键多选

原 WPF 程序让所有目录共用启动锁和唤回事件，先运行旧版会使新版在创建图标前退出。安装文件单独存在不会占锁。Windows 也可能将已成功注册的图标收进折叠区。现场检查曾在 1.3.4 精简版运行时取得该进程图标的有效矩形，因此不能断言每次都发生了启动冲突。

- 保留同一副本唤回机制。现在按实际可执行文件路径摘要、版本、版型生成隔离的锁和事件。旧版保留草稿和已占用的热键，另一副本不重复自动显示桌宠，成为主副本后重试缺失按键。1.3.5 各副本保存设置时合并不同顶层字段的改动，日计数只合并本地增量。同一字段以最后保存为准，旧版不参与新锁协议。
- 复用项目的 WinForms NativeWindow 和系统 [Shell_NotifyIcon](https://learn.microsoft.com/windows/win32/api/shellapi/ns-shellapi-notifyicondataw)，按窗口句柄与编号区分图标。收到任务栏重建广播、重新启动或手动恢复时优先更新再补注册，另每分钟用 [Shell_NotifyIconGetRect](https://learn.microsoft.com/windows/win32/api/shellapi/nf-shellapi-shell_notifyicongetrect) 检查注册是否仍在，失败后重试。系统[折叠与常显偏好](https://learn.microsoft.com/windows/win32/shell/notification-area)由用户决定。右击左上角标志也能直接打开托盘菜单。未新增依赖。
- 在各版程序目录运行 `./Lefty.exe --self-test --tray-only | Write-Output`。测试名和配置文件均隔离。新旧实例路由检测、两个独立 Shell 图标、丢失广播、延迟重试、前一实例释放热键后的接回以及设置合并均需通过。套件不重启资源管理器，不退出其他 Lefty 实例。
- 依次运行 `./Lefty.exe --self-test --home-only --snapshots | Write-Output` 和 `./Lefty.exe --self-test --shortcuts-only --snapshots | Write-Output`。首页复用 WPF 鼠标捕获和现有拖放逻辑。切换捕获时系统可能同步重放移动事件，测试先使专用按钮取得捕获再模拟长按，转交期间忽略重放。检查划选轨迹、框选、原地松手、整组跨栏、移入和移出更多、菜单插入线、存储后顺序、取消和临时确认保护。两处旧回归曾在单项回收及恢复布局的组合断言中断，已拆分诊断，未确定最初原因。检查窄窗口、三主题和中英文下固定的更多和收起图标不显示按键，功能绑定及辅助技术信息保留。

## Windows 1.3.4 · 连续滚动、常用布局与教程

长图自测曾停在首屏恢复后的连续采样。两份间隔取得的栈都显示，主线程在更新预览的 BitmapSource，后台在用同一帧创建可写裁片并进入 MediaSystem.Startup。未直接观测到原生锁的归属。现用 WPF 自带的 CopyPixels 先读完独有的 Bgr24 行，随后从独立像素创建并冻结条带。最终合成使用独立目标缓冲区，在所有源读取结束后解锁，避免额外分配整张长图的托管副本。复用 [WPF 位图接口](https://github.com/dotnet/wpf/tree/main/src/Microsoft.DotNet.Wpf/src/PresentationCore/System/Windows/Media/Imaging)，无新增依赖或联网操作。

在程序目录串行运行 `./Lefty.exe --self-test --scroll-only --snapshots --capture-fixture | Write-Output`。检查奇数宽度、多块拼接、尺寸上限、500 毫秒限时的主线程停顿、取消及重选后释放。连续 8 次向专用文档投递滚轮消息，最后一次后立即确认，核对所有 466 × 972 个正文像素。固定侧栏和滚动条会随所选区域分段保留，应尽量只框正文。自测如遇前台变动会停止，检查预览是否激活、专用文档是否仍在前台、像素差异和读取次数，保持原焦点校验。合成的 S 键事件仍会读取实体修饰键，测试前限时等待释放，防止误触保存。PowerShell 直接重定向图形程序输出可能先返回 0，需要使用上述管道或等待专用进程退出，再核对日志末尾的独立通过标记。

在同一目录依次使用 `--self-test` 加 `--home-only`、`--shortcuts-only`、`--tour-only` 和 `--components-only`。初始常用项与原首页一致，移除回归使用明确指定的保留项。检查空列表与旧布局迁移、跨栏排序、拖入更多后快捷键仍可用、显式移除的依赖、短窗口菜单滚动及模拟输入确认。英文第 7 课原先超出说明区，检查改键、清空、冲突、双语长键和窄窗口。语音以合成响应检查共享引擎先安装、模型失败后保留引擎状态、来源选择及校验后自动导入，不开麦。

## Windows 1.3.4 · 连续截图、文字标注与离线启动

在 1.3.3 对应源码上复现了编辑状态仍被当作框选中的问题。现在只在有确定选区且放开鼠标后接受下一次截图。使用系统 DWM 暂时隐藏编辑窗，关闭后按相反顺序恢复。运行 `Lefty.exe --self-test --capture-ui-only --snapshots`，检查三层截图、文字选区、撤销、过期取词、剪贴板变更和双语三主题。运行 `Lefty.exe --self-test --scroll-only --capture-fixture`，检查重选前暂停、放弃重选恢复采集、长图编辑与再截图。实机多显示器及输入法候选窗另测。

原文字框按每次更新后的宽度左移，提交时按整张图重新折行。现在按图像像素保留正文起点与可用栏宽，独立清除每次输入的文本撤销记录。检查中英长串、右下角、拖动、新行、取消、再次截图后返回，以及纯文字导出不带控件外观。

在 3840 × 2160 固定随机底图上放置 36 个序号，逐次渲染 960 × 540 预览，再提交局部马赛克并合成整图。用 `Lefty.exe --self-test --interaction-bench` 复测，首行预热，第二行依次记录重复折叠 250 次、预览、马赛克、整图合成的毫秒数，当前线程托管分配 KiB 及导出像素 SHA-256。原实现把整图合成提前到马赛克提交时，性能比较要合计两个阶段。局部滤镜仍读取已提交的遮挡、文字及其他滤镜，1∶1 合成跳过底图缩放滤镜，不改变缩放预览。透明度与奇数边界另作逐像素回归。

旧精简版仅引用外部运行时，在没有桌面运行时的设备上不能启动。两版现在均使用 .NET 8 SDK 的自包含发布。脚本检查随包许可、运行时文件、依赖清单、解压文件摘要及 CoreCLR、CoreLib、WPF 实际加载路径。精简版同时排除翻译模型和推理库。首次分版预检时，听写测试仍要求精简版保留默认 Ctrl+Q，和该版的快捷键规则冲突。现分别检查完整版禁止覆盖默认翻译键、精简版允许用户主动分配已释放的键，并另测旧配置中显式自定义的翻译键仍不冲突且不触发。桌宠复用仓库 `assets/Lefty-pet.lzms` 与系统 Cabinet 解压接口，按需加载。用 `--self-test --avatar-only` 核对 50 套服装、63 个动作、待机与 3,200 组中间帧、隐藏和恢复。

专项复测曾出现一次 RichEdit 首个换行后目标检查拒绝，另一次单行拒绝后合成正文回读不符。前者只知道整组校验未通过，不能认定是光标位置。保留原有前台、控件、权限、选区、容量及正文核对，任何不匹配立即停止。复测用 `Lefty.exe --self-test --typing-only` 和全套脚本，禁止自动续写。听写测试另发现连续切页后在控件模板完成布局前读取可见性，现在先完成专用窗口布局再断言。

## 2026-12-16 · Windows 托盘恢复、更新和语音镜像

旧检查只读取 [WinForms NotifyIcon](https://github.com/dotnet/winforms/blob/v8.0.0/src/System.Windows.Forms/src/System/Windows/Forms/NotifyIcon.cs) 的可见性和图标属性。资源管理器尚未准备好时，属性不能证明系统接收了注册请求。参照仓库中的原生版，改用系统自带的 [Shell_NotifyIconW](https://learn.microsoft.com/windows/win32/api/shellapi/nf-shellapi-shell_notifyiconw) 返回值和 [TaskbarCreated 广播](https://learn.microsoft.com/windows/win32/shell/taskbar#taskbar-creation-notification)，保留 WinForms 菜单和图标编号 1。此路径离线运行，不引入第三方二进制。优先更新现有图标，失败才新增。两者均失败时按 250 毫秒到 8 秒退避，成功或退出即停。

运行 `./scripts/test.ps1 -Snapshots -CaptureFixture`。使用合成失败、重复广播和退出后的延迟回调检查重试逻辑。另用真实 Shell 注册专用自测图标，检查最小化恢复、草稿及工作台标志右键菜单。注册成功不代表常显。更换安装路径后仍需检查时钟旁的折叠区。应用不修改系统偏好。未在用户会话强制重启资源管理器。

旧版只读取 GitHub 最新一条发布，可能遇到其他平台或 C++ 包。用 `./Lefty.exe --self-test --components-only --snapshots | Write-Output` 检查多个正式版、版型缺失、损坏摘要、同名冲突、取消和双语布局。语音测试另覆盖按所选来源下载、失败不自动换源、手动切换来源后续传、暂停与损坏文件拒绝。真实网络复测可复制已校验的 GGUF 到独立测试目录中的同名 .part，截去末尾 1 MiB 后续传，核对 [固定清单](../assets/voice.json) 中的 SHA-256。不要截断使用中的模型。

## 2026-12-16 · Windows 多行模拟输入与录屏首帧

**本轮实测**　Windows 专用接收窗口中的多行 `Edit` 和 `RichEdit` 均已通过[跨进程模拟输入检查](../tests/App/TypingChecks.cs)。CRLF、LF、CR、U+2028 和 U+2029 五种分隔符均转换为目标控件的换行格式。选区前后原文、连续空行及末尾换行回读正确，Enter 按键事件为零。单行框和容量不足的目标均在首字符写入前拒绝，原文不变。

该 `RichEdit` 向 UI 自动化报告的是 `Document`，同时提供可写的 `ValuePattern`。旧判断只接受 `Edit`，会误拒这个目标。[模拟输入](../src/Luobi/SimulatedTyping.cs)仅在已核实原生多行 `RichEdit` 时接受这一类型，仍要求前台焦点、控件身份、非密码及可写状态明确。[换行处理](../src/Delivery/WriteTarget.cs)直接插入段落分隔符，不使用剪贴板。专用控件的结果不代表任意网页或自定义编辑器均支持。

增加逐字光标核对后，曾在 RichEdit 的第一处换行后中断。复现时焦点和选区、正文长度均正确，窗口样式改变了 `0x00200000`（[垂直滚动条](https://learn.microsoft.com/en-us/windows/win32/winmsg/window-styles)）。现仅在多行输入过程中忽略水平和垂直滚动条显隐，仍核对其余样式、编辑权限、光标和容量。使用 [EM_REPLACESEL](https://learn.microsoft.com/en-us/windows/win32/controls/em-replacesel) 插入分隔符后核对前后正文。复测覆盖五种换行和首字符前拒绝超限，若测试接收窗口失去前台，停止输入后仍需单独复测。

在完整版、精简版各自的程序目录中用 PowerShell 逐条复测。模拟输入只针对专用接收窗口，录屏使用临时目录中的合成画面。不要同时运行两份桌面自测。

```powershell
.\Lefty.exe --self-test --typing-only | Write-Output
.\Lefty.exe --self-test --tour-only | Write-Output
.\Lefty.exe --self-test --record-only | Write-Output
```

- **模拟输入**　用中英文、表情和混合换行的合成草稿替换专用控件内的选区，回读时统一换行表示，逐项核对上述结果。另测密码框、只读、目标不明、切换焦点和中途取消。单行输入仍应逐字完成。检查 4,096 个 UTF-16 代码单元的上限，拒绝制表符和换行以外的控制字符。
- **确认与保存**　用中英文教程核对「不让粘贴？」和「真敲了啊」的名称与自定义确认键。手工检查时，在专用编辑框核对目标，30 秒内按默认的 `Ctrl+F` 确认。切换焦点、点「停止」或按默认的 `Ctrl+3` 中断，检查已输入部分。普通 `Ctrl+S` 的保存并复制由完整自测中的[快写检查](../tests/App/QuickChecks.cs)单独覆盖。
- **前台焦点**　本轮桌面验证中，其他程序曾取得系统前台焦点，专用测试窗因此失焦。具体程序及触发原因未确认。出现中断时保留失败阶段和焦点判断结果，避免输出窗口标题、草稿或目标正文。待桌面空闲后串行复测对应项目，保留前台窗口、控件身份和可写性检查。
- **冷启动后立即停录**　编码器准备可能同步完成，依赖异步等待来决定停止时机的测试会受到运行环境影响。[录屏回归](../tests/App/NativeMp4Checks.cs)改为在[第一帧取完后的回调](../src/Luobi/NativeMp4.cs)中立即请求停止。检查只取到这一帧、保存成功，再用 `MediaClip` 打开 MP4 并核对时长大于零。该检查使用合成画面，真实屏幕和音频仍需另测。

The dedicated Windows Edit and RichEdit receivers passed the multiline test. All five separators produced native line breaks. Blank lines, the trailing break and text around the selection matched the expected result. Neither receiver reported an Enter key event. Single-line and over-capacity targets rejected the draft before any text was entered. The RichEdit receiver exposed a UI Automation Document with a writable ValuePattern. The Document case requires a verified native multiline RichEdit control.

Run the three checks above separately in each Windows edition. Verify that simulated typing leaves the clipboard alone and refuses unverified, password or read-only targets. Keep the 30-second confirmation and interruption checks. Ordinary Ctrl+S still saves and copies.

Another application took foreground focus during desktop verification. The trigger remains unknown. Rerun the affected test in isolation with all focus checks intact. The cold-start recording test now requests a stop in the first-frame callback, checks for exactly one capture and reopens the MP4 with MediaClip to verify a positive duration.

## 2026-12-16 · 长图误报与原图编辑

09:30 版依赖像素行完全一致。圆角滚动条与侧栏同时变化、文字抗锯齿差异和小数滚动都可能破坏整行匹配，单帧失败还会立刻显示「重叠不足」。新版保留原来的精确路径，参考仓库 [C++ 版](../native/core/scroll.cpp) 在失败时从运动列估计位移，按区域复核正反方向、细节与接缝。静止光标和微小颜色波动不应造成增长。过渡帧复读后仍有歧义时保留原图，不显示重叠警告。首屏可以手动重取，已有拼接结果不会被重置。

在程序目录运行 `./Lefty.exe --self-test --scroll-only --snapshots --capture-fixture | Write-Output`。检查 [拼接器](../tests/App/ScrollCaptureJoinChecks.cs)、[控制窗](../tests/App/ScrollControllerChecks.cs) 和 [排版文档夹具](../tests/App/ScrollDocumentChecks.cs)。固定侧栏、移动圆角滚动条和时钟同屏，向专用窗口投递 8 次滚轮消息，正文 466 × 972 逐像素核对。长图完成后不自动取词。明亮、暗黑和米白下检查 6200 像素高的图，浏览到底部、文字和遮挡、全图与原位置切换、复制及主动取词。单步跨过大片空白时仍可能缺少可信匹配，连续分数滚动的高度误差实测最多 1 像素。

## 2026-12-16 · Windows 1.3 截图回归

以 02:27:43 的 WPF 快照为基础，对照本仓库原生版 08:29:52 的选区、拼接和编码行为。参考 [C++ 选区处理](../native/app/snip.cpp)、[贴图](../native/media/pins.cpp) 和 [边缘扩展](../native/media/framecopy.h)。使用已有 Windows SDK、WPF 与项目的 C++/WinRT 编码桥。普通截图仍使用内存定格图，长截图和录屏读取实时选区。未改人物、启动动画、字标和应用图标资源。

- 在便携目录运行 `./Lefty.exe --self-test --capture-ui-only --snapshots | Write-Output`。验证尺寸不合法时保留选区、录屏调框、独立截图取消、贴图穿透与托盘恢复、全尺寸复制和 PNG 输出。马赛克此前会出现平滑渐变和末块偏移，现按选区边缘裁切，离屏核对边角像素。PNG 剪贴板格式在内存中验证，不改系统剪贴板。
- 运行 `./Lefty.exe --self-test --record-only | Write-Output`。Windows H.264 曾拒绝 128 × 128 等尺寸，现对小画布补边、长边超过 4096 的等比缩放。读取范围仍为原选区。合成源实测小尺寸、超宽、奇数边、暂停后继续及暂停时停止。外部编码先写独占创建的临时文件，失败不覆盖目标。真实音频设备、实际显示器切换需另测。
- 运行 `./Lefty.exe --self-test --scroll-only --capture-fixture | Write-Output`。空白首帧等待重采。整行匹配失败时，对固定侧栏之间的正文验证位移和重叠，检测小块动态标题。三帧合成窗口拼出 160 × 188，逐像素一致。自动下滚默认关闭，目标变化和无进度停止已用模拟目标验证。未验证第三方窗口接收滚轮消息，连续动画及分数像素位移仍可能需要回滚重试。

## 2026-12-16 · Windows 工作台外观

打包检查曾停在工作台创建窗口期间。用本地 dotnet-stack 仅采样本次自测进程，观察到 SourceInitialized → SizeWorkspace → Loaded → Editor.Focus → TrySetFocus，以及输入服务注册等待。现将 Loaded 的焦点补偿放到输入队列，窗口活动且尚无焦点时才执行。完整版解压启动自测通过，仍有一次 ShowHelper 内较长的等待，未证实延迟根因已消除。复测在解压目录执行 `./Lefty.exe --self-test --startup-only | Write-Output`，区分进程启动到首窗的耗时和动画自身时长。独立 Delivery 测试后续重跑通过 78 项。

原版 022743 与圆角版在同一桌面执行 `--self-test --typing-only` 时，合成多行框曾在首字符后报告 `caret=False, focus=True`。仅在 WinForms 测试接收器禁用输入法组合后，34 项模拟输入检查通过。保留真实编辑器的输入法设置、目标校验和逐字符光标检查。另一次测试出现鼠标按下和焦点离开，按预期中止。复测时串行运行该命令，避免同时操作前台。独立 Delivery 测试也曾在第 47 项后等待 WPF 窗口句柄超时，可用 `dotnet run --project tests/Delivery/Delivery.Tests.csproj -c Release` 单独复查。

工作台、快写、设置、结果面板和教程沿用系统字体、原控件及焦点顺序。窗口使用 WPF 圆角边框，不对整窗做模糊处理。功能图标沿用项目内的 [Lucide 路径](licenses/Lucide.txt)，无需联网或新增依赖。Lefty 人物、闪电标志和字标保留原图。运行 `./scripts/icons.ps1` 可从同一份闪电轮廓重建 EXE、托盘及网站图标。用 `--self-test --snapshots` 核对双语、三主题、窄窗口和启动中间帧。换目录后，已固定的 Windows 快捷方式可能仍指向旧版。

复测中曾观察到工作台编辑框已报告激活，但前台 HWND 仍属于外部窗口。另一次 Delivery 第 46 项在焦点切换后中断。两处夹具现在都给跨进程激活留出有限等待时间，不改写目标、焦点及正文验证。单次通过不能排除系统前台干扰。一次精简版快照测试在折叠后恢复草稿的组合断言处中断，后续在同一桌面串行自测通过。为区分原因，后续只记录是否有裁剪及字符总数，绝不输出正文。复测命令为 `./scripts/test.ps1 -CaptureFixture`。

## 主程序双版本打包

在仓库根目录用 PowerShell 串行打包，避免两个桌面自测争抢焦点。`-BundleFolder` 只接受 `build-yyyyMMdd-HHmmss` 格式的目录名，两种 ZIP、解压目录和校验值会放在 `dist/` 下的同一新目录。命令只生成本机文件，不上传 GitHub。

```powershell
$folder = "build-" + (Get-Date -Format yyyyMMdd-HHmmss)
.\scripts\package.ps1 -BundleFolder $folder
.\scripts\package-lite.ps1 -BundleFolder $folder
```

- 完整版自带 .NET 8 桌面运行时和[离线中英翻译](licenses/Translation.md)。检查 `Translation/zh-en` 和 `Translation/en-zh`，分别验证识别方向、生成译文和复制后保留原稿。
- 精简版自带 .NET 8 Desktop Runtime x64。运行 `Lefty.exe`，确认工作台和快写无翻译入口，快捷键、收藏和教程无翻译项，发布目录与 `Lefty.deps.json` 均不含翻译模型、Translation.dll、ONNX Runtime、Tokenizers 和 Tensors。两版分别验证截图、听写和录屏。
- 在两版程序目录分别运行 `.\Lefty.exe --self-test --avatar-only --snapshots | Write-Output`，再手动核对小闪电的两只黑眼睛、无嘴造型和短脚、「换装」的原样与八件配饰。日常装扮保持黑白灰，圣诞帽和新春帽可带节日点色。
- 右击 Lefty，从「来个活儿」逐一播放 [18 种内置动作](../src/Luobi/AvatarWindow.Hop.cs)。检查「小短腿开转」折返时双脚各自转出涡流，「滑一圈」脚底与滑板接触，「空中翻个跟头」有扑翅、翻身和落地。核对「原地翻跟头」「倒栽葱」「躲进纸箱」「打个喷嚏」的起止姿势，以及「没电了」倒下、充电、弹起的顺序。核对它能返回起点，打字打断时不抢焦点，在飞行中拖动后应记住新位置。关闭「桌面跑跳和飞行」只停自主移动。关闭「闲时小动作」后应仍能手动点播。另测高对比度、关闭系统动画、靠屏幕边缘及多屏混合缩放。
- 分别在两版程序目录运行 `.\Lefty.exe --self-test --startup-only | Write-Output`。在中英文与明亮、暗黑、米白主题下核对圆角外框、线条图标和 Léfty 字标。查看应用图标、托盘图标与[启动动画](../src/Luobi/LaunchLight.cs)中的无嘴双眼小闪电。启动动画约 1.6 秒，检查居中、轻跳、眨眼、淡出、输入跳过和关闭动画后的直接显示。
- 用模拟 GitHub 正式版及隔离目录验证「有新花样吗」。检查只在主动请求后获取 `Lefty-looks-v1.json`，通过 SHA-256 校验后在「换装」和「来个活儿」出现新内容，无需升级主程序。缺少附件、校验失败或数据无效时原包应保持可用。[外观包](lefty-pack.md)只含数据，尚未公开发布，实际联网更新仍待验证。

Full bundles the .NET 8 Desktop Runtime and offline translation. Lite also bundles the x64 desktop runtime and excludes translation controls, models and inference libraries. Test both packages separately. Verify the 13 lessons in Full and 12 in Lite. In **Do a trick**, check all 18 built-in actions. Look for a separate swirl at each foot in **Whirlwind dash** and a skateboard under both feet in **Skate break**. Check **Loop the loop**, **Flip in place**, **Head over heels**, **Box hideout** and **Achoo**. In **Low battery**, Lefty should fall over, recharge and spring back up. Check all nine built-in **Wardrobe** options and independently toggle **Roam the desktop** and **Idle gestures**.

Check the grayscale pixel interface and Léfty wordmark in Light, Dark and Ivory. Compare the two-eyed lightning bolt with no mouth on the app icon, tray icon and 1.6-second startup animation. Verify the hop, blink, fade and keyboard interruption.

Use a mock release and isolated storage to test **Get new looks**. Verify SHA-256 before installing the data-only `Lefty-looks-v1.json` pack. Confirm that new items appear in the same two menus without updating the app. Test failures with a missing attachment, wrong digest or invalid data and verify that the previous pack survives. No pack has been published yet. Live updates remain unverified.

## 2026-12-16 · Windows 截图与交互复测清单

在 Release 或便携程序目录中逐条运行 `.\Lefty.exe --self-test` 并追加下列参数，命令末尾接 `| Write-Output` 查看结果。各组串行运行。带 `--snapshots` 的检查会将合成画面写入本机临时目录。以下列出检查范围，旧版通过次数只适用于当时的构建。

- `--capture-ui-only --snapshots` 检查[原位标注](capture-tools.md#原位标注与本地保存)。选区内以原图像素记录笔迹，复用已有的标注历史和 PNG 编码器。核对缩放、撤销重做、马赛克叠加、`T` 输入文字时不误触截图命令、`M` 选取马赛克和 `Ctrl+S` 合成保存。中文输入法候选确认另需实体键盘验证。
- `--scroll-only --capture-fixture` 检查[长截图](scroll-capture.md)。旧版窄条取样失败无法自动回退，列表悬停变色也会破坏连续匹配。检查首屏失败重试、窄条读取失败回退整帧、滚轮连续接图、右侧蓝框和浅绿末屏、浅灰提示、悬停操作、回滚恢复及一次确认时只接入已验证的末屏。只对专用合成窗口发送滚轮消息。自测模式不注册实际临时快捷键。模拟注册失败后点击两条鼠标提示，另需手测物理键与预览区双击或右击。成图直接在长图编辑器中标注和保存，按截图快捷键可暂时切换到新截图。
- `--home-only --snapshots` 核对「真敲了啊」在「还有呢」与首页上下栏之间双向拖拽，松手不执行，点击后仍需在外部文本框单独确认。「复制所选」仅在最近记录中。检查右上角心形图标、打开「赏你了」即显示「谢啦，祝你天天开心哦！」及两种收款图切换。问候与支付无关，复测不付款。
- `--tour-only --snapshots` 检查 [Windows 教程](../README.md#第一次使用)的目录、快捷键回退、语言切换、三套主题和减弱动效。完整版 13 步，精简版跳过翻译后共 12 步。检查第 2、7、8 步的拖拽、标注和滚动中间帧，确保保存提示不遮住选框。模拟输入确认与卸载核对在完整版为第 11、12 步，在精简版为第 10、11 步。
- `--uninstall-only --snapshots` 使用合成文件头、模拟命令和返回状态，勿用已安装的软件做破坏性验证。部分厂商的 NSIS 卸载程序在语言选择时仍可能显示「安装向导」。[本机判定逻辑](../src/Luobi/BcuCore.cs)参考 [NSIS 文件头的卸载和静默标志](https://raw.githubusercontent.com/kichik/nsis/master/Source/exehead/fileform.h)。复测应拒绝明确的安装、修复和静默命令，重新核对程序身份和安装记录。只在厂商下一页明确显示卸载且软件名正确时继续。若只有安装或修复，取消并跳过清理。模拟测试不能证明真实 Everything 卸载或清理结果。

## 2026-12-16 · 交互与打包前回归

Windows 在根目录运行 `./scripts/test.ps1 -CaptureFixture -Snapshots`。只向专用测试窗口投递滚轮消息。用 `./scripts/package.ps1 -SideBySide` 生成便携包。发布目录内的完整自测必须先通过才创建 ZIP，解压后逐文件比对并检查冷启动。macOS 的打包脚本也会在压缩前运行自测。

- **取图与长图**　原来要等整屏取图、锁定位图后才开始建立工具栏。现在用 Windows GDI 的自顶向下 BGR24 位图，在后台取图的同时准备工具栏，首帧完成前不显示选择器。采用系统自带的 GDI、WPF 与项目已有的拼接器，离线运行，无新增运行库。2560 × 1440 合成内存位图预热后交替测 10 对，取图阶段中位数 17.88 → 7.32 ms，连同离屏预览 104.05 → 91.20 ms，渲染像素的 SHA-256 全部一致。早期图源直接借用 GDI+ 的临时绘图上下文，像素不一致，已废弃该批数据。实际热键到首帧延迟未测。用合成窗口复测奇数宽度、定格裁切、连续两次滚动与控制栏遮挡。
- **首次录屏保存**　旧版在 Windows 编码器初始化期间停止，可能尚未请求任何样本，因而没有成片。先在选区内取得首帧，再开放停止并保存，结束后不继续取图。用 `./Lefty.exe --self-test --record-only` 在全新目录复测立即停止、奇数边长、2560 × 1440 短片、画面方向和同名文件保护。该复现不能排除其他编码器、权限或存储错误。
- **卸载状态**　旧版把进程树第一个非零返回码当作卸载失败，跳过了后续注册项核对。用 `./Lefty.exe --self-test --uninstall-only` 分别启动自己的无害辅助进程返回 0 和 128，模拟 Windows 错误及注册项变化。非零返回且安装记录已消失时须提示核对，不授权清理。旧界面中的 128 无法追溯具体来源。不要用用户安装的软件做破坏性测试。
- **布局、滚动与焦点**　用 `--home-only`、`--shortcuts-only`、`--tiles-only` 和 `--avatar-only` 配合 `--self-test` 逐组复测。两张原始收款图来自用户，按需解码，以项目已有 ZXing 比较显示结果与原码，测试不输出码值。检查快捷键页顶部拖动命中区、分组状态、压缩和恢复、空草稿、滚轮细分、松手前最后一次拖动、取消与焦点恢复。曾遇到弹出菜单提前关闭、专用送达窗口未取得前台和快写在等待译文时失去前台。原因未确认。保留原断言和拒写规则，新增前台归属分类，不读取外部窗口标题。串行复测时送达 78 项和带专用取图的桌面集成 1,976 项通过。随后一次发布目录检查在翻译前未能激活第二个工作台，已在创建 ZIP 前中止。复用工作台仍复现失焦，诊断确认一次初次翻译完成时前台属于测试进程外的窗口。现将翻译回归放在跨进程测试前独立运行，翻译过程中不重新抢焦点，关闭专用接收器前另行验证工作台已取得前台。复测仍须同时检查译文和焦点，单次通过不能排除偶发干扰。
- **键盘统计**　[KeyStats](https://github.com/debugtheworldbot/keyStats) 采用 MIT 许可。只参考每日按键总数、按本地日期重置和重启保留的功能设计。沿用左助两个编辑框的事件，不引入上游全局输入监视、鼠标跟踪、同步服务、代码或二进制。统计文件仅含日期、总数和开关，测试使用隔离路径。

## 2026-12-15 · 单快捷键与按需下载

- 旧配置前八项直接保存主键，其余组合键曾另存到数组。加载时先去掉附加绑定，再校验冲突和注册快捷键，其他功能保留数组首项或明确的空值。运行 `Lefty.exe --self-test --shortcuts-only --snapshots` 和主自测，核对旧设置往返、覆盖、清空和多选拖动。工作台开关现为「闪现」，保存仍会同时复制。
- 语音和带声音录屏共用 NAudio.Core，移除录屏不得删掉语音仍需的文件。若现有 DLL 的哈希不符，保留文件并提示使用全新目录。语音包长度相同但实际校验失败时，只在内存标记失败项，重新下载或导入成功后清除标记。用 `Lefty.exe --self-test --components-only --snapshots` 检查应用内下载、取消、完整性校验和重试。测试中的网络请求使用合成响应。
- 录屏默认无声 MP4 不依赖可选组件。运行 `Lefty.exe --self-test --record-only` 复测生成、解码、方向、同名保护与依赖检查。高级格式使用本地编码器，缺失时允许直接下载 [Gyan FFmpeg 9.1](https://github.com/GyanD/codexffmpeg/releases/tag/9.1)，固定归档和两个目标文件的大小与哈希。测试过隔离目录中的真实归档解包，未录制个人屏幕。

## 2026-12-15 · 定格、选字、工作台和卸载复测

- 截图原来在每次取图时等待合成器、反复查询窗口，再把整屏位图交给透明窗。普通定格改用不透明选择器，复用图像和窗口几何，按渲染帧合并鼠标移动。仅在窗口显隐变化时等待必要的合成。合成图预热后七次中位数，1080p 预览约从 92 降至 42 毫秒，4K 从 255 降至 168 毫秒。该测量不包括物理热键、真实桌面取图和显示器刷新。用 `--self-test --scroll-only --capture-fixture` 复核跨块像素、负坐标、边框、焦点和控制栏避让。多屏混合 DPI 尚需真机复测。
- OCR 强制沿用原图短行会在右侧留空。文字块现按可用宽度换行，原始字符索引用于复制及插入。拉高时 WPF 会延后父级布局失效通知，导致结果和草稿同时增高，现同步重测。用 `--self-test --tiles-only --snapshots` 复测宽度、长图、手动缩放、选择与单次撤销。
- 左上角 Léfty 是固定的窗口拖动区域。旧布局中遮挡输入框的图标吸附到上栏或下栏。「找个东西」与「滚」默认在首页，只在收纳后进入「还有呢」。托盘独立。运行 `--self-test --home-only --snapshots` 和 `--self-test --shortcuts-only --snapshots`，复查菜单互斥、旧名检索、星标和多选排序。此前从未显示的角色原来随设置保存为关闭且无坐标，升级后首次自动显示，已有坐标的隐藏偏好保留。
- 「滚」使用 [BCU 的安装器与残留识别逻辑](licenses/BCU.md)。旧逻辑按带版本及架构的显示名找目录，漏掉了以产品短名命名的目录。新逻辑要求独立路径证据。仅检查父进程退出会错过子卸载器，现等待关联进程完成，再观察注册项稳定消失。用 `--self-test --uninstall-only --snapshots` 检查退出码、权限错误、取消、注册项重现、部分清理与结果页。真实软件只读核查和模拟卸载不证明具有实际删除权限。
- 桌面自测仍可能因前台切换在 Delivery 第 26/66 项或快写翻译阶段中止。串行复测，保留原有前台与目标校验。旧测试以可能已失效的 PresentationSource 构造按键事件曾报空引用，现走与真实按键相同的分发方法，先检查工具栏和选区。未证实空引用的外部诱因。

## 2026-12-15 · 早期工作台、动画人物与截图录屏构建

- 顶部和底部工具栏随内容换行。「更多」和「收起」独立于滚动内容，首行为它们预留实际宽度。窄窗隐藏字标后再放大，之前可能把已折叠的提示宽度算成零。重新测量完整快捷键后再决定显示哪些提示。用 `Lefty.exe --self-test --home-only --snapshots` 检查窄窗、整栏移位、收纳、恢复、旧位置及右上角顺序。手工复核时按住菜单项拖出，确保不触发该项，Esc 取消。
- 首次长图预览展开时控制窗会重新定位。旧测试直接移动控制窗与该定位互相干扰，现等预览布局完成再覆盖专用测试窗口，核对选区内的像素和浮窗透明度。

- 三个已移除的命令仅保留 Windows 枚举标识，以便旧设置可读取。原卸载命令虽存在，但底栏创建过程排除了所有「更多」项。现在卸载默认出现在底栏和托盘，也可拖入「更多」。运行 `Lefty.exe --self-test --home-only --snapshots`、`Lefty.exe --self-test --uninstall-only`，核对跨栏交换、自由布局、重置和模拟卸载，勿操作真实软件。
- `Lefty.exe --self-test --avatar-only --snapshots` 检查 Lefty 透明背景、左右手击键、输入打断闲时动作、轻摸反馈、导入头像与错误恢复。使用合成按键与独立配置，不读取其他应用的输入。动画算法与许可见 [KuroCat](licenses/KuroCat.md)。
- `Lefty.exe --self-test --scroll-only --capture-fixture` 检查定格裁切、自动接图和失焦恢复。只检测横条时，等距文本可能让所有采样条落在行间空白。增加纵向采样，实际拼接仍逐行比对。固定轨道右侧留白曾导致接图失败，现验证两帧中滑块颜色、大小、位移和轨道。末屏失败时保留预览，允许补拍或明确选择保留已有部分。
- `Lefty.exe --self-test --record-only` 使用合成帧验证原生 MP4。首轮解码时上下颠倒，已按 Media Foundation 的 RGB 行序反向复制，并解码核对顶部色块。仅 Windows 主程序启用托管 WinRT 投影，包内需要 Microsoft.Windows.SDK.NET.dll 和 WinRT.Runtime.dll。下面历史版本的排除规则已不适用。
- Delivery 测试曾在第 2 项坐标命中或第 6 项焦点校验间歇中止。改用居中的专用窗口、统一 DPI 和字段中心点后仍出现过，外部原因未确认。翻译测试在上一个前台窗口关闭后曾遇到工作台未激活，现保留前一个窗口直至检查结束，并分别检查翻译前后焦点。串行复测 `./scripts/test.ps1`。产品的目标、焦点和写入校验不变。

## 2026-12-15 · 首页、快写、双光标与截图选区

- Windows 保留语音修复版的输入设备选择和信号处理。在仓库根目录用 `scripts/test.ps1` 串行检查。另用 `dotnet run -c Release --project tests/Voice/Voice.Tests.csproj -- "<语音包目录>"` 测试合成语音，不连接麦克风。不要并发运行使用前台窗口的套件。
- 之前每 35 毫秒轮询一次会漏掉短点击。双光标开启期间使用 [Windows Raw Input](https://learn.microsoft.com/windows/win32/api/winuser/nf-winuser-registerrawinputdevices) 检测鼠标左键，注册失败时才轮询。关闭或隐藏编辑框即解除订阅。只在同一参考窗口和可确认的非编辑控件上尝试回焦，校验前台和编辑框焦点。独立接收窗自测注入按下、松开状态，覆盖只读文本、可编辑框、连续点击和切窗。需用真实鼠标、触控板和第三方程序另测硬件事件与系统前台限制。
- 快写和工作台切换时，先隐藏原窗口可能使其他程序获得焦点。先显示目标窗口再收起来源窗口。快写自测覆盖快捷键别名、输入法组合、长按重复、查找文件、外观和独立草稿。若桌面测试因接收器、贴图或翻译时失去前台而中止，检查是否另有前台操作，待空闲再运行。外部焦点切换的来源未经确认，保留原有拒绝条件。
- 首页排序沿用 [WPF](https://github.com/dotnet/wpf) 的按钮、鼠标捕获与计时器，截图调整复用现有浮层和物理像素换算，无额外依赖或网络访问。首页测试覆盖跨行排序、Esc 取消、拖出文字、恢复和设置往返。实机复测时在顶部、底部分别按住约 450 毫秒再拖动，确认松开时不会触发原命令。
- 工作台、快写、托盘和常用功能读取同一份快捷键配置。用 `Lefty.exe --self-test --files-only` 验证查找文件的按钮和菜单在改键、多组绑定和清空后同步变化。完整自测还检查窄宽切换、语音状态、最近记录、托盘和原生编辑快捷键。截图浮层显示该模式的按键。
- 选区工具栏更换按钮后，窄屏可能沿用旧宽高导致裁切。更新按钮后立即重新测量，优先利用选框外的空间。用 `Lefty.exe --self-test --snapshots --capture-fixture` 复测中英文三主题、四边四角、最小选区、移出边界、失去捕获和调整后的输出位置。选区测试只检查矩形和命令，像素测试仅截取专用合成窗口。

## 2026-12-15 · 文件查找与滚动长图

- 在 Windows Release 目录运行 `./Lefty.exe --self-test --files-only --snapshots | Write-Output`。使用合成文件名、临时目录和模拟定位动作，覆盖中英文、三种主题、390 像素布局、同名路径、异步取消、索引故障、隐藏项、数字排序及退出清理。截图必须按窗口完整尺寸取图，否则边框外侧的透明留白会使右下角被裁掉。
- 本机 Windows Search 已启用，但新建文件没有立即进入索引。直接查目录与索引查询并行，先回传命中，索引报错时保留目录结果。仅检查文件自身的隐藏属性曾让隐藏目录下的普通文件重新出现在合并列表中，现从已核验的本地根目录逐层复核索引候选。全角标点折叠为半角后可能无法传给系统索引，仍应允许目录查找。复测应分别注入零命中、故障和陈旧候选。更多细节见[查找文件说明](licenses/Lertaro.md)。
- 在同一目录运行 `./Lefty.exe --self-test --scroll-only --capture-fixture | Write-Output`。先核对专用文档已获得前台，再验证控制栏首次显示及接图不会主动抢焦点。对合成控件投递两次滚轮消息，每次向下 34 像素，不向其他应用注入输入。逐帧核对尺寸、遮挡和像素，最后核验成图。另测框选后从工具栏或按 S 转入长图、固定栏、右侧窄条及失败重试。详见[滚动长截图](scroll-capture.md)。
- 桌面测试须串行使用专用窗口。曾在应用自测、解压包检查及截图检查中分别遇到焦点转移、启动过渡中断或菜单提前关闭。菜单关闭处理会清空引用，原布局断言直接解引用时只报告空引用异常。现保留原有布局和焦点要求，额外记录菜单消失时工作台是否活动。测试进程退出码 2 代表互斥锁已占用，等另一轮结束后再执行。其他程序切走焦点的来源未确认。

## 2026-12-15 · 双语新手教程

此处记录的是当时的 Windows 旧版教程。当前 [Windows 教程](../README.md#第一次使用)完整版有 13 步，精简版有 12 步，[Mac 教程](../mac/README.md#启动与工作台)有 9 步。沿用项目的 WPF 时间线、[Lucide 图标](licenses/Lucide.txt)和 AppKit 离屏绘制，无新增运行依赖。演示只绘制样例，未连接下载、录音、截屏、录屏或卸载操作。

- Windows 在仓库根目录完成 Release 构建后运行 `& .\src\Luobi\bin\Release\net8.0-windows10.0.19041.0\Lefty.exe --self-test --tour-only --snapshots | Write-Output`。当时的旧版通过 300 项检查，生成中英文、三主题共 132 张合成画面。用 `--self-test --startup-only` 复测手动打开、焦点和草稿恢复。
- 英文取词工具栏按中文宽度排布时，最左侧按钮曾被裁掉。长文案的高度也可能受父容器限制而漏检。现检查按钮行两端留白，用相同字体在不限高度下测量正文，并比较新场景的首帧、中帧和末帧。复测时对照第 6 步框选前后的工具栏和第 10 步取消勾选后的数量。
- 完整测试曾在快写翻译后失去前台焦点，具体原因未确定。未放宽断言，串行重跑 `.\scripts\test.ps1` 通过。最后调整框选前的工具栏后，Screen、Thought、Delivery 和构建通过，桌面测试因另一副本占用互斥量返回 2。等锁释放后单独运行 `Lefty.exe --self-test` 通过 1,159 项，再运行 `--self-test --startup-only` 通过。
- Mac 在 Windows 上仅用 Tree-sitter Swift 解析教程和自测源码。待在包含本次改动的 Mac 工作区运行 `bash scripts/package-mac.sh`，核对双语三主题、精简工具栏与录屏入口恢复。编译、AppKit 实际渲染和系统权限尚未验证。

## 2026-12-15 · Windows 翻译内存、焦点与清理复核

- 同一台机器交错运行六个独立 Release 进程，每个进程翻译相同的 11 次合成输入并等待 1 秒。相比已禁用线程自旋、共享嵌入的版本，工作集峰值中位数从 549.6 降至 392.9 MiB，首译完成后私有内存从 478.4 降至 281.4 MiB。六次输出哈希一致，另有 25 条中英样例逐条相符。长稿连续相同片段仅在当前请求内复用，上述 11 次输入没有跨请求复用。纯单语含链接样本的冷、热计时差异大，复测需同时记录预热次数和托管分配。
- 解码器原先在有缓存与无缓存分支分别计算相同的词表投影。先合并输出层，再允许常量反量化，避免每步重算和额外预打包。仅对旧双分支图开启反量化的单次峰值超过 730 MiB，不能跳过模型准备。升级模型时先运行 `./scripts/prepare-translation.ps1`，再按[模型说明](licenses/Translation.md)复核参考图。不要在普通构建引入 Python 依赖。
- 运行 `./scripts/test.ps1`，随后在 Release 目录执行 `./Lefty.exe --self-test --startup-only | Write-Output` 和 `./Lefty.exe --self-test --snapshots --capture-fixture | Write-Output`。恢复窗口检查原先在冷启动之前创建了四个工作台，现移至最后。不可将修正测量顺序带来的差异算作实际启动收益。
- 若出现 `receiver not foreground`、`Test window did not acquire foreground` 或目标变化拒绝，保留失败日志并在独占测试窗口时串行复测。此次分别在 WinForms、WPF 激活和写入复核处遇到中断，具体焦点来源未确认。仅重跑 Delivery 仍曾在另一处中断，固定源码快照后全套通过。不要跳过前台核验。模拟输入新增同窗切走又切回、未知密码或只读状态拒绝，有效输入只对专用接收器回读一次。
- `./Lefty.exe --self-test --uninstall-only --snapshots | Write-Output` 使用临时文件树和模拟进程。此前共享安装目录只排除了安装目录本身，其他产品数据仍会入选。另有外部程序不退出时无法关窗的问题。复测涵盖路径别名、复核时的共享冲突、停止等待、迟到成功不清理及双语三主题布局。未执行真实卸载。

## 2026-12-15 · 单项卸载和菜单

在根目录完成 Release 构建后，运行 `& .\src\Luobi\bin\Release\net8.0-windows10.0.19041.0\Lefty.exe --self-test --uninstall-only --snapshots | Write-Output`。测试注入安装清单、模拟卸载结果，核对默认勾选、取消、未选、失败及重启分支。目录测试只操作新建的临时合成文件，核对共享、只读、锁定和硬链接保护。注册表候选测试为纯函数，不访问已装软件。

独立验证用 RegLoadAppKeyW 加载离线合成库时，Windows 事务返回 6801，原键保留。另用本次创建的 GUID 随机名 HKCU 易失测试键运行实际删除事务，确认选中子树消失、兄弟项保留、测试根完整释放。没有卸载真实软件。候选范围、来源和限制见 [BCU 说明](licenses/BCU.md)。

工作台标题栏在标志右侧固定语言与主题、置顶和中英互译，更多菜单独立于草稿区，截图工具在框选界面右下角。双语三主题检查覆盖菜单顺序、唯一截图入口、语音直链和外观选项。桌面串行复测中前台变化会中断送达、模拟输入、启动和翻译断言。将翻译会话移到模态检查前，分开验证译文、草稿和焦点，未放宽验证。复测时使用无其他前台交互的桌面，运行 `scripts/test.ps1`。拖放测试检查去除前导空行、保留缩进、正文段落及原稿，未覆盖第三方编辑器的落点行为。

## 2026-12-15 · Windows 测试接收器和 MinerU

专用接收器曾在等待首个句柄或聚焦命令时超时。阶段标记与 dotnet-stack 显示，WinForms 在 Activate 期间等待 SetFocus，单纯延长超时或关闭测试窗口输入法均未解决。现改为先显示不主动激活的接收器，由测试驱动验证进程后请求聚焦，并在其他模态窗口之前独立检查双光标及模拟输入。复测时串行执行 `scripts/test.ps1` 与 `scripts/package.ps1 -SideBySide`，保留前台、UI 自动化焦点、密码和只读拒绝及最终回读检查。外部切换焦点仍可能影响桌面测试。

Windows 暂停 MinerU。工作台、常用功能、快捷键和功能下载均不显示该项。启动时不读取令牌。复测用 `scripts/test.ps1` 检查旧版常用位置和快捷键仍保留、按键不再触发该功能。

暂停前的 MinerU 实现使用 [官方 v4 接口](https://mineru.net/apiManage/docs)，复用 .NET 8 的 HttpClient、System.Text.Json 与 ZipArchive，无新增运行依赖。自测只使用内存中的模拟 HTTP 响应和合成文件，验证上传与链接解析、鉴权隔离、确认与取消、预览、插入和撤销。个人 Token 无客户端次数限制。下载的 ZIP 最多 64 MiB，预览的 full.md 最多 4 MiB。未使用真实账户上传或扣费。

## 2026-12-15 · Windows 首页回缩和快捷键提示

关闭「更多」后，延迟测量会让第一帧沿用展开高度。旧版用 546 × 264 的可见窗口复测，计入阴影时首帧为 329，预期 292。现在收起面板时立即按可见内容测量，保留手动尺寸。复测用 `scripts/test.ps1`，检查首帧、空稿、长稿、手动尺寸和中英文三套主题，工具栏底距为 18 DIP。首页复用现有图标和 WrapPanel，已移除的功能不会被重新启用。

模拟输入确认键被占用时，原有状态行容易漏看。沿用 Windows RegisterHotKey 和主题对话框。测试用专用窗口占用组合键，验证未开始输入、保留草稿并可打开快捷键设置。另测启动冲突和设置页重复键。

测试期间出现过离线翻译综合断言和双光标回焦断言间歇失败。翻译断言已拆分为译文、草稿与剪贴板、键盘焦点三项，未修改翻译或焦点判断。串行运行 `Lefty.exe --self-test --snapshots` 后均通过，尚未确定早先失败的原因。复测时使用可交互桌面，避免同时运行其他前台测试。

## 2026-12-15 · Windows 便携版托盘折叠

用 `-SideBySide` 更换发布路径后，Windows 为新路径单独记录托盘偏好。073335 版进程响应正常，图标 UID 为 1，旧路径的 `IsPromoted` 为 1，新路径没有该值。仅检查 `HasTray` 或 `Shell_NotifyIconGetRect` 返回成功都不能确认图标常显，折叠时也可能返回展开按钮的位置。

本机仅为当前路径恢复常显后，同一进程的图标矩形从 (1861,1392)–(1901,1440) 变为 (1829,1392)–(1861,1440)。再次打开同一程序，工作台可见，进程号和图标位置保持不变。复测时先在「∧」中查找图标，将它拖到时钟旁，再次打开同一路径并检查工作台及图标。应用不自动修改系统偏好。完全退出后冷启动的常显状态尚未验证。

## 2026-12-15 · Windows 精简工作台与离线翻译

本轮 Windows 版只使用默认矩形，旧轮廓、被停用工具的常用位置和键位保留为兼容数据。外观窗口只提供语言和主题。首页「模拟手动输入」沿用「确认模拟输入」键，默认 Ctrl+F。已有的选择落点、直接写入、回改和快写跳转不再注册快捷键。下方旧记录描述当时版本，现行功能以 [Windows 使用说明](../README.md) 为准。

- 旧截图流程先清空抽屉并隐藏工作台，还在窗口命中时跳过同进程窗口。现在在同一入口区分单击与拖动，普通截图保留原窗口，B 可临时切换显隐。取消选区后检查上一张图片、筛选文字、草稿选区与窗口尺寸均保留。滚动截图和录屏时让工作台避开选区。
- 原先贴图最小缩放为 5%，两万像素高的图片仍会超过屏幕。改用可用高度计算初始比例。由缩略图恢复时，WPF 的尺寸通知可能早于实际窗口更新，改在排版后校正屏幕边界。贴图成功后不再把焦点交给旧工作台。录屏窗口按选区旁的空位定位，屏幕空间不足时优先保证控制按钮可达。
- [长截图](scroll-capture.md) 的实机回归使用专用合成色条窗口，第三帧右侧覆盖控制栏后检查三帧拼接的 160 × 188 个像素。只对前台专用窗口取样，不写入个人剪贴板。其他测试覆盖读取失败后重试、重复帧、负屏幕坐标、长图极限与取消中的任务。
- [离线翻译](licenses/Translation.md) 默认在用户停输约 450 毫秒后运行，识别中英文时排除网址、邮箱。中英混合先等待用户选择。实测双向模型、保留原稿、快速改稿、切换方向、关闭后停用及翻译中退出。退出时先取消推理，避免等待所有剩余段落。短词可能重复，英文短语分词前增加引号并检查重复输出，回归样例包括 Hello 和 Good morning。人名、数字和时间仍须核对。

复测时在仓库根目录执行 `.\scripts\test.ps1` 和 `.\scripts\package.ps1 -SideBySide`。在新便携目录串行运行 `.\Lefty.exe --self-test --startup-only | Write-Output` 和 `.\Lefty.exe --self-test --snapshots --capture-fixture | Write-Output`。录屏只测控制窗定位、取消和录制参数，不操作个人窗口、不启动麦克风。不同缩放比例的实体多屏仍需实机验收。

## 2026-12-15 · 工作台尺寸与橡皮泥按钮

Windows 旧版将普通窗口固定为 520 宽，输入区最多 190 高，异形布局按固定高度预留工具栏。按钮换行时出现双重滚动。复现用例使用 14 个工具和 12 行中英文。现在按 WPF 排版结果与当前显示器工作区计算，并用原生 [Thumb](https://github.com/dotnet/wpf/blob/main/src/Microsoft.DotNet.Wpf/src/PresentationFramework/System/Windows/Controls/Primitives/Thumb.cs)（MIT）处理拖动，无新增依赖。手动尺寸只在本次运行内生效。点击仅常用模式的「更多」时，旧抽屉会隐藏整个外圈，现改为独立菜单。选择落点和确认写入复用同一块，继续校验目标及单次写入。

用 `Lefty.exe --self-test --snapshots` 检查长正文、全选常用、手调与取消、双击复位、1024 点轮廓、仅常用菜单、异形按钮命中和专用接收窗的二次确认。Windows 前台测试曾出现失去焦点、跨进程回读不一致，需串行复跑。发布目录已有运行实例时，可用 `.\scripts\package.ps1 -SideBySide` 在 dist 下新建独立目录，不打断已有草稿。

## 2026-12-15 · 自定义轮廓冷启动闪退

Windows 应用程序日志的 .NET Runtime 事件 1026 显示，首次建立窗口时，`ApplyAppearance` 在设置视口高度之前通过 `UpdateLabels → RefreshTarget → FitEditor` 把正无穷写入了 `MinHeight`。先打开默认窗口、再切换轮廓的旧测试已获得有限高度，无法发现这次异常。

使用全新的工作台窗口和合成异形配置，修复前运行 `Lefty.exe --self-test --startup-only` 复现相同调用栈。修复后先套用布局，再刷新标签与输入框，遇到尚未确定的视口高度时跳过本次计算。复跑同一命令，通过中英文、三主题、普通与橡皮泥轮廓、移除听写后重开工具以及无可用面积的轮廓回退。回归检查也纳入 `.\scripts\test.ps1` 和便携包解压自测，不读写个人偏好。

## 2026-12-15 · 常用功能、橡皮泥布局与落点

当前默认键为 Ctrl+1 至 4、Q 选落点、W 听写、E 回改或返回工作台、R 外观、D 确认写入、F 等待模拟输入时确认、S 保存并复制。后文旧版记录仅用于复现当时版本。保存用注入的剪贴板接口测试原文、换行、连续保存、剪贴板忙、按键重复和草稿隔离，不读取或改写个人剪贴板。原生和 UIA 接收窗都断言成功后解除绑定、保留原稿且没有提示文字。

Windows 桌面集成的专用接收器也在前台许可失败时校验子进程与窗口归属后请求测试窗焦点。只等待激活通知不足以保证获得前台。遇到在线 NuGet 还原长时间停滞时，可在已有完整缓存的临时 PowerShell 会话设置 `$env:RestoreSources = "$env:USERPROFILE\.nuget\packages"` 后重跑脚本。缓存不全时需要先恢复正常联网还原。

Windows 复用 [WPF（MIT）](https://github.com/dotnet/wpf) 的矢量几何、命中测试和弹性缓动。参考 [d3-delaunay（ISC）](https://github.com/d3/d3-delaunay) 的 Voronoi 分区思路，使用本机半平面裁剪实现按按钮大小调整边界，并扣除书写区域，无 JS 运行时。只保存归一化轮廓、按钮中心及比例。选用 [Lucide](https://github.com/lucide-icons/lucide) 的 58 个图标，转换为本地路径，许可见 [Lucide.txt](licenses/Lucide.txt)。

沿用 [RegisterHotKey](https://learn.microsoft.com/windows/win32/api/winuser/nf-winuser-registerhotkey) 和 WPF 窗口事件，不安装全局键盘钩子。旧版固定行数与编辑器、注册列表和帮助中硬编码键位有关。当前命令共用功能清单。复测覆盖多重绑定、清空、旧配置、不同窗口共用按键、移除和恢复冲突。独立组件复用项目原有 ZXing.Net 和 NAudio 版本，安装前验证 NuGet 包和 DLL 哈希。升级依赖时同步更新 FeaturePackages.cs。

落点旧路径只接受已知 Windows 控件和特定 WPF 类名。按 [UIA Edit 控件约定](https://learn.microsoft.com/windows/win32/winauto/uiauto-supporteditcontroltype) 校验空白编辑框的身份、归属、焦点、密码和只读状态，写入前再次核实。跨线程窗口激活可能滞后，限时等待窗口响应后复核。使用独立测试进程验证，未据此认定所有网页或聊天软件兼容。

串行运行 `.\scripts\test.ps1`。本轮遇到专用接收窗未获前台、工作台切回未获焦、双光标焦点返回失败。未获前台时会终止用例。Delivery 测试新增仅针对已验证的子进程窗口的聚焦请求，桌面接收器等待本窗激活，产品写入条件不放宽。复测请单独运行 `Lefty.exe --self-test --snapshots --capture-fixture` 和 `Lefty.exe --self-test --startup-only`，检查三主题、中英文、全选图标、凹轮廓、拖动与撤销、确认取消和单项恢复。实际桌面的焦点争用仍可能中断测试。

## 2026-12-15 · 工作台与快写入口

首次与后续启动都显示工作台，重复启动和托盘左击恢复工作台。快写快捷键只显示输入框。入门教程从菜单手动打开，旧的教程标记不再读取或写入。Windows 继续使用项目已有的 NotifyIcon、全局热键、单实例事件和 WPF 启动动画，Mac 复用 NSStatusItem、AppKit 与已注册的快捷键，无新增依赖。

用 `Lefty.exe --self-test --startup-only` 验证焦点、左击和右击的处理函数、快写与最近记录、手动教程和两个草稿。重复启动由独立测试进程触发，与正常运行共用唤回工作台的处理程序，互斥量与事件名隔离。另用 `--self-test --snapshots` 验证首字输入、动画中按快写快捷键、从快写切回工作台及中英文三主题。窗口切换测试调用程序的事件处理函数，不向个人桌面发送按键或鼠标点击。

本轮 Windows 复测仍遇到旧有的前台焦点问题，曾在接收器激活或双光标返回草稿时停止。保持写入检查不变，在空闲桌面串行复测。macOS 已检查源码和测试路径，尚未在 Mac 上编译运行。下方快写或教程作为启动窗口的记录仅适用于旧版。

源码快照自测通过 590 项。标准包 308 个解压文件校验通过，桌面自测 589 项通过。标准包与单独发布到测试目录的轻量构建各通过 19 项启动检查，两者的 Lefty.dll 哈希一致。整套脚本及轻量包复测因前台焦点检查中断，未替换原轻量包。复测时在空闲桌面依次运行 `.\scripts\test.ps1` 与 `.\scripts\package-lite.ps1`。

## 2026-12-15 · 左助更名

在 Windows 上，改名前的更新器拒绝了新包名。更新仓库地址和匹配规则后，标准版与轻量版的合成更新检查均通过。新建语音目录、复用旧目录及两者并存时的选择均通过。运行 `.\scripts\build-paddle.ps1` 后，源码版 `Lefty.exe --self-test --snapshots --capture-fixture` 通过 597 项。轻量包解压后核对了 38 个文件并通过 595 项。网站用 Chrome 检查桌面与 390 像素宽度，v1.1 两条下载命令各自对应唯一的历史 ZIP，SHA-256 与 GitHub 一致。

复测时专用窗口曾未取得前台，导致 Delivery 或桌面自测中断。标准包解压校验 308 个文件后也曾在 `receiver activated its own field` 停止。临时诊断确认此时前台窗口并非测试接收器，等待 750 毫秒仍失败，已撤回临时改动。具体原因未确认。请在空闲的交互式桌面串行运行 `.\scripts\test.ps1`、`.\scripts\package.ps1` 和 `.\scripts\package-lite.ps1`，分别核实退出码与自测结果。文件校验通过不能替代接收窗口测试。

最终串行复测通过，Screen 40、Thought 54、Delivery 62、桌面 596 项。标准包和轻量包解压后各通过 595 项，两个 ZIP 的 SHA-256 和启动自测均通过。前台焦点问题仍可能复发。

以下记录对应更名前的构建。当前复测命令使用 `Lefty` 文件名，v1.1 和 v1.2 的历史命令保留当时的 `ZBW` 文件名。

## 2026-12-15 · 资源占用与稳定性

Windows 11 x64，.NET 8.0.423。以本轮开始时的集成试用版和对应代码为基线。除另有说明，数字为本机合成负载的三轮中位数。托管分配按累计新分配的字节统计，峰值工作集按进程统计，两者不可互换。

应用代码对应 `9bb8424`。Windows 最后连续三次完整运行通过，每次 Screen 40、Thought 54、Delivery 62、桌面 593，共 749 项，构建零警告、零错误。集成试用目录独立通过 593 项桌面自测、15 项启动检查，附加专用窗口取图和快照时通过 594 项。确认 A、W、F、D、S、R 的模式切换及取消，实际系统取图仅限合成接收窗。中英文三主题均已渲染，复查了米白窄窗和暗色标注层。测试时 Ctrl+1、Ctrl+2、Ctrl+3 已占用，Ctrl+4 注册成功，另测替代组合注册和释放。

[macOS 26 构建记录](https://github.com/AlexZander-666/Lefty/actions/runs/49511737835) 完成 arm64、x86_64 编译、通用包合并、临时签名、解压验签，arm64 运行器自测输出 217 条 PASS。下载 ZIP 后复核 SHA-256、CRC、Info.plist 1.3.0 和两个 Mach-O 架构。macOS 14 及以上的动图采集直接请求长边最多 960 像素，普通静态截图保持原分辨率。离屏测试覆盖尺寸换算、画笔、撤销、遮挡、GIF/APNG 编解码。没有测量真实 Mac 屏幕采集的峰值内存。未在 Intel 硬件运行，未做开发者公证、真实录屏权限、麦克风权限及第三方写入验证。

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

- 在新旧试用目录分别执行 `compact.exe /A /S /Q`。新版逻辑长度共 176,728,989 字节，321 个文件逐个复核 SHA-256 通过。节省的是本机 NTFS 存储，不含旧版本、开发缓存或用户另行安装的语音模型。交替运行两版程序的 `--self-test --startup-only` 各三次，隐藏后的内存变化很小，不代表长期驻留或所有设备的表现。
- 标注使用相同的独立 WPF 驱动，逐次更新并离屏渲染，最终 BGRA 像素 SHA-256 六次相同。长图是 1601 × 900 的合成视图，每次下移 420 行，最终 1601 × 13080，逐行验证，交替五轮。真实鼠标节奏、屏幕取图和 OCR 时间另计。
- 32 逻辑核机器上以合成 BMP 管道输入测编码，保留 24 fps、CRF 20 和原分辨率。以合成 PCM 检查 H.264 / AAC，另解码 GIF、APNG 和动态 WebP。测试不代表实机持续录屏帧率。用本机已校验语音包运行 `dotnet run --project tests/Voice/Voice.Tests.csproj -c Release -- "<语音包目录>"`，四个模型的中文、英文、自动模式共 12 组通过。
- WPF PNG 编码器直接写 ZIP 条目会因不可定位流而抛出 NotSupportedException。改为复用一块可定位缓冲，直接向用户确认的导出文件写 ZIP。自测覆盖锁定目标、成功覆盖、裁片像素、遮挡、撤销以及关闭截图抽屉后取消后续 OCR 分块。正在执行的系统识别调用仍需返回。
- 教程自测改为等待 Loaded。独立送达曾因未取得前台或前台与剪贴板联合检查失败而停止，已将两项断言分开。测试接收器在确认焦点后仅向配对的测试程序交还激活权限。WPF 写入偶发拒绝，按 [Windows 跨线程前台激活说明](https://devblogs.microsoft.com/oldnewthing/20161118-00/?p=94745) 执行限时 WM_NULL 同步，然后完整核验目标。原因尚未唯一确定。禁止自动重写，桌面受干扰时仍须拒绝。
- 复测依次使用 `./scripts/test.ps1`、`./scripts/package.ps1 -LocalTrial` 和新目录内的 `.\Lefty.exe --self-test --snapshots --capture-fixture | Write-Output`。不同运行的检查数不相加。保留真实麦克风、系统回环、多屏混合缩放、长时间录制和第三方应用写入的实机验证缺口。

## 2026-12-15 · 截图、标注、表格与区域录制

[入口与依赖](capture-tools.md) · [长图](scroll-capture.md) · [录屏](recording.md) · [组件许可](licenses/Capture.md)

Windows 11 x64，.NET SDK 8.0.423。使用 `.\scripts\build-paddle.ps1` 验证本机增强识别组件，`.\scripts\test.ps1` 一次完整通过 Screen 40、Thought 54、Delivery 60、桌面 576 项，主程序零警告。自包含的 Windows 试用目录单独加入了可选 OCR，`--self-test --startup-only` 通过 15 项，`--self-test --snapshots --capture-fixture` 通过 577 项。源码版最后一次相同取图检查通过 573 项，少计的四条为启动动画条件检查。各次运行的检查数不相加。

检查包含专用测试窗取图、中文和英文系统 OCR、PaddleOCR 管道、二维码纯文本、Markdown 表格、长图连续像素与分块识别、标注撤销和扁平化遮挡、分割 ZIP。窄窗测试发现适应模式可能显示双滚动条，改为只在原大模式启用滚动，复查 480 × 525 窗口及三主题中英文渲染。FFmpeg 使用合成源和合成音频。未采集个人窗口、真实麦克风或系统声音，未验证异构显示器实际滚动。Mac 仅通过 22 个 Swift 文件的语法解析，仍需在 Mac 上运行 `bash scripts/package-mac.sh` 并检查屏幕权限。

整套脚本重复运行时，「keyboard returns to draft after reading」曾间歇失败。独立接收窗仍在前台，控件检查通过，没有按住鼠标，工作台未能重新取得前台。多等 140 毫秒也未解决，已撤回临时等待和诊断。另一轮通过了双光标检查，但在「foreground WPF write」安全拒绝写入。独立运行桌面自测可以通过。具体系统原因未确认，未放松写入或焦点检查，复测时请避免并行操作桌面。

## 2026-12-15 · GitHub 更新下载

更新来源为 [AlexZander-666/Lefty](https://github.com/AlexZander-666/Lefty)。采用仍在维护的 [GitHub CLI](https://github.com/cli/cli)（MIT）和系统文件、哈希接口，复用已登录账号，不随应用分发 CLI，不读取或保存令牌。普通启动和本地编辑不依赖网络。仅手动调用 [gh api](https://cli.github.com/manual/gh_api) 查询[最新正式版](https://docs.github.com/en/rest/releases/releases#get-the-latest-release)，按固定仓库和[资产 ID](https://docs.github.com/en/rest/releases/assets#get-a-release-asset)获取 ZIP。

发布时将正式 Release 标为 Latest。标签用 `v1.4` 或 `v1.4.1` 等两段或三段数字，可省略标签开头的 v。ZIP 名须保留 v 和相同的数字段，例如 `Lefty-v1.4-win-x64.zip`、`Lefty-v1.4-win-x64-lite.zip`、`Lefty-v1.4-macos-universal.zip`。每个平台只匹配唯一的同版包，要求 GitHub 提供 SHA-256 和有效大小，单包上限为 1 GiB。仅推送代码、草稿和预发布版不会触发下载。

用 `.\scripts\test.ps1` 复测 Windows 版本排序、平台匹配、损坏与取消清理、同名文件保护及双语三主题界面。用 `bash scripts/package-mac.sh` 在 macOS 上复测通用包。真实仓库当时最新为 v1.1，Windows 隔离构建模拟 1.0 获取轻量 ZIP 校验通过，1.3 不提示降级。Mac ZIP 仅核对远端大小和哈希，未在本机运行 AppKit。

Windows 两种 ZIP 解压后各通过 566 项自测。多次运行中曾遇到接收窗口未获焦、双光标未能返回草稿和 WPF 写入时焦点校验失败，未确认单一原因。分开构建目录仍会共享桌面焦点。复测前等待其他桌面测试结束，再依次运行 `.\scripts\test.ps1`、`.\scripts\package.ps1`、`.\scripts\package-lite.ps1`，运行时避免切换窗口。两种包均已单独通过，未修改写入条件。

## 2026-12-15 · 居中启动动画复测

下文保留当时的图形与计时记录。当前 Windows 预览版的像素小闪电复测见[双版本清单](#主程序双版本打包)。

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

复测用下方及[技术说明](voice-and-capture.md)中的命令。两个 Windows 包均应包含 `Lefty.Windows.dll`，不再分发 `Microsoft.Windows.SDK.NET.dll` 和 `WinRT.Runtime.dll`。桌面检查使用专用测试窗口，启动检查中快写和历史分别显示及收起，读到的工作集包含共享页，不能等同于私有内存。未验证实体麦克风、真实剪贴板及所有系统主题组合。

```powershell
.\scripts\test.ps1
.\scripts\package.ps1
.\scripts\package-lite.ps1
.\dist\Lefty-v1.3-win-x64\Lefty.exe --self-test --startup-only | Write-Output
.\dist\Lefty-v1.3-win-x64\Lefty.exe --self-test --snapshots --capture-fixture | Write-Output
. ./scripts/dotnet.ps1
& (Find-LuobiDotnet) run --project tests/Voice -c Release -- "artifacts/voice13/Lefty Voice" --verify-only
& (Find-LuobiDotnet) run --project tests/Voice -c Release -- "artifacts/voice13/Lefty Voice" --resume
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
| macOS 通用程序 | 183 | [解压验签及自测](https://github.com/AlexZander-666/Lefty/actions/runs/49487323018)，双架构编译，含 AppKit 合成按键和离屏绘制 |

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

在 Mac 上运行 `bash scripts/package-mac.sh`。脚本分别编译 arm64 和 x86_64，合成通用程序、检查两个架构、临时签名后打包、解压、验签、运行自测并输出合成界面图。对应[构建记录](https://github.com/AlexZander-666/Lefty/actions/runs/49479954798)。在 GitHub 托管的 Apple 芯片机器运行了测试，Intel 仅做编译和二进制架构校验。详见 [Mac 复核](mac-review.md)。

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
