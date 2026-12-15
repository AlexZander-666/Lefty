# 屏幕取词模块

桌面端在用户完成框选后调用 `Luobi.Screen.ScreenReader`。模块只处理内存里的 PNG 字节和文字，不操作窗口、剪贴板或键盘，不保存图片和识别原文，也不调用网络。

## 接口

- `await ScreenReader.RecognizeAsync(png)` 调用本机 Windows OCR，按识别行返回文字，保留汉字之间的空格，空白图返回空串。优先使用已安装的简体中文识别器，其次为其他中文、英文和其余可用语言。没有可用识别器、无法解码 PNG 或宽高超过系统 `OcrEngine.MaxImageDimension` 时，调用方可以显示 `InvalidOperationException.Message`。缺少中文时应在 Windows「设置 → 时间和语言 → 语言和区域」检查中文语言选项中的光学字符识别功能。
- `ScreenReader.Suggest(text, query, limit = 30)` 返回候选，不写入草稿。空查询按原文的行序列出候选，包含整行、词和中英文片段。汉字间有空格时会同时提供去空格版本，便于复制专名。非空查询支持原文片段、英文片段及连续拼音首字母，精确项优先，其余短项优先。匹配和去重忽略大小写。非正上限返回空列表。

例如，识别结果为「重 庆 国 际 博 览 中 心」时，输入 `cq` 或 `gjbl` 可以选到「重庆国际博览中心」。保留识别原文供核对。词典无法涵盖所有多音字、人名和生僻字，拼音筛选失败时可改搜原文。分词按字符类别和分隔符进行，无法推断长句中所有专名的边界。

## 依赖及分发

项目引用 [ToolGood.Words.Pinyin 3.1.0.4](https://www.nuget.org/packages/ToolGood.Words.Pinyin/3.1.0.4) 的 net8.0 组件，用于离线首字母转换。包内 MIT 许可原件复制到 [licenses/ToolGood.Words.Pinyin.txt](licenses/ToolGood.Words.Pinyin.txt)，与 NuGet 包中的 `LICENSE` 逐字节一致。项目配置会将许可复制至输出及发布目录下的 `licenses`。分发便携包时请保留。OCR 使用 Windows 自带引擎，不随包分发语言数据。

## 自测与复现

从 FunTools 根目录运行

```powershell
& "$env:USERPROFILE\.dotnet\dotnet.exe" run --project tests/Screen/Screen.Tests.csproj -c Release
```

测试在内存绘制合成图片，需要本机中文 OCR 语言包、微软雅黑与 Georgia 字体。验证空查询、去重、数量上限、空格、多音词、符号、空白图、非法或截断的 PNG、超尺寸、真实中英文识别及识别结果筛选。当前机器仅安装 `zh-Hans-CN`，27 项通过。两行图的识别结果是「重 庆 国 际 博 览 中 心」及「Hello World 2026」，单行混排结果是「重 庆 Windows 2026」。

- 早期直接要求 PNG 解码器输出 Gray8/Ignore 时，有效图片也报像素格式不支持。改用 Bgra8/Premultiplied 后，上述测试通过。复测时应包含空白图和有字图。
- 在该简中识别器下，58 像素微软雅黑的 `Hello World` 曾被读作 `HeIIo WorId`。可在测试中把英文绘制字体由 Georgia 改为 Microsoft YaHei 复现。使用 Georgia 的测试图可以准确识别，实际屏幕上的相似字形仍可能误识别。程序没有自动改写英文字母。
- 尚未在无语言包、仅英文或多语言包的系统上实测，真实小字、复杂背景和特殊字体的表现取决于本机识别器。
