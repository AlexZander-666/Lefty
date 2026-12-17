# 左助 · Lefty 1.3.8 · macOS 通用版

**个人非商业使用免费。公司使用（含内部办公）或任何商业用途（含个人接单）均须事先取得付费授权。** [许可全文](https://github.com/AlexZander-666/Lefty/blob/main/LICENSE.md) · [申请授权](https://github.com/AlexZander-666/Lefty/issues/new)

Free for personal, noncommercial use. Company use and all commercial use require a paid license in advance. [License](https://github.com/AlexZander-666/Lefty/blob/main/LICENSE.md) · [Request a license](https://github.com/AlexZander-666/Lefty/issues/new)

[下载 macOS 通用版 v1.3.8（GitHub）](https://github.com/AlexZander-666/Lefty/releases/download/v1.3.8/Lefty-v1.3.8-macos-universal.zip) · [版本说明与 SHA-256](https://github.com/AlexZander-666/Lefty/releases/tag/v1.3.8)

1.3.8 支持彩色截图标注、工作台分组拖放、可配置的模拟输入确认键和本机选区录屏。操作控件使用中性色，打赏爱心保留红色。Mac 使用系统框架，语音包按需安装。本包不包含 Windows 完整版的离线翻译模型。

右击菜单栏图标，在「设置」中管理快捷键、外观和离线听写。主图标和动图倒计时分别保存位置。快写按行高调整大小，换行时优先保持顶边不动。设置或听写期间仍可按 ⌃4 截图，截取静态图片与录制动图各有独立任务。直接录屏在 Lefty 内完成，也可选择 macOS「截屏」设置。

支持 macOS 13 及以上的 Apple 芯片与 Intel Mac。解压后从 Finder 启动 Lefty.app。应用使用临时签名，无 Apple 开发者签名及公证，系统可能限制打开。

## 链接下载

按 **⌃⇧B**，粘贴一条有权下载的公开 HTTP(S) 链接，按回车。点选图标或按数字键 **1 视频、2 MP3、3 字幕、4 全部** 即开始下载。Esc 在选择时返回输入框，下载时取消任务。也可从工作台「还有呢」→「链接下载」打开完整窗口，在底栏选择类型后点下载箭头。快捷键可以修改，旧设置已占用该组合时保留原设置。

点右上角 **…** 设置「画质」和保存文件夹。快捷窗口在输入链接并回车后显示此按钮。两个入口共用设置，默认选择「最高」和系统「下载」文件夹。指定画质上限后，只会选取已知高度不超过该值的视频。下载时，六个圆点依次跳动，启用「减弱动态效果」时改为依次淡入淡出。点「后台下载」隐藏窗口并继续，重新打开可查看结果或取消任务。

此功能无需 Pro。请另行安装 yt-dlp，音视频还需 FFmpeg 和 ffprobe。Homebrew 用户可执行 `brew install yt-dlp ffmpeg`，左助会检查 `/opt/homebrew/bin` 和 `/usr/local/bin`。「全部」保存视频、MP3 和可用的中英文人工字幕。要尝试自动字幕，请单选「字幕」。左助不读取浏览器登录状态，也不覆盖同名文件。

## 桌面小左

按 Control + 空格，在鼠标所在的屏幕唤出小左。每次都会从安卓小左 1.2 的 50 款皮肤和 63 个动作中随机各换一个。动作结束后，小左会留在落点待机。浮窗不拦截鼠标，也不接管键盘焦点。右击菜单栏图标，选择「隐藏小左」即可停止播放。下次启动时默认隐藏。

如果系统输入法或其他程序占用了 Control + 空格，可右击菜单栏图标，选择「小左换装」。若要使用热键，可在「系统设置 → 键盘 → 键盘快捷键 → 输入法」调整已占用的组合，再重新打开左助。左助不会修改系统快捷键。

## 检查更新

左助从 GitHub 正式版中查找 Mac 通用安装包，跳过仅含 Windows 的版本。可重新下载与本机相同的版本，不提供低版本。GitHub 发布信息暂时不可达时，会检查[左助官网目录](https://lefty.zuo.dpdns.org/downloads.json)。目录可能滞后，窗口会标明来源。

右击菜单栏图标，选择「有新活吗」。找到适用版本后，可选「国内链接（镜像站）」或「国外链接（GitHub）」，默认 GitHub。点下载箭头获取 Mac 通用 ZIP。两个来源都按本次查询得到的正式包大小和 SHA-256 校验，通过后保存到「下载」文件夹，重名时自动编号。点文件夹图标可在访达中定位文件，点 × 可取消。左助不会自动安装，退出换版前请先另存草稿。

国内链接使用 GH-Proxy 的 `gh-proxy.com`，只请求公开版本的对应附件，拒绝跳转。镜像和官网目录不使用登录状态。官网目录仅用于查询版本及校验信息，程序按固定仓库、标签和文件名生成公开附件地址。GitHub API 遇到访问限制时，可复用本机已登录的 GitHub CLI。下载失败不会自动切换来源，校验失败会停止下载。

## 启动与工作台

「好喜欢 · 一键搞定」使用独立窗口，首次打开时会尽量避开工作台。切回工作台即可继续输入、调用工具和调整布局。设置窗口持有键盘焦点时仍会保护快捷键编辑，截图快捷键保持可用。

每次启动都直接进入工作台，首次使用也一样。左助运行时，再次打开应用或单击菜单栏图标会将工作台带到前台。右击图标可打开菜单。

工作台右上角固定显示「赏你了」。点开后可单击「支付宝」「微信支付」或按 ← / → 切换收款图。点「关闭」、按 Esc 或 ⌘W 返回。打赏自愿，不影响任何功能。左助只显示应用内的两张图片，不处理付款，也不读取支付结果。

从完全退出状态启动时，鼠标所在屏幕中央会出现一只黑白灰的像素小闪电。它用 1.6 秒淡入、掠过一道银光并淡出。可以直接在工作台打字或按快捷键跳过。开启系统「减弱动态效果」后不播放。切换到其他应用会取消启动动画，左助不会自动切回前台。应用图标、菜单栏、工作台、快写、皮肤预览和教程都使用同一个小闪电形象。

想看演示时，右击菜单栏图标选择「动画教程」，或在工作台点「还有呢」→「动画教程」。用 ← / → 翻页，左下角目录可跳到任意一课。悬停标题或演示可查看详细说明。右上角地球图标切换中英文，点 × 或按 Esc 关闭。

Mac 教程共 9 步。第 3 步介绍工作台布局和窗口缩放，第 5 步演示语音模型下载与校验，第 6–7 步演示截图工具栏、选区录屏和取词。演示只用示例数据，不下载模型、申请权限或开始录制。

## 快写和最近记录

按 Control+1 打开快写输入框，或右击菜单栏图标选择「说写就写」。已显示的工作台仍可操作和拖动，隐藏的工作台不会随快写弹出。系统开启「减少透明度」时会使用实色底。快写、工作台草稿互相独立，切换时各自保留。

- 在快写或工作台按 Control+S「保存」，原文会进入本次运行的最近记录并覆盖系统剪贴板。到目标输入框按 ⌘V 即可粘贴，左助不会代按粘贴或回车。快写保存后清空并收起，工作台保留原稿。系统和其他应用可能在退出后保留剪贴板内容。每条最多 32,767 个 UTF-16 单元。空白草稿不会触发保存提示或覆盖剪贴板。超长或复制失败时保留原文并提示。Esc 只收起，下一次可续写。
- Control+2 打开「最近」，顶栏中央显示当前序号和总数。按 ⌃D 可复制所选记录。可用「复制所选」或「清空最近」管理记录。滚轮或上下键逐条选择，Page Up / Page Down 翻页，Home / End 跳到首条或末条。按回车或点按记录复制并收起。到目标输入框自行粘贴。复制会覆盖剪贴板，左助不会自动写入或发送。
- 所有用户均可保留最近 50 条，超限会移除最早的记录。点「清空」确认删除历史。
- 点快写左侧图标也能保存并复制，即使没有分配保存快捷键。若已移除「保存」，请先从「好喜欢 · 一键搞定」恢复。
- 悬停功能按钮可查看名称和当前快捷键。点工作台底栏的星形或 ⌘ 图标进入「好喜欢 · 一键搞定」，修改、移除或恢复默认后点「应用」，已打开的工作台和快写会同步更新。截图模式中的单字母键只在相应界面生效。Control 加数字可能与系统切换桌面等操作冲突，左助不会修改系统设置。注册失败的组合标记为 ⚠︎，功能仍可点按。自定义方案与现有注册冲突时会保留原方案。

## 好喜欢 · 一键搞定

「还有呢」中的「打回原形」会重置外观、窗口大小与位置、置顶状态、常用区、菜单顺序和手绘图标位置。它只排列已启用的工具，保留已移除的功能状态、语言、草稿、功能改名和快捷键，不会安装组件或重新注册快捷键。升级时沿用已有自定义布局，原封未动的旧默认布局会自动更新。

工作台顶栏依次是 Lefty、「听我说」「钉住」「说写就写」。点 Lefty 可唤出小左并随机换装。底栏依次是「截个der」「不让粘贴？」「链接下载」「好喜欢」「一键搞定」。星形定位到常用列表，⌘ 图标定位到改键区。「皮肤」在「还有呢」中。点实心图钉可取消置顶。长按图标约半秒，拖到同一区域的另一图标上松开，即可调整顺序。顶部和底部常用区分别排序，松开后自动记住，按 Esc 取消。手绘轮廓上的图标可长按后直接拖到新位置。

右击工作台图标、「好喜欢」列表或「还有呢」中的功能，选择「重命名」或「设置快捷键」，会直接定位到该功能。名称中英文分别保存，清空名称或选「恢复默认名称」即可恢复当前语言的默认名。点「应用」保存。原名和自定义名称都可搜索。快捷键冲突时保留原设置。

点底栏星形、⌘ 图标，或右击菜单栏图标从「设置」进入「好喜欢 · 一键搞定」。左侧「好喜欢」可按中英文新旧名称搜索，例如「听我说」或「离线听写」。右侧「一键搞定」用于改键。勾选要常用的工具，点名称再用「前移」「后移」排序，点「应用」。工作台左下角显示常用图标，悬停可查看名称，放不下的收进下拉菜单。快写、最近记录、回改和截图结果的子功能保留在对应窗口，勾选子功能会带上所属入口，取消父项会同时取消其子项。

按住 Shift 连选，按住 Command 或 Control 逐个增减选择。普通单击退出多选。拖到「还有呢」可收纳工具，在菜单内拖动可排序，拖回工作台会加入常用。窄窗口下放不下的图标可以从菜单访问。

在「皮肤」中画出闭合轮廓，再拖动边缘圆点捏形，松手后可撤销。应用后，常用按钮自动分布到书写区外的可用空间。按住 Option 拖动图标调整位置，按住 Option 双击取消该定位。在「好喜欢 · 一键搞定」点「重排按钮」清空定位，或取消「按钮贴合手绘轮廓」恢复普通工具栏，然后点「应用」。空间不足或展开面板时自动使用普通布局。开启系统「减弱动态效果」后不播放回弹。

- 每项功能可设一个快捷键，也可留空。点功能名称，在「一键搞定」选择修饰键和按键，新组合会替换原组合。点「清除快捷键」或选「—」可清空。点「应用」保存。旧版同一功能有多个快捷键时只保留第一个。至少选择 Ctrl、Option 或 Cmd 之一，可叠加 Shift，支持字母、数字和 F1 至 F20。默认组合见下文。全局键按美式键位注册，其他组合按标明的窗口生效。系统编辑键、Esc、记录列表回车和鼠标手势仍保留原用途。模拟键盘输入快捷键只开启原有流程，仍需核对目标和确认输入。
- 仅取消勾选并应用会从常用区移除入口。要停用所有未勾选工具，点「移除不常用」。看到「将移除所有未勾选的功能。」后，点「确认移除」会立即保存并生效。取消不会改变当前配置。停用的入口从工作台和菜单栏菜单移除，快捷键停止响应。菜单栏左击、基础编辑、窗口收起、设置、退出和恢复入口始终保留。移除前请先保存仍需使用的截图或编辑预览。
- 选择已移除功能，点「重新添加」即可离线恢复该项。也可勾选多项并应用，或点「恢复全部功能」保留自定义键并恢复所有工具。「恢复默认」会重置快捷键和常用列表，需再点「应用」。草稿和最近记录仍仅在本次运行期间保留。
- 内置工具与签名应用一同分发。移除会停用有关入口和快捷键，减少控件及部分监听，不会缩小应用包或删除语音文件。需要释放模型占用的磁盘空间时，从同一窗口进入「管理语音包」，在已安装列表中选中文件，点「删除…」并确认。以后可在此选择模型并「下载并校验」或导入本地包。移除听写后仍可管理语音文件。
- 快写和历史仅在内存中保留。退出即清除，请先把需要长期保留的文字复制到文档。

## Mac 默认快捷键 · Default hotkeys

「好喜欢」默认未绑键，可按需设置。其他功能均有一个默认组合键，可单独更改或清除。⌃ 表示 Control，⇧ 表示 Shift，⌥ 表示 Option。只有「全局」一组会注册为系统热键。旧版已分配的键优先，已清空的原默认键和显式空项保持为空，新增默认键遇到冲突也会留空。若系统或辅助功能已占用某个组合，请从菜单操作，或在「好喜欢 · 一键搞定」改键。

My Faves starts unbound. Each other command starts with one shortcut. Only global keys are registered across apps. Existing assignments take priority. Previously cleared defaults and explicit blanks remain unassigned. A new default stays blank if its key is already taken. Use **My Faves & Hotkeys** to reassign or clear a key that conflicts with macOS or assistive controls.

| 范围 · Scope | 按键与功能 · Shortcut and command | 按键与功能 · Shortcut and command |
| --- | --- | --- |
| 全局 · Global | `⌃1` 说写就写 · Jot It Down | `⌃2` 最近 · Memory Lane |
|  | `⌃3` 闪现 · Peekaboo | `⌃4` 截个der · Snap It |
|  | `⌃⇧Q` 一键搞定 · Hotkeys | `⌃⇧1` 动画教程 · Animated Tour |
|  | `⌃⇧W` 语音设置 · Voice Settings | `⌃⇧5` 有新活吗 · What’s New? |
|  | `⌃⇧E` 改改这张 · Touch It Up | `⌃⇧V` 贴张图 · Stick a Pic |
|  | `⌃⇧D` 贴句话 · Stick a Note | `⌃⇧G` 排排坐 · Line ’Em Up |
|  | `⌃⇧2` 随便画 · Doodle Away | `⌃⇧Z` GIF 来五秒 · GIF Me 5s |
|  | `⌃⇧X` APNG 来五秒 · APNG in 5s | `⌃⇧3` 开录 · Roll Camera |
|  | `⌃⇧B` 链接下载 · Download from Link | 未绑定 · Unbound　好喜欢 · My Faves |
| 快写 · Quick Note | `⌃Q` 回去开工 · Back to Work |  |
| 最近 · Recent notes | `⌃D` 复制所选 · Copy Selected | `⌃⌥2` 清空最近 · Clear Recent |
| 两种编辑器 · Both editors | `⌃S` 保存 · Save | `⌃W` 听我说 · Talk to Type |
|  | `⌃R` 皮肤 · Make It Mine | `⌃E` 改个字 · Fix a Typo |
|  | `⌃F` 不让粘贴？ · Type for Me | `⌃G` 钉住 · Pin It |
|  | `⌃Z` 当我没说 · Take It Back | `⌃⌥X` 清空这稿 · Clear This Draft |
|  | `⌃X` 躲一下 · Hide Away | `⌃5` 咋用啊 · How Do I…? |
|  | `⌃⇧R` 打回原形 · Back to Basics |  |
| 回改 · Revision | `⌃⌥C` 逗一下 · Add a Pause | `⌃⌥W` 括起来 · Wrap It Up |
|  | `⌃⌥T` 去掉尾巴 · Trim the Tail |  |
| 截图结果 · Capture results | `⌃⇧T` 贴这儿 · Stick It Here | `⌃⇧C` 抄张图 · Copy Pic |
|  | `⌃⇧S` 全抄走 · Grab All Text | `⌃⌥A` 圈圈画画 · Mark It Up |
|  | `⌃⌥F` 表格搬家 · Grab the Table | `⌃⌥R` 字回来 · Back to Text |
|  | `⌃⇧4` 一截到底 · The Long Shot | `⌃⌥3` 上下分家 · Top & Bottom |
|  | `⌃⌥4` 左右分家 · Side by Side | `⌃⌥S` 存张图 · Save a Pic |
|  | `⌃⌥Q` 扫个码 · Crack the QR |  |

## 工作台

- 使用手绘轮廓时，外圈已容纳的图标不会在内栏重复。工作台按剩余图标与正文调整空间，所有图标都在外圈时内栏自动收起。
- 常用图标增多时，工作台会先加宽，再换行。写长文时会随排版增高，删减后自动收紧。达到屏幕可用空间上限后，正文可滚动，余下图标收进下拉菜单。
- 拖动书写区右下角的双向箭头可固定本次运行的大小。圆角窗口可分别调整宽高，异形窗口沿原轮廓等比缩放。回改或取词需要更大空间时会临时展开。双击箭头恢复自动调整，重新启动也会恢复自动模式。
- 按 Control+3 唤起或收起工作台。也可从快写按 Control+Q 进入工作台。输入文字请使用系统输入法。
- 快写和工作台都可按 Control+E 回改，按 Control+F 打开「不让粘贴？」核对模拟输入。快写回改时按 Esc 关闭回改面板，两份草稿互不覆盖。Control+4 启动框选识别，需允许屏幕录制。可直接置顶原图或复制截图，识别完成后可复制全文。最多同时置顶 5 张图。拖动移动，滚轮缩放，双击切换缩略，Esc 关闭，⌘C 复制，⇧⌘C 复制成功后关闭。退出后不保留贴图。
- 点底栏「不让粘贴？」打开模拟输入引导。将其移入「还有呢」后显示为「真敲了啊」。两种名称均可搜索。单行模拟输入需辅助功能权限。先选择其他应用的普通可编辑文本框，再按 ⌃5 或点击 ✓ 确认。确认键可单独改绑。未设置或发生冲突时保留按钮。切换焦点可中止。请只在有权输入且允许自动输入的场景使用，并核对结果。
- 在快写或工作台按 Control+R 切换简体中文或 English 界面、明亮 / 暗黑 / 米白主题及预设轮廓。还可以手绘轮廓或导入素描。选择本地图片时请使用纯色背景、清晰闭合的外轮廓。升级时恢复旧版暂存的自定义轮廓，并沿用当前主题和语言。
- 以上组合用的是 Control（⌃）。复制、粘贴、撤销等系统编辑操作仍用 Command（⌘）。旧版自定义键优先，若占用了新加入的窗口快捷键，可以从菜单或按钮使用对应功能。

## 截图与录屏

点工作台的「截个der」或按 **Control+4** 启动截图。右下角可以切换框选、窗口、整屏、延时、长图和录屏，点「工具」可录制动图、操作剪贴板、整理贴图或打开画板。下列字母只在截图会话中使用，已移除的工具不会响应。操作按美式键位识别，无需持续按住 Control。

| 阶段 | 按键与操作 |
|---|---|
| 拖动前 | A 框选、W 点窗口、F 点显示器、D 切换 3 秒延时、S 或 L 长图、R 进入选区录屏 |
| 普通框选松开后 | 拖动框内移动，拖动四边或四角调整大小，在框外重新画框。按回车或双击框内确认，Esc 或右击取消 |
| 截图结果 | C 或回车复制图片、P 贴图、E 标注、O 进入取词搜索、S 存储 PNG、T 识别表格、Q 只查看二维码、L 向下续接 |

选择长图后拖出首屏范围，在 3 秒内向下滚动并保留重叠内容。截图结果面板还支持 ⌘C、⌘T、⌘S 或相应的 Control 组合。点入草稿或搜索框后，单字母恢复输入，Control+S 在编辑器中保存并复制文字。Esc 退出当前截图或结果，二维码只显示文本。

- 按 Control+4 后拖动框选，按住 ⌥ 点窗口可截取它在当前显示器上的可见区域，画面可能包含遮挡物。⌘ 点按截取整个显示器。松开鼠标时按住 ⇧ 可延时 3 秒，选择中按 Esc 或右键取消。文字及二维码用本机 Vision 识别，二维码内容作为文字显示，不主动打开链接。
- 在结果面板点「编辑 ▾」→「圈圈画画」。可添加箭头、形状、画笔、文字、序号和高亮，也能裁剪、取当前图像颜色或打码。调色板可选 9 种彩色与 7 档灰阶，手柄和选框保持黑白灰。模糊和马赛克仍可能泄露信息，敏感处请用「实心遮挡」。⌘Z 撤销，⇧⌘Z 重做。复制和存储输出合成图。点「应用并识别」替换面板里的原图并重新识别，点「取消」保留原图。
- 「拼接」会把剪贴板图片接到当前编辑结果下方或右侧并重新识别。结果面板的「编辑 ▾」也能把图片等分为两张贴图，需留出两个空位。
- 只框选表格，点「编辑 ▾」→「表格搬家」。本机 Vision 需将每个单行单元格识别为独立文字框，至少两行两列，行列须对齐且无空缺。首行用作表头，结果以纯文本预览，核对后点「插入完整 Markdown 表格」或「全抄走」。无法可靠区分行列时保留原结果。可选「编辑 ▾」→「字回来」重新识别文字。
- 滚动长图请先框选不含固定栏的区域，点「编辑 ▾」→「一截到底」。面板收起后，在原窗口向下滚动一次，保留约三分之一重叠区域。左助在 3 秒后对同一位置取图并匹配，期间请勿切换页面或窗口。可多次续接。重复白边不会单独构成第二个有效匹配。左助会核对重叠区全部像素，重复正文、动画、重绘变化、重叠不足或超出 2400 万像素上限时可能无法拼接，原图仍可使用。
- 右击菜单栏图标打开「拍点啥」，可整理贴图、置顶剪贴板图片或短文字、编辑已复制的 PNG/TIFF 图片、打开画板。只有主动点按相应命令才读取剪贴板。复制会写入系统剪贴板，系统或其他软件可能保留内容。
- 选录制 GIF 或 APNG 后框选，开始最长 5 秒的无声录制。长边最大 960 像素，最多 20 帧。点菜单栏中倒计时可取消。APNG 使用 .png 扩展名。截图与动图在内存中处理，仅确认存储才导出。拍摄前请清理敏感内容。
- 按 ⌃⇧3 或选择「开录」，框选后按 Return 开始录制无声 MP4。点击菜单栏停止按钮或再按录屏快捷键结束，文件保存到 `~/Movies/Lefty`。最高 24 帧/秒，按比例限制到长边 1920、短边 1080。点 … 进入 macOS 自带的「截屏」工具，录音与保存位置以系统选项为准。

## 离线听写

- 在快写或工作台点麦克风，或按 **⌃W**。缺少语音包时先打开「离线听写」，也可右击菜单栏图标从「设置」打开。选「国外链接」用 GitHub 和 Hugging Face，选「国内链接」用 GH-Proxy 和 HF Mirror。校验通过后自动导入，失败不自动切换来源。支持在本次下载中暂停和继续，关闭并取消会丢弃未完成的文件。也可导入对应架构的原始 tar.gz 与 GGUF 文件。文件须与应用内清单完全一致。
- 可选 Qwen3-ASR 0.6B Q4、Transcribe 2 Nano Q8 或「双模型」。自动识别语言，双模型优先使用已安装的 Qwen，只有 Nano 可用时使用 Nano。点击模型下载按钮时会一并获取缺失的共享引擎。已有本地包也可以手动导入。
- 安装后点麦克风开始录音，首次需允许麦克风权限。录音条显示计时和音量波形，点停止图标转写，点 × 取消。再点一次结束并转写，时长上限可选 30、60、120 或 300 秒。Esc 取消听写。隐藏输入窗口或切到其他应用会结束录音并继续本机转写。原稿和选区未变时回填原输入框，⌘Z 可撤销。若位置或文字已变，请在结果面板核对后复制。录音不写入文件，不自动写入其他软件。
- 语音设置自动保存，默认目录为 `~/Library/Application Support/Luobi/Voice`。升级会沿用此前设置的 `Lefty Voice` 或 `Zephyr Voice` 目录，已有文件保留在原位置。退出后已安装的语音包保留，可从设置删除。

## English

In 1.3.8, right-click the menu bar icon and open Settings for keyboard shortcuts, appearance and dictation. Quick Note grows downward as you type. Control+4 can take a screenshot during dictation or animation capture. Hiding the editor ends recording and keeps transcription running locally. An unchanged draft receives the text at the original selection. If the draft or selection has changed, review and copy the transcript instead.

On macOS 13 or later, unzip the archive and open `Lefty.app` in Finder. This preview is ad hoc signed and has not been notarized. macOS may prevent it from opening.

**Download from Link (development build)** is available without Pro. Press **Control+Shift+B**, paste one public HTTP(S) link you have permission to download and press Return. Choose **1 Video**, **2 MP3**, **3 Subtitles** or **4 All** to start. Esc goes back from the choices or cancels a transfer. In **More Goodies → Download from Link**, choose the type on the bottom row and click the download arrow. The shortcut is configurable. Existing assignments take priority.

Use **…** in the upper right to set **Video quality** and the destination for both windows. In quick mode it appears after Return. Defaults are **Best available** and Downloads. A height limit excludes videos with unknown heights. Six dots show an active transfer. **Run in Background** hides the window and continues downloading. Reopen it to check the result or cancel the transfer.

Install yt-dlp separately. Audio and video also need FFmpeg and ffprobe. Homebrew users can run `brew install yt-dlp ffmpeg`. Lefty checks `/opt/homebrew/bin` and `/usr/local/bin`. All saves the video, MP3 and available Chinese or English manual subtitles. Choose Subtitles to include auto-captions. Lefty preserves existing files and does not use browser sessions.

Right-click the menu bar icon and choose **What’s New?**. Download a newer Mac package or get another copy of the installed version. Older versions are excluded. If GitHub release information is unavailable, Lefty consults the [website catalog](https://lefty.zuo.dpdns.org/downloads.json) and warns that it may lag behind.

Select **China mirror (GH-Proxy)** or **International (GitHub)** and click the download arrow. GitHub is the default. Lefty verifies the ZIP against the size and SHA-256 from the release listing or website catalog before saving in Downloads. The catalog and mirror reject redirects and never use your GitHub sign-in. GitHub API requests can use an existing GitHub CLI sign-in. Lefty never switches download sources automatically. Use × to cancel. Installation is manual. Save your notes before quitting.

Lefty opens directly in the workspace, including on first use. Click the menu bar icon or reopen Lefty to bring the workspace to the front. Right-click the icon for options.

**My Faves & Hotkeys** opens in a separate window. Switch back to the workspace to keep writing, run tools or rearrange favorites while settings stay open. The focused settings window protects shortcut edits while keeping screen capture available.

Right-click a workspace icon or an entry in **My Faves** or **More Goodies** and choose **Rename** or **Set Shortcut**. Click **Apply** to save. Names are stored separately for each language. Clear a name or choose **Restore Default Name** to reset the current language. Search accepts the original and custom names. Conflicts leave existing bindings in place.

On a cold launch, the grayscale pixel lightning bolt fades in, catches the light and fades out over 1.6 seconds at the center of the display under the pointer. Start typing in the workspace or use a shortcut to skip it. Reduce Motion disables the animation. Switching to another app cancels it and leaves focus there. The same character appears in the app icon, menu bar, workspace, Quick Note, appearance preview and tutorial.

Choose **Tip** at the top right of the workspace. Click **Alipay** or **WeChat Pay**, or use the left and right arrow keys to switch cards. Use **Close**, Esc or ⌘W to return. Tipping is optional. Lefty only displays the bundled images and receives no payment details.

To watch the nine-step Mac tour, right-click the menu bar icon and choose **Animated Tour**, or choose **More Goodies → Animated Tour** in the workspace. Step 3 shows the workspace layout and resizing. Step 5 covers voice downloads and verification. Steps 6–7 show the capture toolbar, macOS recording controls and text recognition. Use ← / → to navigate or open Contents at the bottom left to jump to any lesson. Hover over the title or demo for help. Esc closes the tour. The examples never request permissions, download models or start recording.

Press Control+1 for Quick Note. If the workspace is already visible it stays interactive and movable. You can also right-click the menu bar icon and choose **Jot It Down**. Switching preserves each draft separately. Control+S saves the exact text to Recent Notes and replaces the system clipboard in either editor. Paste with ⌘V in the destination. The workspace keeps its draft. Quick Note clears and hides. A blank draft stays open without a warning or clipboard change. Each note can contain up to 32,767 UTF-16 units. Other apps may keep clipboard contents after you quit. Esc hides unfinished text. Press Control+2 for recent notes, then scroll or use ↑ and ↓. Use Page Up and Page Down to move by one page, or Home and End for the first and last notes. Click a note or press Return to copy it. Paste it yourself.

### Desktop pet (free)

Press Control + Space to show the pet on the display under the pointer. Each press changes both its skin and its action, drawing from 50 skins and 63 actions from Android 1.2. The pet idles where the action ends and lets clicks pass through. Right-click the menu bar icon for **Hide Desktop Pet** or **Shuffle Pet**. If an input source uses Control + Space, use the menu or reassign the conflicting shortcut in System Settings, then reopen Lefty.

### My Faves & Hotkeys (free)

**Back to Basics** in **More Goodies** restores the default appearance, window size and position, pin state, favorites, menu order and icon positions for enabled tools. It preserves disabled tools, your language, draft, custom names and shortcuts, including cleared bindings. It does not install components or register hotkeys. Upgrades retain customized layouts and update the previous untouched defaults.

Choose **Type for Me** in the bottom row. In **More Goodies**, the same tool is called **Go for It**. Both names work in search. Select an editable text field in another app and press Control+5 or click ✓ to confirm. Set the temporary confirmation key separately in Hotkeys.

Hover over a tool to see its name and current shortcut. The star and ⌘ icons open **My Faves & Hotkeys**. Search **My Faves** by new or old names in either language, such as **Talk to Type** or **Offline dictation**. Edit bindings under **Hotkeys**. Click **Apply** after changing, clearing or resetting keys to refresh the workspace and Quick Note immediately. Capture letters work only in the relevant capture view. A ⚠︎ marks a shortcut that could not be registered. You can still click the action.

The default header shows Lefty, Talk to Type, Pin It and Jot It Down. Click Lefty to show the desktop pet and shuffle its appearance. The bottom row contains Snap It, Type for Me, Download from Link, My Faves and Hotkeys. Find Make It Mine under More Goodies. Click the filled pin to unpin the window. Hold an icon for about half a second, then drag it onto another icon in the same group. The header and favorites keep their own order. Release to save or press Esc to cancel. On custom outlines, hold and drag a button to place it.

Shift-click selects a range. Command-click or Control-click toggles a tool. A plain click clears the selection. Drag a selected group to More Goodies, reorder it in the menu or drag it back to the workspace to add it to favorites.

Icons placed in the outer shape do not repeat in the toolbar. Only the remaining icons affect toolbar sizing. When all fit outside, the toolbar collapses.

The workspace widens and wraps favorite icons as needed. It grows with longer drafts and shrinks after edits. Text scrolls and extra icons move into the overflow menu when space runs out. Drag the double arrow at the lower right of the writing area to set a size for this session. Rounded windows resize on each axis. Other outlines keep their proportions. Tool panels can temporarily expand the workspace. Double-click the arrow or relaunch to restore automatic sizing.

In Make It Mine, choose Light, Dark or Ivory and preview the theme before applying it. Pull the dots on a hand-drawn outline to adjust its shape. After applying, favorites fill available space around the editor. Option-drag a button to reposition it, or Option-double-click it to reset. Choose Reset Positions or turn off Fit buttons to custom shapes and apply to return to automatic placement or the regular toolbar. Reduce Motion disables spring feedback. Hover over an icon for its name.

Open **My Faves & Hotkeys** from the star or ⌘ icon in the bottom row or by right-clicking the menu bar icon. Check your favorites, select a name to move it up or down, then click Apply. Extra tools appear in the overflow menu. Quick Note and Recent Notes actions stay in their own windows. Selecting one adds its parent. Removing the parent also removes those selections.

- Each tool can have one shortcut or none. Select a tool and choose its modifiers and key under **Hotkeys** to replace the existing shortcut. Click **Clear shortcut** or choose **—** to unbind it. Click **Apply** to save. If an older configuration assigned multiple shortcuts to a tool, only its first shortcut is retained. Choose Ctrl, Option or Cmd with a letter, number or F1–F20. Shift is optional. Global keys use US key positions. Other shortcuts work only in the indicated windows. Keyboard navigation, standard editing and gestures keep their normal behavior. Click the icon at the left of Quick Note to save and copy without a shortcut. Simulate Typing still requires destination verification and confirmation.
- Uncheck an item and apply to unpin it. To disable all unchecked features, click **Remove Unused** and confirm. This applies the current selection, removes the corresponding menu entries and releases disabled shortcuts. Click Cancel to keep the active configuration. Save any important capture or editing preview first. Basic editing, window controls, the menu bar route to the workspace, settings, recovery and quit remain available.
- Select a removed tool and click **Reinstall Tool** to restore it offline. Check several items and apply, or choose **Restore All Tools** to reactivate everything while keeping your shortcuts. **Restore Defaults** resets favorites and bindings after you apply. Lefty keeps previous bindings if new shortcut registration fails. Check for macOS desktop shortcut conflicts.
- Bundled tools are part of the signed app. Removing them reduces controls and active shortcuts while preserving the app bundle, session drafts and speech files. For disk space, open **Speech Files** here, select an installed file, choose **Delete** and confirm. Use **Download & Verify** or **Import File** to reinstall a model, even if dictation was removed.

All features are free for personal, noncommercial use. The latest 50 notes stay in memory until you clear the list or quit. The separate workspace draft is lost when you quit.

Press Control+R and select English to change the interface. You can draw an outline or import a sketch. Control+3 opens the workspace. In Quick Note, press Control+Q for the workspace. Type with the system keyboard or IME. In either editor, use Control+E for revision, Control+F to begin the typing confirmation process and Control+4 for local OCR. Esc closes revision. The two drafts stay separate. Standard editing commands still use Command. Simulated typing requires Accessibility permission and an editable non-password field.

Press Control+W in either editor to set up offline dictation. Choose Qwen3-ASR 0.6B Q4, Transcribe 2 Nano Q8 or **Dual models**. Lefty keeps any previously configured speech folder. Choose **Download model** for a single verified model or **Download & Verify** for the selected models and local engine. Choose **Import File** for an existing local pack. Older Transcribe 2 selections switch to Nano Q8 without deleting files. Use Control+W to start and stop recording. Allow microphone access when prompted. The recording strip shows elapsed time and a live waveform. Stop transcribes the audio, and × cancels it. Choose 30, 60, 120 or 300 seconds. Language detection is automatic. With Dual models, Qwen is preferred when available. Select China mirror or Original source. Lefty installs verified files automatically. Press Esc to cancel or Command+Z to undo an insertion. With Control+4 you can also pin or copy the image before text recognition finishes. Double-click a pin to shrink or restore it. Shift+Command+C copies and closes it on success.

### Capture & Record

Click **Snap It** or press **Control+4**, then release Control. Use the bottom-right controls to choose a capture mode, or open Tools for GIF, APNG, clipboard, pin and whiteboard actions. Before selecting, use A for an area, W for a window, F for a display, D to toggle a three-second delay, S or L for a scrolling capture, or R to select a region for recording. For a scrolling capture, select the first area, then scroll down within three seconds and keep some overlap.

After drawing an area, drag inside to move it, drag any edge or corner to resize it, or drag outside to redraw. Press Return or double-click inside to capture.

In the focused capture results, C or Return copies the image, P pins it, E opens annotation, O focuses text search, S saves a PNG, T reads a table, Q shows QR text only and L extends the captured area. Command or Control with C, T or S also copies, pins or saves the image. Disabled tools stay inactive. Letter shortcuts stop when you focus a text field or leave capture. In an editor, Control+S saves and copies text.

- After Control+4, drag a region, Option-click a window’s visible bounds on the current display, or Command-click the whole display. Hold Shift when releasing the mouse for a three-second delay. Esc or right-click cancels selection. Vision reads text and QR codes locally. QR results are plain text.
- Choose **Edit → Mark It Up**. Add shapes, arrows, steps or text, highlight, crop or sample the current image. The palette includes nine colors and seven grays. Use **Redact** for private details, as blur and mosaic can expose information. ⌘Z undoes and ⇧⌘Z redoes. Copy or save a flattened PNG. **Apply & OCR** replaces the capture and reads it again. **Stitch** appends a copied PNG or TIFF below or to the right and reads the result. Cancel keeps the original. The Edit menu also splits the image into two pins.
- For scrolling captures, exclude fixed bars. Choose **Edit → The Long Shot** and scroll once, leaving about one third of the original visible. The same screen area is captured after three seconds. Stay on that page. Repeat as needed. Lefty checks every overlapping pixel and ignores competing matches made of blank margins alone. Ambiguous or changed overlaps and results over 24 megapixels leave the previous image intact.
- Select just the table and choose **Edit → Grab the Table**. Local Vision must detect one text box per single-line cell, with at least two aligned rows and columns and no missing cells. The first row becomes the header. Review the plain text before choosing **Insert Markdown table** or **Grab All Text**. Ambiguous layouts preserve your previous results. Choose **Edit → Back to Text** to run ordinary OCR again.
- Right-click the menu bar icon and choose **Screen Grabs** to arrange pins, pin copied text or images, edit a clipboard image or open the whiteboard. Clipboard access is manual. Other apps may retain copied data. ⌘C copies a pin.
- Choose GIF or APNG, then select an area to record a silent loop of up to five seconds, 20 frames and 960 pixels on the longer side. Click the timer in the menu bar to cancel. APNG uses the .png extension. Images and loops remain in memory until you explicitly export them. For silent MP4, select a region in **Roll Camera** and press Return. Stop with the menu bar control or the same shortcut. Look in `~/Movies/Lefty`. Choose … to open the separate macOS Screenshot controls for other options.

## 构建与本地数据

更新镜像复测需检查 GET 的真实响应。2026-12-17 对已公开的 Mac v1.3.2 附件禁用自动重定向，只读取响应头。CNB 的 HEAD 返回 200，GET 却返回 302 指向此前告警的 `asset.cnb.cool`。项目已有的 `gh-proxy.com` 镜像直接返回 200，声明长度 3,168,574 字节，和官网目录一致。本次未下载完整文件，响应头不能验证文件内容。复测时核对最终主机、字节数与 GitHub SHA-256，勿记录签名 URL 或关闭防护。

选区录屏使用 macOS 的 [ScreenCaptureKit](https://developer.apple.com/documentation/screencapturekit/scstream) 与 [AVAssetWriter](https://developer.apple.com/documentation/avfoundation/avassetwriter)，参考 [ScreenCaptureKit Recording 示例](https://github.com/nonstrict-hq/ScreenCaptureKit-Recording-example)的分帧写入方式。录制在本机完成，无需外部编码器。

打包使用 `assets/Lefty-pet-mac.bin`，即安卓小左 1.2 导出数据经配套的 `Palette.java` 无损合并后的调色表版本。该版本的 LEFTYP01 文件共享一套 64 段轨迹（含待机），每个颜色索引对应 50 款皮肤的 ARGB 值。不要直接换用未合并的原始文件。脚本复制为 `Resources/Lefty-pet.bin`，解压后用 `cmp` 核对。播放器复用本项目 LaunchMark 的 AppKit 透明浮窗和 Core Animation 最近邻渲染方式，热键沿用 Carbon。首次唤出才在后台读取本地资源，无需新增框架、网络或键盘监听。

个人非商业用途可免费使用全部功能。退出前请保存重要文字。草稿不写入磁盘。外观和快捷键偏好保存在本机。当前为独立草稿工具，使用系统输入法。

快写复用 AppKit 的 [NSVisualEffectView](https://developer.apple.com/documentation/appkit/nsvisualeffectview) 和 NSPanel。调研了 [FloatingFilter](https://github.com/CleanCocoa/FloatingFilter) 的面板交互，原生控件可直接满足语言、键盘和系统透明度偏好，无需打包第三方显示框架。快写面板在首次打开快写或最近记录时加载。

工作台为无边框面板。参考 [NSWindowStyles](https://github.com/lukakerr/NSWindowStyles) 的原生工具栏示例（Apache-2.0），标准标题栏难以兼顾手绘轮廓和底部换行图标，因此沿用现有按钮和 AppKit [局部拖动事件](https://developer.apple.com/documentation/appkit/nsresponder/mousedragged(with:))。排序仅在本机保存命令顺序和轮廓位置，截图框调整只保留当前选择的坐标，不增加外部依赖或全局鼠标监听。

「赏你了」复用项目的 StudioButton 和 AppKit 原生 NSPanel、NSSegmentedControl、NSImageView。打包时从 src/Luobi/Tips 复制支付宝和微信收款图，按需加载，等比显示，不引入支付 SDK 或网络请求。

截图功能参考 [Snow Shot](https://github.com/mg-chao/snow-shot) 的交互。Mac 端延续 AppKit 和 ScreenCaptureKit，使用 [Vision](https://developer.apple.com/documentation/vision/vndetectbarcodesrequest) 识别二维码，Core Image 生成效果，[Image I/O](https://developer.apple.com/documentation/imageio/cgimagedestination) 编码动图，[系统截屏工具](https://support.apple.com/en-us/102618) 处理视频。沿用 macOS 13 目标，未复制 Snow Shot 的源码或资源，未增添 Qt、Rust 或其他运行时。

快捷键参考 [KeyboardShortcuts](https://github.com/sindresorhus/KeyboardShortcuts) 和 [HotKey](https://github.com/soffes/HotKey) 的原生快捷键机制，二者均为 MIT 许可。截图交互参考 [PixPin 快速上手](https://pixpin.cn/docs/getting-started/quick-start) 的分阶段操作。沿用项目已有的 Carbon 注册和 AppKit 控件，可复用注册失败回滚及旧版设置迁移，无新增库、网络依赖或全局键盘监听。

源码仓库根目录执行 `bash scripts/package-mac.sh` 可构建通用应用，需 Xcode 命令行工具。脚本校验两个架构和签名并解压运行自测。应用包的 Resources 内含 voice.json 和 Voice.md 语音组件说明。
