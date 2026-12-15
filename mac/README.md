# 落笔 · macOS 预览版

支持 macOS 13 及以上的 Apple 芯片与 Intel Mac。解压后从 Finder 启动 Luobi.app，左击菜单栏笔尖可显示或收起，右击可更改外观、恢复默认和退出。开发包使用临时签名，无 Apple 开发者签名及公证，系统可能限制打开。

- 按 Control+Option+L 唤起草稿，Command+1 打开拼音、英文直输、手写和符号。拼音使用随包离线词库。手写使用本机 Vision 识别画布，请核对候选。
- 按 Command+E 回改。Control+Option+O 启动框选识别，需允许屏幕录制。仅在主动取词时读取选区。
- 复制或拖放到目标应用。Pro 预览提供单行模拟输入，需辅助功能权限。先选择普通可编辑文本框，再点确认输入。切换焦点可中止。请只在有权输入且允许自动输入的场景使用，并核对结果。
- 按 Command+, 独立切换简体中文或 English 界面、明亮 / 暗黑 / 米白主题、预设轮廓和版本。Pro 预览开放自定义强调色、手绘轮廓和导入素描。选择本地图片时请使用纯色背景、清晰闭合的外轮廓。

Press Command+, and select English to change the interface. Command+1 opens Pinyin, direct English input, handwriting and symbols. Use Control+Option+L to show the draft and Control+Option+O for local OCR. Copy or drag your draft into the destination. Pro preview is free to try. Simulated typing requires Accessibility permission and an editable non-password field.

退出前请保存重要文字。草稿不写入磁盘。外观偏好保存在本机，Pro 预览不收费。当前为独立草稿工具，使用系统输入法或内置输入面板。Windows 专有的双光标和跨进程写入逻辑不适用于 Mac。

源码仓库根目录执行 `bash scripts/package-mac.sh` 可构建通用应用，需 Xcode 命令行工具。脚本校验两个架构和签名并解压运行自测。应用包的 Resources 内含 PinyinIME 许可声明。
