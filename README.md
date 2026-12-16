**[国内下载](https://cnb.cool/lefty-downloads/lefty/-/releases)　·　[Windows 完整版](https://cnb.cool/lefty-downloads/lefty/-/releases/download/native-v0.3.0/Lefty-native-v0.3.0-win-x64-full.zip)　·　[macOS 通用版](https://cnb.cool/lefty-downloads/lefty/-/releases/download/v1.3/Lefty-v1.3-macos-universal.zip)　·　[Windows 轻量版](https://cnb.cool/lefty-downloads/lefty/-/releases/download/native-v0.3.0/Lefty-native-v0.3.0-win-x64.zip)　·　[独立翻译组件](https://cnb.cool/lefty-downloads/lefty/-/releases/download/native-v0.3.0/Lefty-Translation-win-x64.zip)**

# 左助 · Léfty Native 0.3.0

当前主版本是 Windows 11 x64 原生版，使用独立版本号。解压后双击 `Lefty.exe` 即可使用。切换版本前，请先保存草稿，从托盘退出旧版，再将新包解压到独立目录。

## 国内下载

| 下载 | 大小 | 选择建议 |
| --- | ---: | --- |
| [Windows 完整版](https://cnb.cool/lefty-downloads/lefty/-/releases/download/native-v0.3.0/Lefty-native-v0.3.0-win-x64-full.zip) | 125.37 MB | 已包含离线翻译 |
| [Windows 轻量版](https://cnb.cool/lefty-downloads/lefty/-/releases/download/native-v0.3.0/Lefty-native-v0.3.0-win-x64.zip) | 1.98 MB | 独立运行，可稍后添加翻译 |
| [独立翻译组件](https://cnb.cool/lefty-downloads/lefty/-/releases/download/native-v0.3.0/Lefty-Translation-win-x64.zip) | 123.39 MB | 将本版组件解压到轻量版目录，让 `Translation` 与 `Lefty.exe` 同级 |
| [macOS 1.3 通用版](https://cnb.cool/lefty-downloads/lefty/-/releases/download/v1.3/Lefty-v1.3-macos-universal.zip) | 3.07 MB | macOS 13 及以上，支持 Apple 芯片与 Intel |

[原生版使用说明](native/README.md) · [构建与验证](native/VERIFICATION.md) · [性能报告](docs/native-performance-20261216.md) · [发布说明及 SHA-256](https://github.com/AlexZander-666/Lefty/releases/tag/native-v0.3.0) · [官网](https://alexzander-666.github.io/Lefty/)

Mac 用户请解压并从 Finder 启动 Lefty.app。应用采用临时签名，未经 Apple 公证，系统可能限制打开。详见 [Mac 使用说明](mac/README.md) 和 [Mac 构建来源与 SHA-256](https://github.com/AlexZander-666/Lefty/releases/tag/v1.3)。

国内镜像每个平台只保留最新版。若直链已更新，请前往[国内下载站](https://cnb.cool/lefty-downloads/lefty/-/releases)或 [GitHub 历史版本](https://github.com/AlexZander-666/Lefty/releases)。

**Windows 11 x64** — Download Full for offline translation or Lite for a smaller standalone app. Save drafts, quit the previous build from the tray, extract to a new folder and run `Lefty.exe`.

## 从源码构建

Windows 使用 Visual Studio x64 C++ 工具链、Windows SDK 和 PowerShell 7。在仓库根目录运行以下命令，生成的程序位于 `artifacts/native/Lefty.exe`。

```powershell
.\native\build.ps1 -Rebuild -Test
.\native\ui\tests\check.ps1
.\native\media\tests\run.ps1
.\native\core\tests\run.ps1
.\native\core\tests\file_panel.ps1
```

[媒体模块](native/media/README.md)介绍可选 WebP 编码器。[翻译构建说明](docs/licenses/Translation.md)列出模型与插件准备步骤。插件构建会更新宿主的校验清单，随后需重新构建宿主。仅打包轻量版可运行 `.\native\package.ps1 -Existing`，已有配套翻译组件时追加 `-Translation`。

macOS 需要 Xcode 命令行工具，在 Mac 上运行 `bash scripts/package-mac.sh`。双端共享资源位于 [assets](assets)。

## 历史版本

[Windows v1.3 下载](https://github.com/AlexZander-666/Lefty/releases/tag/v1.3) · [C# 和 WPF 源码、测试与构建说明](https://github.com/AlexZander-666/Lefty/tree/v1.3) · [原生 0.3.0 首发源码](https://github.com/AlexZander-666/Lefty/tree/native-v0.3.0) · [关于 Alex](https://alexzander-666.github.io/Lefty/#alex)
