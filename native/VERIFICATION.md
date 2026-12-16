# 左助 · Lefty 0.3 验收记录

2026-12-16，美东时间。Windows 11 x64，MSVC 14.44 / C++20 / MT，Windows SDK 10.0.26100.0。交付目录为 `dist/native-20261216-045628-131`，`Lefty-with-translation/Lefty.exe` 为本地完整入口。WPF、macOS、安卓和参考 ZIP 保留原样。未提交、推送或发布。

## 实际卸载结果

本机仅对用户明确指定的 voidtools Everything 1.4.1.1032 (x86) 进行了实际卸载。初次进入厂商 NSIS 语言向导后取消，服务和安装项仍在，未计为成功。随后在独立验收入口中使用左助实际的“滚”管理面板、产品预检和卸载工作线程。验收入口限定该版本、发布者、目录和已核对的双文件 SHA-256，不在交付程序中保留验收触发器。

- 采用 [voidtools 无向导卸载接口](https://www.voidtools.com/forum/viewtopic.php?p=28156) 与 [官方参数说明](https://www.voidtools.com/support/everything/command_line_options/)。在标准安装目录下核对产品名、版本、PE 可执行类型、系统信任和发布者签名。此构建的版本资源将类型标为未知，现从签名 PE 头确认是应用而非 DLL。启动前复核文件 ID。由系统处理管理员授权，没有代替用户确认 Windows 提示。
- 直接路径调用系统卸载选项，未调用删除个人配置的选项，未启用额外文件或注册表清理。返回码 0，原卸载项持续消失。独立复查四个卸载注册表视图、Everything 服务及注册、进程、主程序、卸载器、安装目录和公共桌面快捷方式均不存在。用户配置目录仍存在。可重建索引可能由系统卸载流程移除。
- 不对任意 EXE 猜测静默参数。符合条件的 MSI 使用 Windows Installer，受支持的 Everything 1.4 采用已验证的专门接口，其余应用需明确确认才打开厂商向导。无法核实的程序不执行。残留清理仍分组、默认不选、逐项确认。本轮真实操作不包含清理，清理行为由模拟注册表及拦截文件处置的测试覆盖。
- [核心安全边界](core/README.md)。125 项卸载策略、289 项窗口检查、24 项树与身份检查、15 项模拟 MSI 检查均通过。卸载回执见交付目录 `everything/`。

## 参考界面与回归

只读核对指定的 `build-20261216-022743/Lefty-v1.3-win-x64.zip`。ZIP SHA-256 为 `16A9F674E97BEA2C21A6FD3D29791CDE2AF835FC0AAAD73813C9EE99ADE23600`，包内 Lefty.dll 标识为 1.3.0+db01d77。以包内实际功能名和 README 表格为准，不用其他同版本包替代。

- 软件中文名为左助，桌面角色为小左，英文保留 Lefty。参考包 30 项中英名称及默认键逐项核对，角色中文名按用户要求例外。保留新增的 Ctrl+空格「来个活」。界面无付费分层。既有设置迁移保留键位、主题和语言，旧分层值不再生效。
- 经典 Léfty 字标。工作台 5 个顶栏和 8 个底栏工具，右侧固定操作；「还有呢」默认 7 项，与首页互斥，托盘独立 14 项。多余的保存按钮、图片工具子菜单和额外外观选项不再常驻。好喜欢与一键搞定双页签支持改键、搜索、拖动排序与分组、可逆停用。移除功能不会删除用户组件。
- 用户截图的重绘问题与布局变更后复制旧子窗口像素、只重绘父窗有关。批量定位禁用旧像素复用，更新父窗和所有子控件。针对 590×299、530→342→590、530→590→530、四档 DPI 和翻译开关，校验裁剪区与完整重绘一致。拖入、拖出、取消、清空二次确认均有合成测试。[UI 说明](ui/tests/README.md)。
- 文件搜索 141 项、草稿 71 项、标准 Edit 送达 53 项、模型翻译 15 项通过。未用真实外部文本框进行输入。关闭窗口、退出前确认和隐私保护仍生效。

## 长图和区域录制

只读对照本机 Snow Shot 克隆 `0481a9dc532b973021c66f20892ed3a5ac9ef87b`，对稀疏工作区中缺失的文件按同一提交取回并比对 Git 对象摘要。参考 [滚动控制与采样](https://github.com/mg-chao/snow-shot/tree/0481a9dc532b973021c66f20892ed3a5ac9ef87b/snow_shot/src/presentation/capture)、[拼接设计](https://github.com/mg-chao/snow-shot/tree/0481a9dc532b973021c66f20892ed3a5ac9ef87b/snow-crates/crates/snow-stitch-images/src) 及 [录屏选区交互](https://github.com/mg-chao/snow-shot/tree/0481a9dc532b973021c66f20892ed3a5ac9ef87b/snow_shot/src/presentation/recording)。使用独立 C++ 实现，不移植 Qt、GPL 应用代码或图标。

1. 原截图浮层收起和应用重新激活前后的内容可能不同。现采用有效实时首帧，排除近黑或纯色空帧，按拼接耗时及队列压力调整采样。自动下滚由用户开启，逐次核对前台窗口和指针命中目标，不移动实际鼠标。切换目标、失去焦点、匹配中断时停止。动态标题、固定侧栏、分数滚动与悬停状态使用分区匹配和局部接缝选择。
2. 真实 WGC 专用窗口跨进程回归。通过普通截图拖选、点击长截图、自动一步、手动五步、立即完成。416×260 视口得到 416×938，RGB 差异 0，PNG 回读通过；正常和重叠两种预览分别通过 25 个命中点。精确拼接等共 144725 项断言，90 次固定、144 次随机、70 次动态画面及 12 次 1080p 窄内容检查通过。真实排版合成窗口 14 次拼成 720×2658，像素一致。
3. Ctrl+Shift+3 先拖出区域，调整八个手柄和位置后才开始，倒数三秒。拒绝空框或越界。专用 WGC 窗口 440×312，录制偏移 (53,64) 的 319×181 选区，解码 24 帧 1 秒，H.264 以边缘复制补为 320×182。外围蓝值 255，成片最高 28。另用 WARP 哨兵检查两条 MP4 和 GIF、APNG、WebP 路径，动图各 12 帧 1 秒，方向和循环均通过。

## 构建与性能

- 完整版 ZIP 124512471 字节，解压 187176787 字节。轻量包 ZIP 1125532 字节，解压 2136194 字节。独立翻译包 ZIP 123385997 字节。三包分别解压后比对路径、长度和 SHA-256。完整包与轻量包 EXE 摘要均为 `FDCB697D3B51394384D8E3129A4ED39BA307652A5B189B517EB3F7B3231BD5F4`。仅包含已选组件、使用说明和许可，不打包测试目录。
- Windows 11 26300、i9-14900HX、96 DPI。新进程至编辑框接收首字 219.505 ms，快写唤回 46.785 ms。隔离会话的焦点、首字和无参数第二进程重开通过。收起后采样 60.066 秒，工作集 22233088 字节，私有 3153920 字节，进程累计 CPU 250 ms 前后相同。未清理工作集。测试隔离日常热键、角色、偏好和模型。单次热文件缓存读数未达 200 ms 和 20 MiB 目标，不能推断真正冷启动或完整会话常驻。
- 与旧版仍有差异。界面为 C++ 原生控件重建，非原 WPF 二进制。取词使用独立面板，拼音首字母不能覆盖全部多音字。长图完成后在原位编辑器复核。停用不常用功能不会物理删除组件。原版任意坐标布局简化为工具栏吸附。未实测用户具体应用的物理滚轮、触控板、混合多屏、真实音频设备、长期录制与所有厂商软件。不要把 Everything 的卸载结果外推为所有程序无需向导。
- 旧版 0.2 进程可能占用热键。保存旧稿并从旧版托盘退出后，0.3 会再次注册。没有结束用户会话。原 Windows 参考 ZIP、桌面仓库、macOS 与之前单独交付的安卓项目未改动。
- 自动审批拒绝了媒体工作线程清理旧诊断文件的请求，返回 blocked by policy。保留的合成样本和参考缓存位于 artifacts/media，未纳入便携包。

## 复测命令

工作目录为本次独立工作树。Windows PowerShell 7、VS 2022 x64 工具、Windows SDK 10.0.26100、Windows OCR、Python、Pillow、FFmpeg/ffprobe。录屏边界复核只在测试中使用 FFmpeg。没有运行实际卸载的复测脚本。下列命令使用合成测试内容和固定参考包，最后三个窗口测试需在交互桌面中逐条执行。

```powershell
python .\native\tests\reference_labels.py '.\dist\build-20261216-022743\Lefty-v1.3-win-x64.zip'
.\native\build.ps1 -Rebuild -Test
.\native\core\tests\run.ps1 -Translation
.\native\core\tests\file_panel.ps1
.\native\ui\tests\check.ps1 -Render
.\native\media\tests\run.ps1
python .\native\media\tests\verify_animation.py
.\native\package.ps1 -Existing -Translation
$exe = '.\dist\native-20261216-045628-131\Lefty-with-translation\Lefty.exe'
& $exe --self-test | Write-Output
& $exe --scroll-e2e | Write-Output
python .\native\tests\check_region.py $exe
.\native\measure.ps1 -Exe $exe -Foreground
```

测试使用现有的校验后模型和 WebP 组件。无组件时可省略 -Translation 参数；WebP 和模型重建见 [媒体说明](media/README.md) 与 [译文组件说明](core/translation/README.md)。[使用说明](README.md) 和 [界面回归](ui/tests/README.md) 记录其余操作。所有命令都没有提交、推送或发布。
