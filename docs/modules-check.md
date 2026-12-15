# 落笔 A、B 模块独立复核

**A、B 已通过独立复核，可交回集成。** 两个开发者并行实现各自模块，复核者另写用例、复现问题、检查改动并重跑测试。复核共享工作区并可查看源码。只用合成图和测试字符串，不读取用户屏幕、输入记录或剪贴板。桌面热键、选区交互、送达和打包由主项目另验。

## 环境

2026-12-14 美东时间。Windows x64，使用用户目录下的 .NET SDK 8.0.423 与运行时 8.0.29。系统 OCR 枚举结果只有 `zh-Hans-CN`，英文混排测试使用该识别包。

## 供外壳集成

- `RecognizeAsync` 无可识别文字时返回空字符串。失败时保留草稿，显示错误并允许重新取词。拼音库 ToolGood.Words.Pinyin 3.1.0.4 的 MIT 许可随项目输出到 `licenses/ToolGood.Words.Pinyin.txt`。
- `Observe(text, caret, Environment.TickCount64)` 使用单调毫秒时间，末尾续写间隔至少 800 毫秒时记录停顿。预览区间以最后一次观察文本的 UTF-16 位置为准。确认前若草稿已变则重算，或取消旧预览。撤销后用当前草稿重新调用 `Observe`。

## 从 FunTools 根目录复测

```powershell
$dotnet = "$env:USERPROFILE\.dotnet\dotnet.exe"
& $dotnet build tests/Screen/Screen.Tests.csproj -c Release -warnaserror
& $dotnet run --project tests/Screen/Screen.Tests.csproj -c Release
& $dotnet build tests/Thought/Thought.Tests.csproj -c Release -warnaserror
& $dotnet run --project tests/Thought/Thought.Tests.csproj -c Release
```

## 结果

2026-12-14 美东 23:43 复跑，已还原项目的构建另带 `--no-restore`。两套控制台程序均以 0 退出。已逐项核对 PLAN.md 所列的类型、公开签名、目标框架、可空选项与隐式导入配置。

|模块|Release 构建|控制台回归|覆盖|
|---|---|---|---|
|[A 屏幕语言](screen.md)|0 警告、0 错误|27/27|本机 OCR、中英混排、拼音、原文、空查询、重复项、数量限制、符号、空白图、损坏和超尺寸输入|
|[B 思路引擎](thought.md)|0 警告、0 错误|47/47|停顿、三种建议、同类与指定更正、重复和重叠、标点、数字与时间、换行、非末尾修改、撤销、emoji|

### 另做的独立检查

- A 用 WPF 在内存绘制 1000 × 190 的 PNG，微软雅黑 52 像素，内容分两行为「重庆国际博览中心」和「Windows 2026」。原先请求 Gray8 导致有效图像报错，改为 Bgra8 预乘透明度后，系统返回「重 庆 国 际 博 览 中 心」和「Windows 2026」。`cq`、`gjbl`、`博览`、`win` 均命中。含 2,000 行重复输入和极端数量上限的 33 项补充断言全部通过。另测 10 种带 PNG 文件头的损坏输入，均返回可读的中文错误。
- A 的 [MIT 许可](licenses/ToolGood.Words.Pinyin.txt)、NuGet 包内 `LICENSE` 和 Release 测试输出中的副本，SHA-256 均为 `C3715DC11495C9E2D8EDE969A8C1582326F536D02DCBFF8330873C649BD831AA`。项目已设置复制到发布目录，最终便携包仍由集成方核对。
- B 先以空实现验证停顿断言能失败。另测「三点一起走」曾误选「三点一」，在 `12:30`、`1,200` 内暂停也曾拆开数字。加入回归并修复后通过。以固定随机种子 42 模拟 2,500 次插入、删除和替换，包含组合附标、肤色、旗帜、家庭 emoji 和换行。重复查询一致，检查的编辑均未越界或切开字素簇。
- B 在自建隐藏 WPF 窗口挂载 `TextBox`，用 `SelectedText` 插入「📆明天」，模拟间隔 1,200 毫秒后追加「下午三点见」。事件仍报告旧末尾 4，原实现漏记停顿。修复后建议只括住「下午三点见」。替换三点为四点后，控件 `Undo()` 返回成功，原文和停顿恢复。未挂载到窗口的独立控件曾报告 `CanUndo=False`，复测撤销时需挂载。

### 适用限制

只实测了简中 OCR 包和合成图片。微软雅黑的 `Hello World` 曾被误识为 `HeIIo WorId`，Georgia 样图通过。多音字和词边界依赖词典与规则。无语言包、多语言包、复杂背景与真实输入法事件尚未验证。思路建议只按规则匹配，遇歧义需指定原文。末行没有有效分隔时 `trim` 可能建议删除整行。清空或多步撤销后不能保证恢复所有历史停顿。
