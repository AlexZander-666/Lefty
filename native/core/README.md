# 左助 Windows 原生核心

从独立工作树根目录运行以下命令，使用 MSVC x64、Windows SDK 和 PowerShell。产物在本工作树的 artifacts/core/ 内。

```powershell
.\native\core\tests\run.ps1
```

测试仅操作合成内容。软件清单、注册表、Windows Installer 回调、厂商退出状态都由测试替身提供。目录检查创建独立的 synthetic-* 测试目录并将文件处置函数替换为拒绝操作的测试函数。测试不启动卸载器、不修改系统安装项，不访问个人剪贴板。运行时本机设置、真实厂商卸载、UAC、系统 MSI 界面、实际事务提交和文件清理均未通过这些测试验证。

## 草稿与送达

工作台和快写拥有独立的内存草稿。保存前校验 UTF-16 与 32,767 代码单元上限，复制成功后记录到最近 50 条。工作台保留原稿，快写清空。复制失败不追加历史。

模拟输入只支持可验证的外部标准 Unicode Edit。限时 30 秒，先点选再确认。定时采样可能漏掉过快的点击，此时拒绝写入。确认以及逐个字素写入前后核对焦点、进程、窗口、内容、选区、样式与长度。定向发送可撤销的文本替换，换行作为 CRLF 处理。发生超时或结果不确定时不要自动重试。使用系统 ICU 进行字素分段。早期尝试通过对象文件传递延迟加载参数会产生 LNK4229，现从系统目录显式加载并释放。delivery.exe 覆盖隐藏控件与模拟快照。

## 长截图

scroll.exe 检查精确拼接与回退。scroll-layout.exe 在内存 DC 中绘制中英文文章和聊天列表，模拟不同缩放相位、深浅配色、固定栏、悬停和圆角滚动条。共 90 次固定滚动及 144 次确定性随机滚动，合格条件为累计高度误差不超过 1 个像素，并拒绝反向、超距、纯噪声、重复段落和局部损坏。

原有整行字节匹配在最初 90 次中误拒 68 次。精确路径仍核验每一行，无法匹配时按水平边缘能量定位候选，再用邻近像素的插值区间核实。半像素滚动产生的灰色边缘可能同时远离黑白端点，单看端点会误拒。每个捕获会话单独保存亚像素余量，避免逐步舍入累积漂移。没有足够重叠或纹理时保留已确认部分。离屏测试不证明真实 Edge、微信、混合 DPI 或 WGC 场景的焦点与滚轮转发行为。

## 卸载与可选清理

原生实现参照 [BCU 30da609](https://github.com/BCUninstaller/Bulk-Crap-Uninstaller/tree/30da609384c98ba6e35c6530129541ea4ff3970a) 的 RegistryFactory、UninstallManager、BulkUninstallEntry、SoftwareRegKeyScanner、InstallLocationScanner 与 CommonDriveJunkScanner，以及仓库原有 C# 限制。来源及版权见 [BCU 对照](../../docs/licenses/BCU.md)、[NOTICE](../../docs/licenses/BCU-NOTICE.txt) 和 [Apache 2.0](../../docs/licenses/Apache-2.0.txt)。

1. 程序读取当前用户和本机注册的桌面程序。受保护项、系统更新、无法解析的命令和不可访问的安装项不提供直接操作。逐个核对名称、发布者、版本和命令。安装、修复、静默选项、脚本宿主及不匹配的 MSI 产品码不得作为交互卸载命令执行。
2. 普通 EXE 需用户明确同意后才进入厂商界面。Everything 1.4 的标准安装版使用单独的签名校验路径，见 [本次验收](../VERIFICATION.md)。启动前重新核对注册项和本地文件身份，观察启动程序与子进程，停止等待不会强制结束厂商进程。
3. MSI 由 [MsiConfigureProductExW](https://learn.microsoft.com/en-us/windows/win32/api/msi/nf-msi-msiconfigureproductexw) 请求卸载已确认的唯一产品。通过 [MsiSetExternalUIRecord](https://learn.microsoft.com/en-us/windows/win32/api/msi/nf-msi-msisetexternaluirecord) 读取数字进度，保留 Windows 的权限确认、错误处理和可能出现的准备窗口。确认缺失必须同时满足 [实例枚举](https://learn.microsoft.com/en-us/windows/win32/api/msi/nf-msi-msienumproductsexw) 未找到产品，以及 [安装状态](https://learn.microsoft.com/en-us/windows/win32/api/msi/nf-msi-msiqueryproductstatew) 未知。
4. 取消、需要重启、异常退出、注册项仍在或重新出现时都不开放清理。正常返回且注册项持续消失后，复扫确切安装路径、已知产品数据目录和产品专属注册表路径。直接产品键与 VirtualStore 键另需具名安装位置证据。清理项默认不勾选，每项再单独确认。共享、身份变化、权限不足或无法核实的项目保留。不会为清理自动提权。
5. 仅比较卸载前后注册表最后写入时间会误排除厂商改过的原键。现在用直接父级的名称变更通知核对叶键身份，文件夹则核对卷、文件 ID 和创建时间。复扫后冻结新清单，操作前比对每个深层文件或子键的相对路径及元数据。文件操作按固定句柄执行，注册表项逐层拒绝符号链接并在事务中提交删除。注册表事务打开接口的选项必须为零，见 [RegOpenKeyTransactedW](https://learn.microsoft.com/en-us/windows/win32/api/winreg/nf-winreg-regopenkeytransactedw)，所以逐层检查使用允许 OPEN_LINK 的普通打开接口。
6. 清理后仅报告已核实处理的选择项及待核对路径。未扫描系统的所有位置，也不保证个人数据或共享组件已全部移除。文件夹清理不具备事务回滚，操作中突发权限或占用变化可能只完成部分处置。

policy.exe 检查命令、跨盘别名、共享目录、进程结果和两阶段授权。app-panel.exe 仅创建隐藏的合成列表，检查中英文、三主题、异常复选框状态及各结果页。app-tree.exe 覆盖模拟注册表与合成目录。app-msi.exe 只使用模拟的 MSI API。
