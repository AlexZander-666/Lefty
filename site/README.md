# 纸波纹网站

直接打开 [index.html](index.html)，或在仓库根目录执行以下命令，再访问 <http://127.0.0.1:8048/>。

```powershell
python -m http.server 8048 --bind 127.0.0.1 --directory site
```

网站是独立的静态目录，不需要构建、登录或 API 令牌。页面使用相对路径与 #home、#features、#preview、#alex 锚点。从文件直接打开时，浏览器可能禁止写剪贴板，网页会选中命令供手动复制。复制不会执行命令。

首页中央固定显示下载命令。六颗带文字的星星分别提供功能介绍、GitHub 仓库、关于 Alex、下载指南、动画控制和语言切换。鼠标悬停或键盘聚焦时导航停止移动。宽屏沿闭合轨道旋转，空间不足时分为上下两段弧线。拖动星盘可调整方向，点击空白处或成功复制命令可触发光波。按 Esc 可退出说明窗口。

## 下载与更新

网站只展示命令。私有仓库的下载需要用户在自己的终端安装 GitHub CLI 并用有读取权限的账号登录。不要将令牌放入网页。核对新发布时运行以下只读命令。

```powershell
gh repo view AlexZander-666/Zephyr --json visibility,defaultBranchRef
gh release view -R AlexZander-666/Zephyr --json tagName,assets --jq '{tagName,assets:[.assets[] | {name,digest}]}'
```

下载示例固定在已核对的 v1.1，避免新版包名或功能变动使说明失效。发布新版后，同步修改 app.js 的版本和匹配模式、index.html 的初始命令、版本链接及功能说明。两个模式必须各自只命中一个对应系统的标准 ZIP。用空目录实测命令后，以 Get-FileHash 对照 Release 的 SHA-256。源码选项克隆默认分支，与本地开发进度可能不同。

## 复用来源

- [AlexZander-666 仓库星系](https://github.com/AlexZander-666/AlexZander-666/tree/81155ec627da59c6cd3016d9c0a479c7c21690f9/site) 的 space.js、stars.js 和 app.js 提供相机矩阵、透视投影、固定种子星尘、星光和交互逻辑。按作者要求在同一作者的项目中改编。原仓库没有声明通用开源许可。此处以原生 Canvas 缓存旋臂和光晕，保留三维亮星与涟漪，避免加载仓库目录、第三方渲染库或远程资源。
- 作者信息取自 [Alex 的公开介绍](https://github.com/AlexZander-666/AlexZander-666#readme)。标志是项目 assets/Mark.svg 的独立副本。
- 下载版功能依据 [v1.1 说明](https://github.com/AlexZander-666/Zephyr/tree/v1.1)。新版预览依据仓库内 docs/capture-tools.md、docs/recording.md、docs/scroll-capture.md、mac/README.md 和 docs/verification.md。发布前再次核对支持范围。
- 复测时分别检查中英文、平台切换、手动复制、键盘焦点、前进后退、暂停、系统减弱动态效果和手机窄屏换行。
