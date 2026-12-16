# 左助 · Léfty 网站

首页标志使用 [mark.svg](mark.svg)，英文显示字标 **Léfty** 使用 [lefty-wordmark.svg](lefty-wordmark.svg)。中文名仍为「左助」，仓库名、下载命令和分发文件名仍用 `Lefty`。

**Léfty** is the display wordmark. The Chinese name remains 左助. The repository, download commands and filenames still use `Lefty`.

直接打开 [index.html](index.html)，或在仓库根目录执行以下命令，再访问 <http://127.0.0.1:8048/>。

```powershell
python -m http.server 8048 --bind 127.0.0.1 --directory site
```

网站是独立的静态目录，不需要构建、登录或 API 令牌。页面使用相对路径与 #home、#features、#preview、#alex 锚点。从文件直接打开时，浏览器可能禁止写剪贴板，网页会选中命令供手动复制。复制不会执行命令。

首页中央显示下载命令、「下载最新版」、「交互演示」、语言及动画开关。GitHub、关于 Alex、视频教程和三颗金色「支持左助」星交替排列。悬停或聚焦时轨道停止移动。拖动星盘可调整方向，点击空白处或成功复制命令可触发光波。动画遵循系统减弱动态效果设置。

点击「视频教程」后，浏览器使用原生播放器按需加载 1080p 视频。可跳转到听写、贴图、模拟输入、取词和长截图章节。字幕随网页语言选择，也可在播放器内更改。关闭弹窗会暂停播放。通过 HTTP 复测字幕、跳转、关闭及重新播放。原片来自 starlight-clean-20261215 版 Lefty.mp4，使用 H.264/AAC 和 MP4 faststart，部分界面已更新。

## 交互演示

[新版预览](index.html#preview)使用网页内的样例。操作不会读取桌面、模拟输入或修改应用设置。只有点下载图标或在标注演示中按 Ctrl+S 才会导出 `Lefty-demo.png`。预览与 [使用指南](index.html#features)均标明公开发行版可能不同。

- 截图标注。点图标试用矩形、画笔、箭头、文字和马赛克。T、M、Ctrl+Z 分别切换文字、马赛克和撤销上一步。PNG 仅包含标注后的样图，不包含选区和工具栏。
- 滚动长截图。向下滚动左侧列表，核对蓝框预览随进度增长，绿框覆盖最新一屏。回滚时应保留最长进度。列表获得焦点后按 Enter 完成，点「滚动长截图」重试，Esc 退出。
- 拖动图标。把「真敲了啊」拖到首页和菜单，核对两边只有一个实例。也可点按，或聚焦后按空格移动。拖出范围或拖动中按 Esc 不改位置。真实应用仍需在目标框确认。

## 网站支持与 GitHub Star

点击任意金色星都会打开支持窗口。网站支持不需要 GitHub 账号。点「去 GitHub 点 Star」只打开仓库，访客自行决定是否加星。网站不读取或修改 GitHub 登录状态。

计数由独立的 [Sites 服务](https://lefty-support-az666.pure-lucky666.chatgpt.site/support) 维护。首次点击发送随机 UUID，成功后浏览器只保留已支持标志，再次点击只读总数。请求失败时用相同编号重试。服务器通过 [R2 条件写入](https://developers.cloudflare.com/r2/api/workers/workers-api-reference/) 保存总数及最近 512 个编号，不提供减一接口。不同浏览器、清除站点数据或自动化请求都可能重复计数，不能据此统计独立人数。

复测时使用模拟请求检查连续点击、失败重试、跨语言切换与重复编号。公网仅用 GET 核对总数，避免测试污染。发布服务时 R2 绑定名须为字符串 BUCKET。若 Git 推送因连接中断未确认，先用 Sites 源码助手核对远端提交，再重试打包。2026-12-15 已按此流程重试并完成部署。

## 下载与更新

网站指南介绍 Windows 预览版。完整版自带 .NET 8 桌面运行时和离线翻译模型，动画教程共 13 步。精简版需安装 .NET 8 Desktop Runtime x64，省去翻译入口、模型、推理库和翻译教程，共 12 步。其余功能相同。文案与[应用说明](../README.md#选择安装包)同步。

The guide describes the Windows preview. Full includes the .NET 8 Desktop Runtime, offline translation and 13 lessons. Lite requires .NET 8 Desktop Runtime x64 and omits translation controls, models, inference libraries and the translation lesson. Its tour has 12 lessons. Both editions share the other features.

Windows 预览版保留 Léfty 字标，界面采用黑白灰像素风，提供明亮、暗黑、米白三套主题。应用图标、托盘图标与约 1.6 秒的启动动画都使用没有嘴巴、只有两只黑眼睛的小闪电。

两版均可右击 Lefty，从「来个活儿」点播 18 种内置动作。「小短腿开转」表现为跑动中双脚各自转出一个小旋涡。「滑一圈」使用滑板。其他动作包括「空中翻个跟头」「原地翻跟头」「倒栽葱」「躲进纸箱」「打个喷嚏」和「没电了」。最后一个动作依次表现倒下、充电与弹起。「桌面跑跳和飞行」可单独关闭自主移动。「有新花样吗」由用户在应用中主动触发，检查 GitHub 最新正式版附件 `Lefty-looks-v1.json`。外观包只含数据，校验 SHA-256 后可在「换装」和「来个活儿」中选用新内容，失败保留旧包。无需升级主程序。[外观包](../docs/lefty-pack.md)尚未发布。

The Windows preview pairs grayscale pixel art with the Léfty wordmark. Light, Dark and Ivory themes remain available. The app icon, tray icon and 1.6-second startup animation show the same lightning bolt with two black eyes and no mouth.

Both editions offer 18 built-in actions under **Do a trick**. Each foot spins into a whirl in **Whirlwind dash**. **Skate break** uses a skateboard. Other actions include **Loop the loop**, **Flip in place**, **Head over heels**, **Box hideout**, **Achoo** and **Low battery**, where Lefty falls over, recharges and springs back up. Turn off **Roam the desktop** to stop automatic travel independently. The app checks for `Lefty-looks-v1.json` in the latest stable GitHub release when you choose **Get new looks**. After SHA-256 verification, data-only additions appear in **Wardrobe** and **Do a trick** without an app upgrade. Failed checks leave the previous pack intact. No pack has been published yet.

[公网网站](https://alexzander-666.github.io/Lefty/) 由同一仓库的 gh-pages 分支根目录提供。部署时保留 index.html、style.css、preview.css、app.js、preview.js、galaxy.js、mark.svg、lefty-wordmark.svg、lefty-tutorial.mp4、lefty-zh.vtt 和 lefty-en.vtt。访客可通过版本链接免登录下载，使用首页命令则需在终端配置 GitHub CLI。不要将令牌放入网页。核对新发布时运行以下只读命令。

```powershell
gh repo view AlexZander-666/Lefty --json visibility,defaultBranchRef
gh release view -R AlexZander-666/Lefty --json tagName,assets --jq '{tagName,assets:[.assets[] | {name,digest}]}'
```

每次打开下载指南都会匿名查询 [GitHub 最新正式版](https://api.github.com/repos/AlexZander-666/Lefty/releases/latest)。仅显示该版本的源码和已上传的安装包。沿用 `Lefty-v1.3-win-x64.zip` 这样的命名，平台后缀可为 `win-x64`、`win-x64-lite` 或 `macos-universal`。兼容原有的 ZBW 和 Luobi 前缀。缺失或重复的安装包不显示。查询失败时仅保留最新发布页入口。

首页的 [GitHub CLI 下载命令](https://cli.github.com/manual/gh_release_download) 省略版本号，Windows 默认匹配 `*-win-x64.zip`，源码使用 `--archive zip`。下载指向 GitHub 公开发行版，预览说明不代表两种 ZIP 已公开。发布后重新打开指南，核对版本标签、实际可选的安装包和源码链接。不要在预览说明中写死压缩包大小。

Downloads follow the latest public GitHub release. The Windows command selects `*-win-x64.zip`. Show a Lite link only when the release actually contains a matching ZIP.

## 复用来源

- [AlexZander-666 仓库星系](https://github.com/AlexZander-666/AlexZander-666/tree/81155ec627da59c6cd3016d9c0a479c7c21690f9/site) 的 space.js、stars.js 和 app.js 提供相机矩阵、透视投影、固定种子星尘、星光和交互逻辑。按作者要求在同一作者的项目中改编。原仓库没有声明通用开源许可。此处以原生 Canvas 缓存旋臂和光晕，保留三维亮星与涟漪，避免加载仓库目录、第三方渲染库或远程资源。
- [关于 Alex](https://alexzander-666.github.io/Lefty/#alex) 的项目数取自[数学成果目录](https://github.com/AlexZander-666/solved-math-problems/blob/main/catalog.json)。2026-12-15 核对时，projects 共 18 项，各项 releases 合计 29 个版本。更新数字时同步修改中英文，版本数不代表论文篇数。标志是项目 assets/Mark.svg 的独立副本。
- 旧版指南依据[历史说明](https://github.com/AlexZander-666/Lefty/blob/bbb89aa93a47d0a8a2d9ac815eba16bb7b773c1b/README.md)。新版预览依据仓库内 docs/capture-tools.md、docs/recording.md、docs/scroll-capture.md、mac/README.md 和 docs/verification.md。天台样图由原生 Canvas 绘制，滚动预览使用有序列表，拖动使用 Pointer Events，不引入依赖。发布前再次核对支持范围。
- 复测时分别检查中英文、平台切换、手动复制、键盘焦点、前进后退、暂停、系统减弱动态效果和手机窄屏换行。
