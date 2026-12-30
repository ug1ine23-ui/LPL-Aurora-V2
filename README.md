# MANTELLO 1.0.2 测试版

Windows x64 键盘灯光与按键设置工具，适配 IPI 极光 65 V2（AURORA65-V2）。第三方项目，与设备厂商无隶属关系。

**[下载 Windows x64 运行包](https://github.com/ug1ine23-ui/LPL-Aurora-V2/raw/refs/heads/main/MANTELLO-Windows-x64-1.0.2.zip)**　·　[直接下载 EXE](https://github.com/ug1ine23-ui/LPL-Aurora-V2/raw/refs/heads/main/MANTELLO-1.0.2.exe)　·　[下载本版源码](https://github.com/ug1ine23-ui/LPL-Aurora-V2/raw/refs/heads/main/MANTELLO-1.0.2-Source.zip)

[使用说明](使用说明.txt)　·　[查看手绘截图](docs/MANTELLO-1.0.2-Draw.jpg)　·　[验证记录](验证记录.txt)　·　[维护指南](维护指南.md)

### 银白版连接测试

[下载只读接口复核工具 1.0.8（约 50 KB）](https://github.com/ug1ine23-ui/LPL-Aurora-V2/raw/refs/heads/main/testing/usb-1.0.8/MANTELLO-USB-1.0.8.zip) · [测试步骤](./testing/usb-1.0.8/)

仅用于核对设备信息，尚未验证银白版控制功能。上方为原驱动下载。

## 第一次打开

1. 已在用旧版时，先保存方案，再右键托盘图标选择「退出并恢复原灯效」。只点窗口的 × 会缩到托盘。新旧版共用配置。
2. 解压运行包，双击里面唯一的 **MANTELLO.exe**。也可以直接下载单个 EXE，放在固定目录运行。两种方式任选一种。需要 Windows x64 和 .NET Framework 4.8，程序未签名。
3. 检查右上角的连接状态。连接失败时先关闭其他占用设备的驱动，再点「重新连接」。未连接时可以预览。
4. 在「调整颜色」分别选择主键盘、下灯条或背后灯条。确认效果后点「同步键盘与两条灯带」。开启同步后，调色和手绘会实时输出。退出同步可点「停止并恢复灯效」。

## 1.0.2 灯条手绘

选择一条灯带，点「清空重画」，再选颜色。左键点亮，按住拖动连画，右键擦除。「撤销」可退回上一笔，也能撤销清空。开始绘制后，换色默认只改画笔。想保留灯效就点「保存方案」。

| 灯区 | 设备报告的布局 | 手绘操作 |
| --- | --- | --- |
| 下灯条 | 4 排 × 98 列，共 392 格 | 查看排、列和已画格数，可放大画布 |
| 背后灯条 | 1 排，12 个控制点 | 按编号逐点编辑，独立保留图案 |

只有设备报告的行列与目标唯一匹配时才能同步该灯条。背后控制点数不代表物理灯珠数。已通过 6,464 组离线单点与封包检查，实际发光位置和方向仍需实机验证。

<details>
<summary>展开查看点亮一格、四角定位和背面分区截图</summary>

<img src="docs/MANTELLO-1.0.2-Draw.jpg" alt="MANTELLO 灯条手绘离线截图" width="450">

</details>

## 其他功能

- 「键盘总览」查看分层和键帽外观。「3D 试灯」旋转检查配色。内部结构为示意。
- 「音乐联动」使用所选播放设备的系统音频，可先试听。开启实时灯效后需要程序在后台运行。
- 「按键设置」先读取设备数据，再调整触发点、死区和高级绑定。应用时请勿拔线。修改前建议备份原设置。
- 「设备与连接」按实际报告查看灯区参数。未读到的参数不代表实机值。左下角常驻 Fn 快捷键，点「更多」查看完整说明。
- 如需登录 Windows 时恢复灯效，请在固定目录中打开新版，启用「开机自启并同步」并成功同步一次。

## 下载校验

Windows 运行包的 SHA-256 为 `65d31483ec90d7d029c1c81a477e0fd5dae4ce9b7eaec5da788bdedcf19eeb44`。

单独下载的 EXE 与运行包内的程序内容相同，SHA-256 为 `b83868fcfe912e5d7c9c72de7d188661c10f83c3cc5b9db2711a19b56ac641b5`。

## 构建与验证

在解压后的源码目录用 Windows PowerShell 或 PowerShell 7 运行以下命令。需要 .NET Framework 4.8 自带的 C# 编译器和 WPF 库。

    .\Build.ps1
    .\qa\Run.ps1 -Intervals 4
    .\qa\CheckControls.ps1

Build.ps1 构建单个 MANTELLO.exe 并执行 --self-test。qa/Run.ps1 启动离屏检查程序，验证隐藏和恢复。使用 -Version both -OldExe 加上本机可信的 MANTELLO 1.0.1 可执行文件完整路径可以对照测试。

    $exe = (Resolve-Path .\MANTELLO.exe).Path
    foreach ($test in '--ui-test','--close-test') {
        $p = Start-Process -FilePath $exe -ArgumentList $test,"$test.txt" -WindowStyle Hidden -Wait -PassThru
        if ($p.ExitCode -ne 0) { throw "$test failed" }
    }

--preview 接输出文件路径和页面名生成离线 PNG。支持 colors、single、ice、rt、audio、overview、lab、colorsmall、perfsmall 和 compact。加 @125 或 @150 可检查高 DPI 离屏渲染。audio 和 compact 注入合成频谱。直接运行无参数程序会尝试连接设备。

qa/CheckControls.ps1 用独立进程执行八组离屏交互测试，逐个保存界面和过渡帧。用 -Scenes keys,extra 可只测按键和设备历史样本。输出到 qa/review-时间，未打入运行包。

## 工程说明

- Brand.cs、CapeIntro.cs、Glass.cs 和 ThemeFollow.cs 负责标志、启动过渡、磨砂侧栏和配色。
- 拾取依照 Visuals.cs 的 67 键布局。FrostView.cs 分开计算顶面的拾取与下方的发光区域。StudioInteraction.cs 管理单键调色和触发目标。自由旋转使用 Keyboard3D.cs 的网格。
- TriggerEditor.cs 和 TravelDial.cs 只修改编辑值。KeyStudio.cs、KeyProtocol.cs 负责读取、校验、确认和回读。行程条显示表单数值。
- MusicMeter.cs 复用五频分组。Idle.cs 负责停止显示和释放模型，TraySession.cs 保留单实例与后台输出。
- 保留旧版内部命名、设备识别、启动项路径和 .aurora 格式。docs/0.33.4-history.txt 保存基线历史，其中的旧名、构建命令和测试记录只供追溯。

## 素材与适用范围

media 包含本项目宣传片转制的键盘和旋钮贴图。art、Model.py、keys.tsv 和 Moshuang.blend 为前版分层与外观素材。发布包只需一个程序。此源码包不含整套宣传片制作工程。

外观、键帽顶面反光和四排点阵参考用户实拍，客服截图确认 Cherry 原厂高度、6.25U 空格和下灯位。内部结构、材料顺序和背面按示意处理。个人照片和聊天截图不随包分发。软件作者 Mantello，手工作品 DARKMAMIA，赞助自愿。
