# 送达模块

在目标已获焦、草稿窗口还没有出现时调用 `WriteTarget.Capture(out reason, expectedWindow)`。已知目标窗口时传入顶层 HWND，避免在焦点变化后读取别的窗口。点击选框时先用 `Contains(x, y)` 核对按下与松开位置，坐标为屏幕像素。窗口已退到后台、点被遮挡或点在别处都应放弃此次绑定。

向用户显示 `Label`，由用户明确发起 `TryWrite(text, out reason)`。仅在结果为真时按产品约定处理草稿。返回失败时保留原稿，提示结果不确定时请先核对目标，避免重复写入。一次绑定只发起一次实际写操作。串行调用，取消、换目标、完成和退出时释放 `WriteTarget`。UIA 调用可能耗时，建议由外壳在工作线程执行。

## 实测范围

| 自建跨进程控件 | 允许的写入 | 拒绝条件举例 |
| --- | --- | --- |
| WinForms TextBox 和 RichTextBox，底层为 Unicode Edit 和 RichEdit | 目标或本程序在前台。保留插入点，在原选区替换，支持多行控件的换行和目标端撤销 | 目标线程换焦点、标题变化、内容或选区变化、密码、只读、禁用、单行框收到换行、超过控件上限 |
| WPF TextBox | `RequiresForeground` 为真。只在目标已回到前台、原文本框仍有键盘焦点且为空时写入单行 | 后台、已有内容、换行、只读、密码、切换控件 |

原生路径在内存中保留目标正文、选区、样式、长度上限等快照，核验上限为 32,767 个 UTF-16 代码单元，换行按控件约定转换。只发送编辑控件消息，通过 [EM_REPLACESEL](https://learn.microsoft.com/en-us/windows/win32/controls/em-replacesel) 替换选区，随后回读全文核对。WPF 路径复核 UIA 元素身份、所属窗口和可写状态，设置空值后回读。模块不模拟键盘、不发送回车、不操作剪贴板、不切换前台、不记录文本到磁盘。

浏览器网页、其他自绘控件、其他版本的原生编辑器、混合 DPI 多屏和高权限窗口未做兼容验证。未知控件拒绝写入。跨进程核验和写入无法合并为原子操作。目标程序若在最后一次检查后切换上下文、复用同一控件且所有属性相同、自动处理输入或超时，仍可能出现无法判定的结果。不要自动重试或自动撤销。

## 复测与故障记录

在仓库根目录、可交互 Windows 桌面执行。测试会短时激活自建窗口，仅读剪贴板序号，不读取其内容。其他窗口抢占前台会导致测试中止。

```powershell
& "$env:USERPROFILE\.dotnet\dotnet.exe" run --project tests/Delivery/Delivery.Tests.csproj
& "$env:USERPROFILE\.dotnet\dotnet.exe" run --project tests/Delivery/Delivery.Tests.csproj -c Release
```

2026-12-14 美东时间，两种配置各通过 60 项检查，覆盖点位、错误窗口、选区、换行、emoji、撤销、前台与剪贴板保持、目标变化、长度限制及 WPF 的拒绝条件。

- 切到草稿后，原生目标的 GUI 线程有时同时报告空活动窗口和空焦点。单独比较当前焦点会误拒，直接允许空焦点又会漏掉先切到另一框再切走的情况。现只在本程序处于前台、目标线程完全不活动、窗口和原选区等核对通过且没有换焦点记录时接受此状态。使用 [SetWinEventHook](https://learn.microsoft.com/en-us/windows/win32/api/winuser/nf-winuser-setwineventhook) 仅订阅目标进程指定线程的焦点事件。原生后台替换和切换输入框后拒绝两项均已复测。
- 在自建 WPF 窗口上，后台调用 UIA 设置值会使目标抢占前台。改为拒绝后台调用，复测后台无写入、前台保持、原控件重新获焦后写入成功。
