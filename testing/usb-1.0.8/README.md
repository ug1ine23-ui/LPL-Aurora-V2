# MANTELLO USB 1.0.8 · 银白版接口复核测试

[下载 Windows x64 测试工具（约 50 KB）](https://github.com/ug1ine23-ui/LPL-Aurora-V2/raw/refs/heads/main/testing/usb-1.0.8/MANTELLO-USB-1.0.8.zip)

1. 用 USB 数据线直连待测键盘，尽量只接一把极光。解压后打开 MANTELLO-USB.exe（.NET Framework 4.8，未签名）。
2. 银色机身白色键帽请选择「银色」。点「复制识别结果」，把全文发给开发者，尤其保留最后的「描述」一行。
3. 如有原厂驱动显示的型号和固件版本，可附上这两项。无需刷固件。

工具只查询系统设备属性及 HID 接口描述，不上传、不采集按键或序列号、不发送控制报告。显示「系统缓存」时使用 Windows 提供的描述信息。显示「暂不开放控制」是预期结果。报文长度一致也不能证明控制协议相同。

ZIP SHA-256 `EAED6BB10235C7187A65D108D8E0E401E5615F7409516D51779120E910827C31`
