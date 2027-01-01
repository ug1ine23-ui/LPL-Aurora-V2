# MANTELLO 1.0.15 分屏候选版

适用于 IPI 极光 65 V2（AURORA65-V2）的第三方键盘驱动。Windows x64 · .NET Framework 4.8 · 未签名。

**[推荐下载 1.0.15 分屏版 Windows x64 运行包](https://raw.githubusercontent.com/ug1ine23-ui/LPL-Aurora-V2/main/MANTELLO-Windows-x64-1.0.15-Split.zip)** · [完整源码](https://raw.githubusercontent.com/ug1ine23-ui/LPL-Aurora-V2/main/MANTELLO-1.0.15-Split-Source.zip) · [独立 EXE](https://raw.githubusercontent.com/ug1ine23-ui/LPL-Aurora-V2/main/MANTELLO-1.0.15-Split.exe) · [SHA256 校验值](SHA256-1.0.15.txt) · [使用说明](使用说明.txt)

首次选择页采用黑白分屏。左侧是墨霜，右侧是银翼。悬停只放大预览，移出后恢复对半显示。单击确认，或用 Tab 和方向键选择后按 Enter。外观不决定设备兼容性。

**银翼银河600七模式变体已通过模拟绑定和控制测试，尚未在银河600实体键盘上验证。** 1.0.15 继续针对 1CA6:1A11、协议 1.3.0.0、固件 0.2.0.0 和已知三区规格，核对接口、五个空格灯位和 67 键坐标。通过后可自动绑定，进入配置界面。墨霜 1A14 继续使用原有连接流程。

## 首次使用

1. 先备份方案，从托盘退出旧版并关闭其他键盘控制程序。只接目标键盘，将运行包解压到新文件夹，打开 MANTELLO.exe。
2. 首次使用银翼时选择银翼外观，等待程序自动核验。若曾解绑或绑定其他规格，点「识别我的键盘并绑定」，选中目标后点「只读检查并绑定」。
3. 连接后可手动开启实时同步，使用主键区、灯条、点阵及音乐灯效，或读取和调整按键设置。拔插后会重新核验，需手动恢复同步。
4. 未知灯效预设单独禁止写回，实时灯效独立发送。若停止同步后原灯效未恢复，请用键盘快捷键切换。若连接失败，可在重试或拔插前点「复制诊断」，无需发送序列号或原始报文。

模拟设备已验证自动绑定、三区实时发包、灯光和按键参数回读、重连及异常规格拦截。实际灯效和硬件写入结果仍待实机确认。

## 历史下载与旧版截图

**[下载 1.0.14 Windows x64 运行包](https://raw.githubusercontent.com/ug1ine23-ui/LPL-Aurora-V2/main/MANTELLO-Windows-x64-1.0.14.zip)** · [完整源码](https://raw.githubusercontent.com/ug1ine23-ui/LPL-Aurora-V2/main/MANTELLO-1.0.14-Source.zip) · [独立 EXE](https://raw.githubusercontent.com/ug1ine23-ui/LPL-Aurora-V2/main/MANTELLO-1.0.14.exe) · [SHA256 校验值](SHA256-1.0.14.txt) · [使用说明](使用说明.txt)

**[下载 1.0.12 Windows x64 运行包](https://raw.githubusercontent.com/ug1ine23-ui/LPL-Aurora-V2/main/MANTELLO-Windows-x64-1.0.12.zip)** · [完整源码](https://raw.githubusercontent.com/ug1ine23-ui/LPL-Aurora-V2/main/MANTELLO-1.0.12-Source.zip) · [独立 EXE](https://raw.githubusercontent.com/ug1ine23-ui/LPL-Aurora-V2/main/MANTELLO-1.0.12.exe) · [SHA256 校验值](SHA256-1.0.12.txt) · [使用说明](使用说明.txt)

**[下载 MANTELLO 1.0.11 Windows x64](https://github.com/ug1ine23-ui/LPL-Aurora-V2/raw/refs/heads/main/MANTELLO-Windows-x64-1.0.11.zip)** · [源码包](https://github.com/ug1ine23-ui/LPL-Aurora-V2/raw/refs/heads/main/MANTELLO-1.0.11-Source.zip) · [旧版 1.0.10](https://github.com/ug1ine23-ui/LPL-Aurora-V2/raw/refs/heads/main/MANTELLO-Windows-x64-1.0.10.zip)

[1.0.11 校验值](SHA256-1.0.11.txt) · [手机长图](docs/MANTELLO-1.0.10-Mobile.jpg) · [浅色](docs/day.png) · [深色](docs/night.png) · [兼容检查](docs/compatibility.png) · [独立只读检查](testing/usb-1.0.8/)

![选择键盘](docs/start.png)

首次打开时，左侧「墨霜」默认深色，右侧「银翼」默认浅色。按实物外观选择，程序随后按 USB 设备信息检查连接。外观名称不用于判断硬件型号或授权。已启用的后台登录行为保持不变。
点击顶部键盘缩略图可重新选择。点击太阳或月亮单独切换界面明暗，保留当前设备、灯色和设置。下次启动沿用已保存的选择，不重复弹窗。关闭系统动画时直接切换。

## 银白外观

在「键盘总览」的「键盘外观」选择「银白侧刻」，或在 3D 试灯上方点「切换银白」。仅切换模型，保留灯色。外观选择不代表设备识别结果。
本版已内置识别和兼容检查。

## 键盘连不上时

这版适配 IPI 极光 65 V2。Windows 能用某把键盘打字，并不能证明它有本软件所需的灯光控制接口。请先核对底标型号。

1. 从系统托盘退出旧版 MANTELLO，关闭厂商网页驱动及其他键盘控制程序。用数据线将键盘直接接到电脑。
2. 将运行包解压到单独文件夹，双击 MANTELLO.exe。确认窗口标题为 1.0.15。两版共用本地配置，测试时无需开启自启或同步。
3. 若仍然失败，点弹窗或「设备与连接」里的「复制诊断」，附上键盘型号、连接方式和官方驱动能否识别即可。请勿附上序列号和完整通信记录。软件不会自动上传诊断。

| 结果 | 提示 |
| --- | --- |
| MULTIPLE | 存在多个匹配控制接口。只保留目标键盘后再重新连接。 |
| MISSING / MODEL | 没找到目标 USB 标识。MODEL 表示扫描中还看到了同厂商的其他产品，无法凭此判定具体型号。 |
| INTERFACE / SCAN | 系统控制接口尚未就绪，或设备列表读取不完整。插好后等待系统识别，再重试。 |
| ACCESS / BUSY | 分别为系统拒绝访问、共享冲突。退出其他控制程序后再试，保留 Windows 错误码。 |
| CAPS / IDENTITY / REPORT | 接口规格、设备身份或应答格式不符。请附上已知固件版本，勿强行写入或刷机。 |
| TIMEOUT / SEND / REPLY | 键盘通信超时或应答不匹配。换用电脑直连的数据线并重试。 |
| REMOVED / LOST | 连接期间设备移除或使用中断开。接好后按提示重新连接。 |

前台短暂故障最多追加两次连接尝试。弹窗提示自动识别时，可直接插入适配键盘。点击「稍后再说」会停止本轮插入检测。开机自启与同步沿用已有的后台等待策略。

## 试灯与选键

进入「3D 试灯」即可拖动整把键盘。单击键帽只加白框，滚轮缩放，点「恢复视角」回到正面。试灯时再次单击同一个键可取消选中。轻微移动保留点击，超过 9 个逻辑像素开始旋转。测试按键时仍保留单独的红绿状态色。

试灯从首帧开始使用同一套三维模型。音乐联动、调整颜色等页面的紧凑预览使用同源正面图，首次拖动时按需创建网格。灯光和键帽纹理共用，侧面和外壳按实拍近似。设备识别方式已更新，灯效指令和配置格式延续上一版。

## 按键手感

打开「按键设置」后先选手感，再看模型上的白框。点单个键帽可以切回单键。调整颜色页和 3D 预览也用白框标识选区，保留灯光方案和按键原色。

| 手感 | 默认范围 | 首次触发 | 后续触发 |
| --- | --- | --- | --- |
| 日常 | 保留当前所选按键 | 1.5 mm | 标准触发 |
| 打字 | A–Z 共 26 键 | 2.0 mm | 标准触发 |
| FPS | W、A、S、D | 0.7 mm | 快速触发 RT，再按和抬起各 0.5 mm |

这些是编辑起点。可在「应用范围」里改选单个按键、WASD、字母区或方向键。FPS 仅调整触发，不会启用 SOCD 或其他高级绑定。日常不等于恢复出厂设置。

应用预设和分组调整都要求逐键验证映射、行程上限与有效范围。未读到必要数据时不能应用。点击「应用并回读」并确认后才写按键配置。手感与配色分开保存。灯光同步开启时点「停止同步并读取」会恢复实时输出前的灯效。

设置思路参考 [Wooting 的 CS2 建议](https://wooting.io/post/wooting-cs2-guide-in-game-benefits-rapid-trigger-settings-and-pro-profiles) 和 [SteelSeries 的触发点说明](https://steelseries.com/en-ie/blog/how-to-customize-actuation-apex-pro-keyboard-855)。建议值由本工具选定，未在 IPI 上实测。

## 构建与验证

在解压后的源码目录用 Windows PowerShell 或 PowerShell 7 运行以下命令。需要 .NET Framework 4.8 自带的 C# 编译器和 WPF 库。

    .\Build.ps1
    .\tools\BuildIdentify.ps1
    .\qa\Run.ps1 -Intervals 4
    .\qa\CheckControls.ps1

Build.ps1 构建单个 MANTELLO.exe 并执行 --self-test。qa/Run.ps1 启动离屏检查程序，验证隐藏和恢复。使用 -Version both -OldExe 加上本机可信的 MANTELLO 1.0.9 可执行文件完整路径可以对照测试。

    $exe = (Resolve-Path .\MANTELLO.exe).Path
    foreach ($test in '--ui-test','--close-test') {
        $p = Start-Process -FilePath $exe -ArgumentList $test,"$test.txt" -WindowStyle Hidden -Wait -PassThru
        if ($p.ExitCode -ne 0) { throw "$test failed" }
    }

--preview 接输出文件路径和页面名生成离线 PNG。支持 colors、single、ice、rt、audio、overview、lab、colorsmall、perfsmall 和 compact。加 @125 或 @150 可检查高 DPI 离屏渲染。audio 和 compact 注入合成频谱。直接运行无参数程序会尝试连接设备。

qa/CheckControls.ps1 默认用独立进程执行十一组离屏交互测试，逐个保存界面和过渡帧。用 -Scenes orbit 可测点击、轻拖、缩放、旋转和命中。用 -Scenes identity 可测自动标注和手动确认。用 -Scenes connection 可测设备筛选、模拟握手、重试和诊断。另用 -Scenes reference 可重现红灯及五个心形的对照场景。输出到 qa/review-时间，未打入运行包。

## 灯条手绘

打开「调整颜色」，选择「下灯条」或「背后灯条」。想从全黑开始时点「清空重画」，保留原图时在静止画布上直接画。点选颜色后用左键点亮，按住拖画，右键擦除。画布显示坐标和已画格数。点「放大画布」可放大下灯条并左右滚动。

- 手绘自动启用「仅改画笔」。画完后另选颜色可以继续叠画。每一笔与清空都可撤销，前后灯条分开记录。
- 上次设备记录为下灯条 4 排 × 98 列，共 392 格，背后灯条 1 排 × 12 个控制点。连接后按实际区域编号和行列匹配。匹配缺失或有歧义时，所选灯条只保留预览。
- 同步仍使用原有实时输出。已开启同步时清空和绘制会发送到键盘。界面的「已画」表示画布中非黑色的格数，硬件亮度、灯珠朝向及物理颗数无法由此得出。
- 运行 .\qa\CheckControls.ps1 -Scenes dots 可离线复核单点、翻转、布线、尾包、撤销、缩放与方案保存。设备实测请单独记录。

## 工程说明

- Brand.cs、CapeIntro.cs、Glass.cs 和 ThemeFollow.cs 负责标志、启动过渡、磨砂侧栏和配色。
- 拾取依照 Visuals.cs 的 67 键布局。FrostView.cs 分开计算顶面的拾取与下方的发光区域。StudioInteraction.cs 管理单键调色和触发目标。自由旋转使用 Keyboard3D.cs 的网格。
- TravelProfiles.cs 定义建议值及范围。TriggerEditor.cs 和 TravelDial.cs 只修改编辑值。KeyStudio.cs、KeyProtocol.cs 负责读取、校验、确认和回读。行程条显示表单数值。
- MusicMeter.cs 复用五频分组。Idle.cs 负责停止显示和释放模型，TraySession.cs 保留单实例与后台输出。
- 保留旧版内部命名、设备身份校验、启动项路径和 .aurora 格式。docs/0.33.4-history.txt 保存基线历史，其中的旧名、构建命令和测试记录只供追溯。

## 素材与适用范围

media 包含本项目宣传片转制的键盘和旋钮贴图。art、Model.py、keys.tsv 和 Moshuang.blend 为前版分层与外观素材。控制软件和可选的只读识别工具均可单独运行。此源码包不含整套宣传片制作工程。

外观、键帽顶面反光和四排点阵参考用户实拍，客服截图确认 Cherry 原厂高度、6.25U 空格和下灯位。内部结构、材料顺序和背面按示意处理。个人照片和聊天截图不随包分发。软件作者 Mantello，手工作品 DARKMAMIA，赞助自愿。

