# Lertaro 文件名搜索源码说明

Windows 版左助的免费本地文件查找功能复用了 [Lertaro 的文件名搜索代码](https://github.com/Lertaro/Lertaro/tree/56f8f3cc6d8e942ace3c4cd03f3d618978a63a20)。固定版本为 `56f8f3cc6d8e942ace3c4cd03f3d618978a63a20`，随包附带[上游 MIT 许可证原文](Lertaro.txt)。

原生实现见 [search.cpp](../../native/app/search.cpp)。以下记录旧版的移植来源。

- [SearchNameOrderComparer.cs](https://github.com/Lertaro/Lertaro/blob/56f8f3cc6d8e942ace3c4cd03f3d618978a63a20/Core/SearchIndex/SearchNameOrderComparer.cs) 使用数字段的有效长度和字面顺序排列文件名，使“文件2”先于“文件10”。保留上游比较逻辑，调整命名空间和可见性。
- [SearchTextNormalizer.cs](https://github.com/Lertaro/Lertaro/blob/56f8f3cc6d8e942ace3c4cd03f3d618978a63a20/Core/SearchIndex/SearchTextNormalizer.cs) 提供全角 ASCII 和空格折叠规则。左助使用 .NET 的 NFC 规范化，省去高亮位置映射，保留原始文件名和路径。按空格分词，所有词均须命中，优先显示完整文件名、主名和前缀匹配。

[LiveDirectorySearcher.cs](https://github.com/Lertaro/Lertaro/blob/56f8f3cc6d8e942ace3c4cd03f3d618978a63a20/Core/Services/Search/LiveDirectorySearcher.cs) 的队列遍历和分批返回方式用于 `FileSearch.cs`。左助只在搜索期间查询现有 [Windows Search 索引](https://learn.microsoft.com/windows/win32/search/using-sql-and-aqs-to-query-the-index) 并按需补查本地固定盘。先检查常用目录，再逐层遍历。直接遍历略过系统安装目录及其他用户目录，跳过隐藏、系统、离线和重解析点条目。每次最多检查 20 万个目录项，约 3 秒后停止继续枚举。文件系统或索引调用本身可能更久。结果按匹配程度取前 50 项，未入索引的深层文件可能遗漏。

回车或双击使用 [SHOpenFolderAndSelectItems](https://learn.microsoft.com/windows/win32/api/shlobj_core/nf-shlobj_core-shopenfolderandselectitems) 在文件资源管理器中选中文件。以上逻辑在 .NET 8 中本机运行，左助不读取文件内容、不记录查询或路径。无需安装 Lertaro 应用、.NET 10 桌面运行时、管理员索引服务或插件。可在 Release 目录运行 `./Lefty.exe --self-test --files-only | Write-Output`，使用合成文件和模拟定位动作复测。
