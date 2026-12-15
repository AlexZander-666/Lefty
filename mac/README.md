# 左助 · Lefty · macOS v1.1

[下载 Mac 通用包](https://github.com/AlexZander-666/Lefty/releases/download/v1.1/ZBW-v1.1-macos-universal.zip) · [返回使用指南](../README.md) · [v1.3 开发预览](https://alexzander-666.github.io/Lefty/#preview)

v1.1 发布时使用旧名「纸波纹」（Zephyr）。此版本启动后进入快写，Control+S 只暂存，Control+2 选择记录后按回车复制。

支持 macOS 13 及以上的 Apple 芯片与 Intel Mac。解压后从 Finder 启动 ZBW.app。开发包使用临时签名，无 Apple 开发者签名及公证，系统可能限制打开。

## 快写和最近记录

首次启动、再次打开应用、左击菜单栏图标或按 Control+1 即可在毛玻璃输入框中写字。系统开启「减少透明度」时会使用实色底。快写、工作台草稿互相独立。

- 按 Control+S 将快写存到本次运行的最近记录，清空并隐藏快写框。也可用 Control+Return 或 Command+Return。每条最多 32,767 个 UTF-16 单元。空白或过长的记录会提示修改。Esc 只收起，下一次可续写。
- Control+2 打开最近记录。滚轮或上下键逐条选择，按回车或点按记录复制并收起。到目标输入框自行粘贴。复制会覆盖剪贴板，纸波纹不会自动写入或发送。
- 免费版最多保留最近 5 条，Pro 预览最多 50 条。超限会移除最早的记录。切回免费版时，如果有超过 5 条记录，应用前会显示将删除的数量。取消可保留全部记录和当前版本。确认后第 6 条起的旧记录将永久删除。点「清空」确认删除历史。
- 右击菜单栏图标选择「快捷键…」，可分别自定义快写、最近记录、工作台、屏幕取词和快写内保存。任选 Ctrl、Option 或 Cmd，可叠加 Shift，再选字母或数字。点击「应用」保存，点击「恢复默认」后仍需应用。保存键仅在快写框中生效。快捷键按美式键位注册。
- Control 加数字可能与系统切换桌面等操作冲突，纸波纹不会修改系统设置。启动时不可用的键会在菜单标记，仍可点按对应菜单项。自定义方案与现有注册冲突时会保留原方案。
- 快写和历史仅在内存中保留。退出即清除，请先把需要长期保留的文字复制到文档。

## 工作台

- 按 Control+3 唤起工作台，Command+1 打开拼音、英文直输、手写和符号。拼音使用随包离线词库。手写使用本机 Vision 识别画布，请核对候选。
- 按 Command+E 回改。Control+4 启动框选识别，需允许屏幕录制。仅在主动取词时读取选区。
- 复制或拖放到目标应用。Pro 预览提供单行模拟输入，需辅助功能权限。先选择普通可编辑文本框，再点确认输入。切换焦点可中止。请只在有权输入且允许自动输入的场景使用，并核对结果。
- 按 Command+, 独立切换简体中文或 English 界面、明亮 / 暗黑 / 米白主题、预设轮廓和版本。Pro 预览开放自定义强调色、手绘轮廓和导入素描。选择本地图片时请使用纯色背景、清晰闭合的外轮廓。

## English

The [v1.1 release](https://github.com/AlexZander-666/Lefty/releases/tag/v1.1) predates the Lefty rename. Open ZBW.app. In this version, Control+S saves without changing the clipboard.

Open Quick Note with Control+1 or click the menu bar icon. Control+S, Control+Return or Command+Return saves up to 32,767 UTF-16 units to memory and hides the editor. Esc hides unfinished text. Press Control+2 for recent notes, then scroll or use ↑ and ↓. Click a note or press Return to copy it. Paste it yourself.

Right-click the menu bar icon and choose Keyboard Shortcuts to change any of the four global shortcuts or the local Save key. Combine Ctrl, Option or Cmd with a letter or number. Shift is optional. Click Apply to save changes or confirm restored defaults. Check for conflicts with macOS desktop shortcuts. Zephyr leaves system shortcuts unchanged and keeps your previous bindings if registration fails.

The free tier keeps five notes. Pro Preview keeps 50. Before switching to Free, Zephyr shows how many older notes would be removed. Cancel to keep them all. Confirming permanently deletes all but the five newest notes. Clearing the list or quitting also removes the notes. The separate workspace draft is lost when you quit.

Press Command+, and select English to change the interface. Control+3 opens the workspace. Command+1 opens Pinyin, direct English input, handwriting and symbols. Use Control+4 for local OCR. Copy or drag your draft into the destination. Pro Preview is free to try. Simulated typing requires Accessibility permission and an editable non-password field.

## 构建与本地数据

退出前请保存重要文字。草稿不写入磁盘。外观和快捷键偏好保存在本机，Pro 预览不收费。当前为独立草稿工具，使用系统输入法或内置输入面板。Windows 专有的双光标和跨进程写入逻辑不适用于 Mac。

快写复用 AppKit 的 [NSVisualEffectView](https://developer.apple.com/documentation/appkit/nsvisualeffectview) 和 NSPanel。调研了 [FloatingFilter](https://github.com/CleanCocoa/FloatingFilter) 的面板交互，原生控件可直接满足语言、键盘和系统透明度偏好，无需打包第三方显示框架。工作台及其输入工具按需加载。

源码仓库根目录执行 `bash scripts/package-mac.sh` 可构建通用应用，需 Xcode 命令行工具。脚本校验两个架构和签名并解压运行自测。应用包的 Resources 内含 PinyinIME 许可声明。
