# 左助 · Lefty 0.3

Windows 11 x64 原生版。解压后双击 Lefty.exe。完整版在 Lefty.exe 旁有 Translation 文件夹。轻量包可以单独运行，需要翻译时再把配套翻译包解压到同一位置。中文软件名为左助，桌面角色叫小左。

如果旧版正在运行，请先保存草稿，再从旧版托盘菜单退出。同为 0.3 的不同构建会唤回已运行的实例，请整包解压到独立目录，勿混用旧版 EXE、桌宠资源和翻译插件。0.3 与 0.2 互不接管，旧版占用快捷键时，新版仍可通过窗口按钮操作。0.2 退出后新版会自动重试注册快捷键。

Save your drafts and exit the running 0.3 instance from the tray before switching builds. Extract each build into its own folder. Keep the executable, pet data and translation plug-in together.

**升级时保留托盘位置**。将新包解压到空目录。保存草稿并退出旧版，先将旧目录改名备份，再将整个新目录移到原位置并沿用原名，确保 `Lefty.exe` 的完整路径不变。不要把两版文件混在一起。若换过路径或切换了轻量版和完整版，可从任务栏的「显示隐藏的图标」中将左助拖到时钟旁一次。再次启动同一程序也会唤回工作台并尝试恢复托盘图标。

To keep the tray position, extract into an empty folder. Save drafts, quit, rename the old folder as a backup, then move the new folder into its place with the same name. If you change paths, drag Lefty from the hidden icons to the clock once. Reopening Lefty also retries tray registration.

## 工作台与快写

右击时钟旁的左助图标，会显示按文字和快捷键宽度排版的单列菜单。屏幕高度不足且宽度允许时分两列显示。快写使用不透明背景，换行时优先向下扩展。

- Ctrl+1「说写就写」，Ctrl+2「最近」，Ctrl+3「闪现」。快写与工作台各有一份草稿。Esc 收起保留草稿。Ctrl+S「保存」将原文复制到剪贴板并保存到最近，工作台保留原稿，快写清空收起。最近列表单击或回车复制，最多保留 50 条，每条最多 32767 个 UTF-16 单元。退出清除内存草稿和记录。
- Léfty 旁为「找个东西」「皮肤」「钉住」「啥意思」「不让粘贴？」。右侧固定「赏你了」「还有呢」和收起。按住工具可换栏或拖到「…」收纳。也可从菜单拖回。右击标志恢复图标布局。
- Ctrl+R「皮肤」选择语言和明亮、暗黑、米白主题。Ctrl+T「钉住」。Ctrl+Shift+R「打回原形」恢复外观。Ctrl+Shift+1 打开动画教程。
- Ctrl+B「好喜欢」和 Ctrl+Shift+Q「一键搞定」在同一窗口。可搜功能名、旧名或快捷键。点组合键替换，点 × 清除。点星标分组，长按约半秒多选并拖动排序。移除不常用只停用功能和对应按键，不删除组件、草稿或设置。选择「恢复全部功能」可恢复。
- 拖动工作台四角沿 45° 对角线调整大小，拖动单边只调宽或高。双击边角恢复自动大小。「最近」中按 Ctrl+D 可复制所选记录。
- Ctrl+G「找个东西」查找文件。按空格分词，Enter 只定位，不自动打开。工作台或快写在前台时，Ctrl+Shift+F「搜它」直接用默认浏览器打开必应搜索。优先发送选中文字，未选中时发送当前草稿，限 1–1000 字。
- Ctrl+Shift+D「不让粘贴？」或点击「真敲了啊」开始等待。30 秒内点选允许自动输入的标准 Windows Edit 文本框，核对目标后按 Ctrl+F 确认。Ctrl+3 可中断。密码、只读或目标变化时不继续写入，不代按回车，不撤销已输入部分。

## 截图、长截图与区域录屏

在设置、文件搜索、听写、下载或录屏期间，Ctrl+4 可单独截图，关闭截图不会结束原任务。独立截图支持标注、复制、保存、贴图和取词。此时取词结果可复制，避免误写入其他窗口。录屏时会排除选区遮罩，保存对话框或贴图仍可能出现在录制区域。正在录入快捷键时，设置页优先接收按键。请先结束当前选区或长截图，再开始下一次框选。

- Ctrl+4「截个der」，Ctrl+Shift+B「拍点啥」。单击窗口或拖选正文。在普通截图框选前，B 可显示或隐藏原窗口并重新定格。H 或 F1 开关工具栏。框选后拖动边角调整，按退格重选。T 写字，M 马赛克，敏感内容请用实色遮挡。Ctrl+Z / Ctrl+Y 撤销和重做。
- C「抄张图」，P「贴这儿」，O「薅文字」，X「全抄走」。取词时涂抹选中文字块，核对后再复制或插入。Ctrl+S 选择 PNG 保存位置。贴图最多 5 张，开启鼠标穿透后可从托盘恢复。
- Ctrl+Shift+4「一截到底」。也可以在普通截图未标注时按 S。框选正文，等实时首帧出现后在原页面向下滚动，尽量保留三分之一重叠。侧边可点自动滚动，必须保持当前目标窗口在前台，焦点改变或匹配失败将停止。部分应用不接收自动滚轮，请手动滚动。没有空间放预览时使用 Enter 完成、Esc 取消。
- 点「完成」、双击预览或按 Enter 收尾。若提示末屏未接入，可滚回已有部分的末段，或再次完成保留已拼部分。也可重选。滚轮看细节、空格切换整图。保存和复制包含完整长图。动画、密集重复内容或大幅跳页时请检查接缝。
- Ctrl+Shift+3「开录」。拖选区域后可以移动或拖动八个手柄调整。核对坐标和尺寸，按需选择高级设置，点「开始录制」。倒数三秒后只采集锁定区域。可以暂停、继续、停止并保存或取消。视频在系统视频目录下的 Lefty 文件夹。MP4 为 24 fps，默认无声，可选系统声音和麦克风。GIF、APNG、WebP 为无声动图，12 fps。MP4 奇数边长只用选区内的末行末列补齐。

## 语音、翻译和角色

- Ctrl+W「听我说」录音，再按转写，Esc 取消。隐藏工作台或快写会结束录音并继续转写。切换页面或短暂失焦后，文本仍填回发起听写的原草稿，可撤销。原文、选区变化或结果超出容量时，请在结果框中核对后复制。
- Ctrl+Shift+W「语音设置」选择麦克风、模型、语言和时长。只读复用既有默认目录中校验通过的文件。可以导入原始引擎 ZIP 和模型 GGUF，或经确认后下载。音频由本机进程识别。见 [Voice.md](licenses/Voice.md)。
- Ctrl+Q「啥意思」开关翻译。停笔约 450 ms 更新预览，切换方向或复制译文不改草稿。配套模型按需加载，空闲约 30 秒释放。
- Ctrl+Shift+A「小左」显示人物或打开人物菜单。Ctrl+空格「来个活」同时随机切换像素皮肤和动作，两项都不会连续重复。右击小左可从「像素皮肤」和「像素动作」中单选，点「小左」恢复经典形象。动作结束保留皮肤，本次运行有效。减少动画时显示静态姿态。导入头像可选择仅本次使用或保存裁切后的副本。
- 轻量版和完整版都需要保留程序旁的 Lefty-pet.lzms，内含小左 Android 1.2 的 50 套皮肤、13 个日常动作和 50 个主题动作，全部离线运行。文件缺失时快捷键退回经典动作。
- Ctrl+Shift+5「有新活吗」手动检查 GitHub 正式版。只接受匹配本原生渠道且具有 SHA-256 的附件，不自动安装。

## 「滚」卸载软件

Ctrl+Shift+G 打开列表。核对软件名称、版本、安装位置和方式，确认后才执行。已核实的 MSI 通过系统 Windows Installer 卸载。符合要求的 voidtools Everything 1.4 安装版通过签名主程序的卸载接口处理，无需打开语言向导。可能需要系统管理员授权。其他有交互要求的程序会先明确询问是否打开厂商向导。

确认卸载成功并且安装记录持续消失后，左助才复扫相关目录与注册表。清理项默认不勾选。逐项确认后永久删除，不进回收站。请先保存重要数据。权限不足、共享或内容已变更的项目会保留。文件夹操作可能部分完成，不保证所有软件零残留。参见 [来源及许可](licenses/BCU.md)。

## English

The tray menu fits its labels and shortcuts in one column when space allows. Ctrl+4 also works during dictation, downloads, recording and settings dialogs. Shortcut assignment takes priority while you are binding keys. A separate capture can copy, pin, annotate or save an image without taking over the running task. Its text goes to a review panel. The recorder excludes the selection overlay, but additional dialogs and pinned images may still appear in the recording.

Dictation returns to the original draft after a page or focus change. Hiding the window finishes recording and keeps the transcript. Esc cancels dictation. If the text or selection has changed, review the result and copy it manually.

Run Lefty.exe on Windows 11 x64. Ctrl+R opens Make It Mine for language and theme. Use Ctrl+1 for Jot It Down, Ctrl+2 for Memory Lane, and Ctrl+3 for Peekaboo. Ctrl+S saves and copies. Exit clears drafts and recent notes. Ctrl+B opens My Faves and Ctrl+Shift+Q opens Hotkeys. Ctrl+Space shuffles both outfit and action without immediate repeats. Right-click Lefty for Pixel outfits and Pixel actions, or select Lefty to restore the classic look. The outfit lasts for this session. Keep Lefty-pet.lzms beside the app for all 50 outfits and 63 actions.

Ctrl+4 selects a region. Press S before markup or Ctrl+Shift+4 to start The Long Shot. Scroll in the original document and keep some overlap. Enter finishes and Esc cancels. Ctrl+Shift+3 opens Roll Camera. Drag, resize and confirm the region before recording. Ctrl+W toggles dictation, Ctrl+Q toggles offline translation. Ctrl+Shift+G opens Good Riddance. Review the selected application and its removal method before proceeding. Optional cleanup of selected folders and registry keys is permanent.
