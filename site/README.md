# 左助 · Lefty 网站

直接打开 [index.html](index.html)，或在仓库根目录执行以下命令，再访问 <http://127.0.0.1:8048/>。

```powershell
python -m http.server 8048 --bind 127.0.0.1 --directory site
```

网站是独立的静态目录，不需要构建、登录或 API 令牌。页面使用相对路径与 #home、#features、#preview、#alex 锚点。从文件直接打开时，浏览器可能禁止写剪贴板，网页会选中命令供手动复制。复制不会执行命令。

首页中央显示下载命令、「下载最新版」和语言切换。GitHub、关于 Alex、视频教程和三颗金色「点我」星交替排列。悬停或聚焦时轨道停止移动。拖动星盘可调整方向，点击空白处或成功复制命令可触发光波。动画遵循系统减弱动态效果设置。

点击「视频教程」后，浏览器使用原生播放器按需加载 1080p 视频，可选中英文字幕。关闭弹窗会暂停播放。通过 HTTP 复测字幕、拖动进度、关闭及重新播放。网页副本来自 starlight-clean-20261215 版 Lefty.mp4，使用 H.264/AAC 和 MP4 faststart。

## 网站支持与 GitHub Star

点击任意金色星都会打开支持窗口。网站支持不需要 GitHub 账号。点「去 GitHub 点 Star」只打开仓库，访客自行决定是否加星。网站不读取或修改 GitHub 登录状态。

计数由独立的 [Sites 服务](https://lefty-support-az666.pure-lucky666.chatgpt.site/support) 维护。首次点击发送随机 UUID，成功后浏览器只保留已支持标志，再次点击只读总数。请求失败时用相同编号重试。服务器通过 [R2 条件写入](https://developers.cloudflare.com/r2/api/workers/workers-api-reference/) 保存总数及最近 512 个编号，不提供减一接口。不同浏览器、清除站点数据或自动化请求都可能重复计数，不能据此统计独立人数。

复测时使用模拟请求检查连续点击、失败重试、跨语言切换与重复编号。公网仅用 GET 核对总数，避免测试污染。发布服务时 R2 绑定名须为字符串 BUCKET。若 Git 推送因连接中断未确认，先用 Sites 源码助手核对远端提交，再重试打包。2026-12-15 已按此流程重试并完成部署。

## 下载与更新

[公网网站](https://alexzander-666.github.io/Lefty/) 由同一仓库的 gh-pages 分支根目录提供。部署时保留 index.html、style.css、app.js、galaxy.js、mark.svg、lefty-tutorial.mp4、lefty-zh.vtt 和 lefty-en.vtt。访客可通过版本链接免登录下载，使用首页命令则需在终端配置 GitHub CLI。不要将令牌放入网页。核对新发布时运行以下只读命令。

```powershell
gh repo view AlexZander-666/Lefty --json visibility,defaultBranchRef
gh release view -R AlexZander-666/Lefty --json tagName,assets --jq '{tagName,assets:[.assets[] | {name,digest}]}'
```

每次打开下载指南都会匿名查询 [GitHub 最新正式版](https://api.github.com/repos/AlexZander-666/Lefty/releases/latest)。仅显示该版本的源码和已上传的安装包。沿用 `Lefty-v1.3-win-x64.zip` 这样的命名，平台后缀可为 `win-x64`、`win-x64-lite` 或 `macos-universal`。兼容原有的 ZBW 和 Luobi 前缀。缺失或重复的安装包不显示。查询失败时仅保留最新发布页入口。

首页的 [GitHub CLI 下载命令](https://cli.github.com/manual/gh_release_download) 省略版本号，源码使用 `--archive zip`。发布后重新打开指南，核对标签、安装包和源码链接。功能说明按版本单独维护。

## 复用来源

- [AlexZander-666 仓库星系](https://github.com/AlexZander-666/AlexZander-666/tree/81155ec627da59c6cd3016d9c0a479c7c21690f9/site) 的 space.js、stars.js 和 app.js 提供相机矩阵、透视投影、固定种子星尘、星光和交互逻辑。按作者要求在同一作者的项目中改编。原仓库没有声明通用开源许可。此处以原生 Canvas 缓存旋臂和光晕，保留三维亮星与涟漪，避免加载仓库目录、第三方渲染库或远程资源。
- [关于 Alex](https://alexzander-666.github.io/Lefty/#alex) 的项目数取自[数学成果目录](https://github.com/AlexZander-666/solved-math-problems/blob/main/catalog.json)。2026-12-15 核对时，projects 共 18 项，各项 releases 合计 29 个版本。更新数字时同步修改中英文，版本数不代表论文篇数。标志是项目 assets/Mark.svg 的独立副本。
- 下载版功能依据 [v1.1 说明](https://github.com/AlexZander-666/Lefty/tree/v1.1)。新版预览依据仓库内 docs/capture-tools.md、docs/recording.md、docs/scroll-capture.md、mac/README.md 和 docs/verification.md。发布前再次核对支持范围。
- 复测时分别检查中英文、平台切换、手动复制、键盘焦点、前进后退、暂停、系统减弱动态效果和手机窄屏换行。
