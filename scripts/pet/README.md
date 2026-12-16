# 小左 1.2 像素资源

来源为用户提供的 Lefty-1.2-source.zip，SHA256 为 B3A1F48E7489949E59F83B531A48641E3431AC605644696A49D1634EB34AC1F4。复用其中的 Motion、Sprite、Effects、Wardrobe 和本地化资源，不引入服务端、账户或支付逻辑。桌面版使用现有分层窗口、全局快捷键和 Windows 自带的 Cabinet 压缩接口，无需额外运行库。

在仓库根目录运行，需 JDK 17、Python 3.10+ 和 Windows 11。将原始压缩包放在 artifacts 下，保持原名。

```powershell
New-Item -ItemType Directory -Force artifacts/android12
tar -xf artifacts/Lefty-1.2-source.zip -C artifacts/android12 Lefty/app/src/main/java Lefty/app/src/main/res
$main='artifacts/android12/Lefty/app/src/main'
$src="$main/java/com/lefty/pet"
javac -encoding UTF-8 -d artifacts/android12 scripts/pet/PetExport.java "$src/Motion.java" "$src/Sprite.java" "$src/Effects.java" "$src/Wardrobe.java"
java -Xmx1g -cp artifacts/android12 com.lefty.pet.PetExport assets/Lefty-pet.bin
java scripts/pet/Palette.java assets/Lefty-pet.bin artifacts/android12/palette.bin
python scripts/pet/pack.py
python scripts/pet/labels.py $main
./native/ui/tests/check.ps1 -Render
./native/build.ps1 -Test
./native/package.ps1 -Existing -Translation
```

仅 Lefty-pet.lzms 随 Windows 版本分发。Lefty-pet.bin 是未压缩的本地比较基准，保留时测试应显示 Android comparison=1。动作按每秒 20 帧采样，待机按每秒 8 帧采样。导出 50 套皮肤各 64 段，包含待机、13 个日常动作与 50 个主题动作。拖拽和落地属于交互过渡，不参加随机抽取。

逐皮肤压缩产生约 27.6 MB 数据。上一版 LEFTYZ02 复用了相同的颜色组和像素行，压缩为 959,686 字节，选择像素形象后解压到 12,911,384 字节。现版 LEFTYZ03 将 40 像素行分成十组，用 16 位索引复用四像素组合。50 套皮肤实际使用 211 种 ARGB 值，用单字节索引选择。相同素材压缩为 826,950 字节，解压为 2,912,338 字节，直接从这块内存取帧。新增素材如超过 65,536 种四像素组合、65,536 组皮肤颜色或 256 种 ARGB 值，打包脚本将报错，应重新评估格式。

首次选择像素形象时解压，切回经典或隐藏后释放。重新显示时加载原皮肤，资源丢失时回退到经典形象。新版程序兼容旧资源，旧版程序无法读取新资源，请成套保留 EXE 和资源。屏幕移动仍按工作区调整方向、距离和返程。计算路径时只读位移，绘制时复用重复扫描行。若上一帧已经成功显示且像素无变化，保留窗口移动，跳过重复位图提交。尺寸和 DPI 变化时重新绘制。

## 无窗口复测

在已加载 Visual Studio x64 编译环境的 PowerShell 中，从仓库根目录运行。下面的命令只在 artifacts/perf-pet 编译测试程序。逐帧核验需要上述原始 bin 文件。

```powershell
New-Item -ItemType Directory -Force artifacts/perf-pet | Out-Null
foreach ($name in 'pet','pet_checks') {
    cl /nologo /O2 /Gy /Gw /MT /std:c++20 /EHsc /utf-8 /W4 /WX /permissive- /DUNICODE /D_UNICODE /DNOMINMAX /DWIN32_LEAN_AND_MEAN /DNDEBUG /Inative\ui "/Foartifacts\perf-pet\$name.obj" "/Feartifacts\perf-pet\$name.exe" "native\ui\tests\$name.cpp"
    if ($LASTEXITCODE) { throw "compile $name" }
}
.\artifacts\perf-pet\pet_checks.exe
if ($LASTEXITCODE) { throw 'invalid resource or scale check' }
.\artifacts\perf-pet\pet.exe --verify assets/Lefty-pet.lzms
if ($LASTEXITCODE) { throw 'Android comparison' }
.\artifacts\perf-pet\pet.exe --measure assets/Lefty-pet.lzms
if ($LASTEXITCODE) { throw 'decode benchmark' }
```

`--verify` 对照 Android 原始导出，核查 3,200 段的时长、259,700 帧的坐标和所有像素。若更改资源格式，另对保留的旧版 lzms 执行同一检查。`pet_checks` 拒绝损坏的索引或偏移，并在 11 档宽度比对缩放结果和两端哨兵。计时只覆盖内存绘制，不含窗口合成。

`--measure` 不加载原始导出。loadMs 从读取资源前到取得第一帧，private 和 peakWS 为此时测试进程的私有字节和峰值工作集，loopMs 为遍历所有帧的耗时。digest 只做采样一致性检查，不能替代逐像素核验。比较时各用对应头文件编译同一测试，先预热，再交错执行新旧进程，保留失败。此数据不代表整程序启动、应用常驻或实际桌面帧率。
