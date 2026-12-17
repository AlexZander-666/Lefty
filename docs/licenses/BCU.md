# Bulk Crap Uninstaller · 旧版源码说明

Windows 本地版 1.3.6 已移除应用卸载与残留清理功能。下列路径和实现仅供核对旧版本的来源与许可。

Windows 1.3.6 no longer includes the app uninstaller or leftover cleanup. These credits and source paths apply to earlier Windows builds only.

旧版 Windows 左助曾在「滚」（卸载软件）中使用 [Bulk Crap Uninstaller](https://github.com/BCUninstaller/Bulk-Crap-Uninstaller/tree/30da609384c98ba6e35c6530129541ea4ff3970a) 的部分核心代码和处理规则。上游作者 Marcin Szeniak 与贡献者，许可见 [Apache 2.0](Apache-2.0.txt) 和 [原始 NOTICE](BCU-NOTICE.txt)。

| 旧版左助文件 | 上游文件与本地修改 |
| --- | --- |
| `src/Luobi/BcuCore.cs` | 取自 `source/UninstallTools/Factory/RegistryFactory.cs`、`ApplicationEntryTools.cs`、`source/KlocTools/Tools/ProcessTools.cs`、`ProcessStartCommand.cs` 和 `source/UninstallTools/Uninstaller/UninstallManager.cs` 的注册表读取、版本规范化、更新筛选、命令拆分和 MSI 卸载逻辑。限制为本地可执行程序及与安装记录产品代码一致的 MSI。 |
| `src/Luobi/BcuCore.cs`、`UninstallService.cs` | 参考 `source/UninstallTools/Factory/InfoAdders/UninstallerTypeAdder.cs` 和 `source/UninstallTools/Uninstaller/BulkUninstallEntry.cs` 的安装器识别及卸载进程跟踪。左助仅观察本次启动的进程及其子进程，检查退出码和安装项，不复制卸载器，不强制终止进程。 |
| `src/Luobi/BcuNames.cs` | 参考 `source/KlocTools/Tools/StringTools.cs`、`source/UninstallTools/Junk/Confidence/ConfidenceGenerators.cs`。只处理明确的版本和架构后缀。简化后的名称必须与安装位置等独立证据相符，不能单凭名称相似删除。 |
| `src/Luobi/UninstallFolders.cs` | 依据 `source/UninstallTools/Junk/Finders/Drive/InstallLocationScanner.cs`、`CommonDriveJunkScanner.cs`。限定系统已知目录、精确名称和独占路径，删除前用文件句柄预检。 |
| `src/Luobi/UninstallRegistry.cs` | 依据 `source/UninstallTools/Junk/Finders/Registry/SoftwareRegKeyScanner.cs`。只匹配厂商和产品专属键，排除共享项，逐棵子树执行事务。 |

旧版左助只提供逐个确认的卸载流程。清单和路径只在本机内存处理。无需另装 BCU，未引入其 GUI、管理员启动器、批量静默模式、统计或联网组件。声明和许可随当时的 Windows 包的 `docs/licenses` 目录分发。
