# Lefty 的服饰与动作更新

Windows 完整版和精简版都可以单独更新小闪电的服饰和动作。**右击 Lefty，选择「有新花样吗」**。更新成功后再右击一次，在「换装」里选择新配饰，或在「来个活儿」里播放新动作。下载内容排在内置选项下方。使用自定义头像时，先在右键菜单选「Lefty」切回小闪电。系统关闭动画或开启高对比度时，动作菜单不可用。

只有手动检查时才会联网。左助读取 [Lefty 最新正式发行版](https://github.com/AlexZander-666/Lefty/releases/latest)的附件，无需重装应用。如果没有对应附件，或本机内容版本已达到或超过发行版中的版本，会提示「暂时没有新花样」。校验失败、网络中断或写入失败时，保留原来的内容。再次启动时只读取本机 `%LOCALAPPDATA%\Luobi\Lefty-looks-v1.json`。文件缺失或损坏时仍可使用内置选项。

## English quick guide

In either Windows edition, right-click Lefty and choose **Get new looks**. After the update, right-click again. Choose an accessory under **Wardrobe** or play an animation under **Do a trick**. Downloaded items appear below the built-in choices. If you use a custom portrait, choose **Lefty** to return to the lightning bolt. Windows high contrast or disabled animations can make **Do a trick** unavailable.

Lefty checks GitHub only on request. It loads saved pixel art offline at startup. A missing release attachment, the same content version or an older version leaves your collection unchanged. Failed downloads keep the existing file. Built-in items remain available even if the local file is damaged.

## 维护发行附件

1. 从[示例文件](../assets/Lefty-looks-v1.json)开始。示例含一件「蝴蝶结」和一段「摇摆眨眼」，后者以每秒 5 帧播放 20 帧。示例随源码提供，公开发行版是否已附带该文件，以实际附件为准。
2. 每次变更都递增 JSON 的 `version`，保留要继续提供的服饰、动作及其原有 ID。每份文件都完整替换上一份下载内容。若需恢复某个早期版本的图案，将其内容复制到更高版本号的新文件。
3. 在获准发布时，把一个名为 `Lefty-looks-v1.json` 的原始 JSON 文件作为附件加入 `AlexZander-666/Lefty` 的正式发行版。文件名中的 `v1` 表示格式版本。程序只查看 [GitHub 最新正式发行版接口](https://docs.github.com/en/rest/releases/releases#get-the-latest-release)返回的那一期，即使应用版本没有变化也可获取内容。以后发布新版本时仍应附带当前文件，避免新用户找不到已有内容。
4. 在仓库根目录运行下列只读命令。核对远端恰有一个同名附件，且字节数和 SHA-256 摘要与本地文件一致。第二组命令使用已配置的 GitHub CLI 查询发布信息。只提交仓库中的 JSON 文件不会触发应用更新。

```powershell
$file = Get-Item -LiteralPath .\assets\Lefty-looks-v1.json
$file.Length
Get-FileHash -LiteralPath $file.FullName -Algorithm SHA256

$release = gh api repos/AlexZander-666/Lefty/releases/latest | ConvertFrom-Json
$release.assets | Where-Object Name -CEQ 'Lefty-looks-v1.json' | Select-Object name, size, digest
```

## 像素格式

文件使用不带 BOM 的 UTF-8 JSON，最大 512 KiB，嵌套最多 6 层。键名区分大小写。根对象只有 `version`、`outfits` 和 `actions`。内容版本为正的 32 位整数，两个数组各最多 24 项，全包至少一项、合计最多 256 帧。拒绝未知键和重复键。

| 字段 | 每件服饰或每个动作的要求 |
| --- | --- |
| `id` | 全包唯一，1–32 个字符，以小写英文字母开头，仅含小写英文字母、数字和连字符 |
| `zh`、`en` | 中文名最多 16 字符，英文名最多 32 字符。可用英文字母、数字、空格和连字符，中文名还可用常用汉字及扩展 A 区汉字。首尾不留空格，至少有一个字母、汉字或数字 |
| `fps` | 每秒 1–12 帧，整数 |
| `frames` | 1 至 `4 × fps` 帧。每帧从上到下恰好 30 行字符串，每行从左向右恰好 36 个像素，至少一个像素可见 |

像素表中，`.` 透明、`#` 深灰、`W` 白、`s` 浅灰、`m` 中灰、`B` 黑、`r` 红、`g` 金。日常装扮用黑白灰，节日配饰可少量点色。服饰覆盖在小闪电身上，留出透明背景。单帧服饰保持静止，多帧会循环。动作帧要画出完整角色，播放时临时替换全身，按帧率循环约 4 秒。可参考[绘制代码](../src/Luobi/TypingAvatar.Lefty.cs)核对位置。

## 校验与复测

[更新服务](../src/Luobi/LeftyPack.cs)复用[程序更新客户端](../src/Luobi/ReleaseClient.cs)。它按[仓库附件 ID](https://docs.github.com/en/rest/releases/assets#get-a-release-asset)取回文件，核对 GitHub 返回的长度与 SHA-256。公开请求受到访问或额度限制时，客户端可使用已登录的 GitHub CLI。文件只包含受限的像素数据和菜单标签，无法指定外部路径或命令。写入前复核本地版本，通过后在同一目录生成临时文件并原子替换。

在解压后的 Windows 程序目录运行 `.\Lefty.exe --self-test --avatar-only | Write-Output`。[更新测试](../tests/App/LeftyPackChecks.cs)使用模拟响应和临时目录，覆盖损坏、取消、超限、同版、旧版、并发更新与目标锁定。正式附件上传后，另需通过软件手动检查一次，验证新服饰和动作可用，断网重启后仍能加载。模拟测试不代表正式附件已经上线。
