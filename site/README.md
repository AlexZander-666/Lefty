# 左助 · Léfty 网站

页面顶部居中排列 macOS、Windows 完整版和 Windows 精简版，三个按钮通过 GH-Proxy 获取 GitHub Release 原始附件。命令栏提供 Windows 完整版、精简版、macOS 和源码切换，命令中的地址始终指向 GitHub。两款听写模型可从 HF Mirror 获取，引擎、版本和摘要见[语音清单](../docs/licenses/Voice.md)。

## 2026-12-16 下载安全复测

Chrome 159 的三条轻量版拦截记录分别来自官网、GitHub 和 CNB，最终下载主机均为 `asset.cnb.cool`，判定为 `kDangerousHost`。同一浏览器从 [GitHub Release 原始附件](https://github.com/AlexZander-666/Lefty/releases/download/native-v0.3.0/Lefty-native-v0.3.0-win-x64.zip) 下载完成，最终主机为 `release-assets.githubusercontent.com`。两个来源的样本均为 1,976,434 字节，SHA-256 为 `3a9672b898cf61daacc3c8c1132dc546b69cd47a4fd1fccf8b192e75d7840a47`。EXE 与 DLL 未签名。下载成功和摘要一致不能证明软件无害，也不能确定 Google 标记镜像的具体原因。

该记录针对旧版原生包，旧原生包仅用 GitHub。不要关闭安全防护或强行保留被拦截的文件。2026-12-17 复查 Windows v1.3.3 时，CNB 的 HEAD 返回 200，但 GET 仍重定向到此前告警主机，故下载器不使用 CNB。授权发布后在 Chrome 核对实际下载路径和摘要。

2026-12-17 本地依次通过 `https://gh-proxy.com/` 加 GitHub 原始附件地址匿名 GET，禁用重定向。macOS v1.3.2（3,168,574 字节）、Windows 完整版 v1.3.3（194,536,315 字节）及精简版 v1.3.3（3,329,972 字节）均与 GitHub 公布的大小和 SHA-256 一致。下载按钮为普通直链，不代替浏览器保护或本地校验。

首页标志使用 [mark.svg](mark.svg)，英文显示字标 **Léfty** 使用 [lefty-wordmark.svg](lefty-wordmark.svg)。中文名仍为「左助」，仓库名、下载命令和分发文件名仍用 `Lefty`。

**Léfty** is the display wordmark. The Chinese name remains 左助. The repository, download commands and filenames still use `Lefty`.

直接打开 [index.html](index.html)，或在仓库根目录执行以下命令，再访问 <http://127.0.0.1:8048/>。

```powershell
python -m http.server 8048 --bind 127.0.0.1 --directory site
```

网站是独立的静态目录，不需要构建、登录或 API 令牌。页面使用相对路径与 #home、#features、#preview、#alex 锚点。从文件直接打开时，浏览器可能禁止写剪贴板，网页会选中命令供手动复制。复制不会执行命令。

首页命令下方仅保留居中的语言切换。GitHub、关于 Alex、视频教程和三颗金色「点我！」星交替排列。悬停或聚焦时轨道停止移动。拖动星盘可调整方向，点击空白处或成功复制命令可触发光波。动画遵循系统减弱动态效果设置。

点击「视频教程」后，浏览器使用原生播放器按需加载 1080p 视频。可跳转到工作台、快写与输入、截图与取词、长截图与录屏、翻译与听写、小闪电、文件与卸载七个章节。字幕随网页语言选择，也可在播放器内更改。关闭弹窗会暂停播放。通过 HTTP 复测字幕、跳转、关闭及重新播放。网页视频由 pixel13/Lefty.mp4 转码，保留 24 fps 和原 AAC 音轨，使用 H.264 和 MP4 faststart。中英文 WebVTT 字幕从原片提取。

## 链接下载预告

旧的 #preview 地址打开使用指南。教程和指南分别链接到 [工作版宣传片](lefty-link.mp4)，保留原教程及双语字幕。链接下载尚未随正式版发布。

## 网站支持与 GitHub Star

点击任意金色星都会打开支持窗口。网站支持不需要 GitHub 账号。点「去 GitHub 点 Star」只打开仓库，访客自行决定是否加星。网站不读取或修改 GitHub 登录状态。

计数由独立的 [Sites 服务](https://lefty-support-az666.pure-lucky666.chatgpt.site/support) 维护。首次点击发送随机 UUID，成功后浏览器只保留已支持标志，再次点击只读总数。请求失败时用相同编号重试。服务器通过 [R2 条件写入](https://developers.cloudflare.com/r2/api/workers/workers-api-reference/) 保存总数及最近 512 个编号，不提供减一接口。不同浏览器、清除站点数据或自动化请求都可能重复计数，不能据此统计独立人数。

复测时使用模拟请求检查连续点击、失败重试、跨语言切换与重复编号。公网仅用 GET 核对总数，避免测试污染。发布服务时 R2 绑定名须为字符串 BUCKET。若 Git 推送因连接中断未确认，先用 Sites 源码助手核对远端提交，再重试打包。2026-12-15 已按此流程重试并完成部署。

## 下载与更新

网站指南介绍 Windows 11 x64 C# v1.3.3 版。完整版自带 .NET 8 桌面运行时和离线翻译模型，动画教程共 13 步。精简版需安装 .NET 8 Desktop Runtime x64，省去翻译入口、模型、推理库和翻译教程，共 12 步。其余功能相同。文案与[应用说明](../README.md#选择安装包)同步。

The guide describes the Windows 11 x64 C# v1.3.3 editions. Full includes the .NET 8 Desktop Runtime, offline translation and 13 lessons. Lite requires .NET 8 Desktop Runtime x64 and omits translation controls, models, inference libraries and the translation lesson. Its tour has 12 lessons. Both editions share the other features.

Windows 版保留 Léfty 字标，提供明亮、暗黑、米白三套主题。应用图标、托盘图标与约 1.6 秒的启动动画都使用没有嘴巴、只有两只黑眼睛的小闪电。

两版均可右击 Lefty，从「来个活儿」点播 18 种内置动作。「小短腿开转」表现为跑动中双脚各自转出一个小旋涡。「滑一圈」使用滑板。其他动作包括「空中翻个跟头」「原地翻跟头」「倒栽葱」「躲进纸箱」「打个喷嚏」和「没电了」。最后一个动作依次表现倒下、充电与弹起。「桌面跑跳和飞行」可单独关闭自主移动。「有新花样吗」由用户在应用中主动触发，检查 GitHub 最新正式版附件 `Lefty-looks-v1.json`。外观包只含数据，校验 SHA-256 后可在「换装」和「来个活儿」中选用新内容，失败保留旧包。无需升级主程序。[外观包](../docs/lefty-pack.md)尚未发布。

Windows offers Light, Dark and Ivory themes. The app icon, tray icon and 1.6-second startup animation show the same lightning bolt with two black eyes and no mouth.

Both editions offer 18 built-in actions under **Do a trick**. Each foot spins into a whirl in **Whirlwind dash**. **Skate break** uses a skateboard. Other actions include **Loop the loop**, **Flip in place**, **Head over heels**, **Box hideout**, **Achoo** and **Low battery**, where Lefty falls over, recharges and springs back up. Turn off **Roam the desktop** to stop automatic travel independently. The app checks for `Lefty-looks-v1.json` in the latest stable GitHub release when you choose **Get new looks**. After SHA-256 verification, data-only additions appear in **Wardrobe** and **Do a trick** without an app upgrade. Failed checks leave the previous pack intact. No pack has been published yet.

[官网](https://lefty.zuo.dpdns.org/) 从 main 的 site 或 [GitHub Pages](https://alexzander-666.github.io/Lefty/) 的 gh-pages 根目录部署。两处须保持一致，保留 gh-pages 的 downloads.json。旧构建器会改写下载主机，移除 packageUrl 后还会导致构建失败。现只处理资源版本及视频分片。运行 python -I scripts/lefty-pages/build.py site artifacts/site-new，然后设置 LEFTY_SITE 指向新目录，执行 node --test tests/downloads.test.cjs。上线后核对 /_sync.json、三个镜像与命令地址。

```powershell
gh repo view AlexZander-666/Lefty --json visibility,defaultBranchRef
gh release view v1.3.3 -R AlexZander-666/Lefty --json tagName,assets --jq '{tagName,assets:[.assets[] | {name,size,digest}]}'
```

Windows 的 `#download-win` 和 `#download-lite` 保留 GitHub 原始入口。升级前另存草稿，退出旧版并将旧目录改名备份。将新版解压到空目录，再放回原位置并沿用原目录名，保留 Lefty.exe 的完整路径。

首页并行读取工作流生成的 `downloads.json` 与 GitHub `/releases?per_page=100`。GitHub 目录按数字版本为 Windows 完整版、精简版和 Mac 通用包分别匹配最新正式附件，校验文件名、上传状态、大小范围及 SHA-256 格式。若接口不可用，则在已取得的清单和内置版本中选择。当前工作流仍只导出成对的 Windows 附件。发布后同步更新 `app.js` 的内置数据、`index.html` 的三条直链与默认命令和测试中的固定版本。

内置 Windows 文件名为 `Lefty-v1.3.3-win-x64.zip` 和 `Lefty-v1.3.3-win-x64-lite.zip`。GitHub 的 [清单工作流](https://github.com/AlexZander-666/Lefty/actions/workflows/downloads.yml) 由发布事件、手动运行和每小时第 17 分钟触发。不要把未发布的 Mac 构建产物写入清单。

Mac 的 `#download-mac` 和自动选线仅尝试 [GH-Proxy](https://gh-proxy.com/docs/github-accelerator) 的两个域名。自动下载须核对大小和官方 SHA-256 才交给浏览器保存。运行 `node --test tests/downloads.test.cjs` 检查动态目录、平台切换、命令、选线及损坏包拦截。手动直链不执行网页校验。

The three header buttons use GH-Proxy. The command bar links to GitHub only. macOS automatic downloads check size and SHA-256 against release metadata. Verify manual downloads separately.

## 复用来源

- [AlexZander-666 仓库星系](https://github.com/AlexZander-666/AlexZander-666/tree/81155ec627da59c6cd3016d9c0a479c7c21690f9/site) 的 space.js、stars.js 和 app.js 提供相机矩阵、透视投影、固定种子星尘、星光和交互逻辑。按作者要求在同一作者的项目中改编。原仓库没有声明通用开源许可。此处以原生 Canvas 缓存旋臂和光晕，保留三维亮星与涟漪，避免加载仓库目录、第三方渲染库或远程资源。
- [关于 Alex](https://alexzander-666.github.io/Lefty/#alex) 的项目数取自[数学成果目录](https://github.com/AlexZander-666/solved-math-problems/blob/main/catalog.json)。2026-12-15 核对时，projects 共 18 项，各项 releases 合计 29 个版本。更新数字时同步修改中英文，版本数不代表论文篇数。
- 首页图标与标签页图标取自 [Luobi.ico](../src/Luobi/Luobi.ico) 的 24×24 帧。Léfty 字标取自 [Wordmark.cs](../src/Luobi/Wordmark.cs) 的 28×12 点阵。更新时同步调整页面资源的缓存版本号。
- 旧版指南依据[历史说明](https://github.com/AlexZander-666/Lefty/blob/bbb89aa93a47d0a8a2d9ac815eba16bb7b773c1b/README.md)。新版预览依据仓库内 docs/capture-tools.md、docs/recording.md、docs/scroll-capture.md、mac/README.md 和 docs/verification.md。天台样图由原生 Canvas 绘制，滚动预览使用有序列表，拖动使用 Pointer Events，不引入依赖。发布前再次核对支持范围。
- 复测时分别检查中英文、平台切换、手动复制、键盘焦点、前进后退、星系拖动、系统减弱动态效果和手机窄屏换行。
