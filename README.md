# PolarDeck 外设驱动与设置工具

**在一个 Windows 窗口里管理键盘、鼠标、耳机、麦克风和水冷屏。** 接上设备，点首页的产品图，就能调 MelGeek 磁轴键盘的快速触发、ATK 鼠标的 DPI、雷蛇耳机的 EQ、罗德麦克风的增益，或给 Myth.Cool 水冷头换画面。

[**下载绿色版 ZIP**](https://github.com/geronimo112/PolarDeck/releases/download/v1.0.0-beta.5/PolarDeck-1.0.0-beta.5-Portable-x64.zip)　·　[**下载安装版 EXE**](https://github.com/geronimo112/PolarDeck/releases/download/v1.0.0-beta.5/PolarDeck-1.0.0-beta.5-Setup-x64.exe)　·　[发行说明与校验值](https://github.com/geronimo112/PolarDeck/releases/tag/v1.0.0-beta.5)　·　[使用说明](使用说明.md)　·　[开发指南](docs/开发指南.md)

Windows 10 / 11 x64　·　.NET Framework 4.8　·　1.0 Public Beta 5（`1.0.0-beta.5`）　·　开发者 **n0rTh**

<picture>
  <source media="(prefers-color-scheme: dark)" srcset="预览/深色模式.png">
  <img src="预览/我的设备.png" alt="PolarDeck 我的设备首页，键盘和鼠标在上排，耳机、麦克风和水冷屏在下排">
</picture>

以下截图来自 PolarDeck 的实际界面。连接状态、参数、素材和监控读数使用演示数据。[浅色首页](预览/我的设备.png) · [深色首页](预览/深色模式.png) · [离线与历史设备](预览/历史设备.png)

## 支持哪些设备？

| 有实机验证记录的型号 | 连接方式 | 主要功能 |
| --- | --- | --- |
| **MelGeek MADE68 Ultra+ GL** | USB | 逐键触发、RT / 连续 RT、实按深度、校准、四层改键、SOCD、宏、RGB 灯光、透明灯箱、四组板载配置 |
| **ATK Duckbill Ultra** | 2.4 GHz 接收器 | DPI 档位、独立 X / Y、回报率、抬升高度、消抖、传感器方向、按键、宏、灯光和四组板载配置 |
| **雷蛇 Razer BlackShark V2 Pro 2023** | 2.4 GHz 接收器 `1532 / 0555` | 十段播放均衡器、硬件监听、播放控制、Windows 音量、耳麦电平与输入音效 |
| **罗德 RØDE NT1 第五代** | USB | 输入增益、噪声门、压缩器、音色、实时电平、门限测量、调音草稿和预设 |
| **Myth.Cool MCVKA03 水冷屏** | USB，320 × 240，`345F / 9132` | 时钟、硬件监控、图片、GIF、MP4、旋转、亮度、静音循环和托盘播放 |

实机记录覆盖表中连接方式的部分功能。同名产品可能有不同批次，程序会核对实际接口与设备回包。[查看实测范围和限制](research/设备适配与验证.md)

<details>
<summary>还有 3 款键盘、7 款鼠标完成了协议核对和模拟测试，尚未逐台实测</summary>

- [MelGeek 键盘](预览/兼容键盘.png)包括 MADE68 Ultra、Pro+、Pro，以及 Ultra+ 的部分其他配色。
- [ATK 鼠标](预览/兼容鼠标.png)包括 Duckbill EXTREME、Ghost EXTREME、ZERO EX、F1 EXTREME 2.0、F1 LEVIATAN 2.0、X1 EXTREME 2.0、X1 EXTREME GT。接收器需要等配对鼠标回应。

</details>

## 两种版本怎么选？

| 版本 | 首次运行 | 预设与备份 |
| --- | --- | --- |
| [**绿色版**](https://github.com/geronimo112/PolarDeck/releases/download/v1.0.0-beta.5/PolarDeck-1.0.0-beta.5-Portable-x64.zip) | 完整解压到可写目录，双击 `PolarDeck.exe` | 程序旁的 `Data` 文件夹，移动程序时一起带走 |
| [**安装版**](https://github.com/geronimo112/PolarDeck/releases/download/v1.0.0-beta.5/PolarDeck-1.0.0-beta.5-Setup-x64.exe) | 运行安装程序，从开始菜单打开，仅为当前用户安装 | 沿用本机 Device Desk 和 NT1 Desk 数据目录，卸载时保留 |

**两种版本都能在软件内更新。** 首页右下角点[检查更新](预览/软件更新.png)，有新版时点「更新并重启」。绿色版自动解压到原目录，安装版静默升级。也可选择「退出时自动安装」，下载完成后按 **Ctrl+Q** 完全退出即可。关闭到托盘时继续运行。

默认每天从 [GitHub Releases](https://github.com/geronimo112/PolarDeck/releases) 检查一次并提醒，可以改为手动检查。从更早的测试版迁移，请先完全退出旧程序，保留原有 `Data`。两个版本共用单实例保护，数据分别保存。

> 公开测试版的 EXE 尚未做 Windows Authenticode 签名。软件内更新会验证发布清单的独立签名和包的 SHA-256。首次下载可用 `Get-FileHash .\文件名 -Algorithm SHA256` 对照 [SHA256.txt](https://github.com/geronimo112/PolarDeck/releases/download/v1.0.0-beta.5/SHA256.txt)。

## 看看实际界面

### 磁轴键盘和鼠标

在键位图里选键，拖动轴体图上的 AP 标记调整触发点。开启 RT 后，可把按下和抬起的灵敏度分开调。鼠标可为不同档位设置 DPI、颜色和按键。

| [MADE68 快速触发与死区](预览/快速触发.png) | [ATK 鼠标灵敏度与回报率](预览/鼠标灵敏度.png) |
| --- | --- |
| ![键盘快速触发](预览/快速触发.png) | ![鼠标 DPI](预览/鼠标灵敏度.png) |
| [双向灵敏度](预览/双向灵敏度深色.png) · [灯箱与轴体灯光](预览/轴体灯光.png) · [宏时间轴](预览/宏时间轴.png) | [按键与宏](预览/鼠标按键与宏.png) · [鼠标灯光](预览/鼠标灯光.png) · [进阶设置](预览/鼠标进阶设置.png) |

### 耳机和麦克风

在耳机卡片里切换播放 EQ 和耳麦输入。NT1 调音台会同时绘制噪声门前后的电平，默认点「应用」才会写入调音草稿。

| [雷蛇耳机十段 EQ](预览/耳机均衡器.png) | [罗德 NT1 实时电平与调音](预览/麦克风调音.png) |
| --- | --- |
| ![耳机均衡器](预览/耳机均衡器.png) | ![NT1 调音台](预览/麦克风调音.png) |
| [耳麦音效](预览/耳麦音效.png) · [控制组件](预览/耳麦控制组件.png) | [麦克风调音指南](麦克风使用说明.md) · [Windows 音频设置](预览/音频设置.png) |

播放 EQ 和硬件监听可独立使用。耳麦输入 EQ、降噪等效果需要本机已有匹配的雷蛇麦克风处理组件和控制文件，发布包不含这些组件。软件不提供虚拟环绕声。

### Myth.Cool 水冷头显示屏

完全退出 Myth.Cool 应用，打开水冷屏卡片，先在电脑上预览，点「发送到屏幕」开始播放。返回首页或收至托盘后仍可播放。完全退出或重启软件会停止播放。

| [时钟与方向](预览/水冷屏时钟.png) | [CPU、内存与 GPU 监控](预览/水冷屏监控深色.png) |
| --- | --- |
| ![水冷屏时钟](预览/水冷屏时钟.png) | ![水冷屏硬件监控](预览/水冷屏监控深色.png) |
| [图片、GIF 和 MP4](预览/水冷屏素材.png) | [USB 驱动备份与恢复](预览/水冷屏驱动.png) |

可以卸载 Myth.Cool 应用，请保留 Windows 已安装的 **MS USB Display** 驱动。卸载前可在「USB 驱动」页面备份。PolarDeck 不包含内核驱动，不调节水泵或风扇。[水冷屏使用与驱动恢复](使用说明.md)

## 开始使用

1. 接上 USB 设备或接收器，按 **F5** 可重新检测。设备分别识别，某个接收器响应慢时可以先打开其他设备。
2. **键盘、鼠标和耳机的普通调节会直接同步**，滑杆在松手时提交。复制板载配置、编辑宏、校准或重置前请核对目标，同步完成前不要拔线。
3. 在[音频设置](预览/音频设置.png)管理 Windows 默认输入、输出、通话设备、应用音量和路由。在[应用设置](预览/应用设置.png)切换外观、打开数据目录或查看更新。
4. [固件更新](预览/更新中心.png)单独提供手动查询和受支持固件包的另存功能。软件更新不会刷写设备固件、改配对或安装虚拟声卡。

[反馈问题](https://github.com/geronimo112/PolarDeck/issues)时，请写明软件版本、设备完整型号、连接方式、复现步骤和预期结果。截图前请遮挡个人路径、序列号和其他应用信息。分享绿色版请使用原始 ZIP，保留自己的 `Data`。

## 开发者与 AI

`main` 分支用于开发，发行包在 [Releases](https://github.com/geronimo112/PolarDeck/releases)。[AGENTS.md](AGENTS.md) 列出了代码入口、测试和设备写入边界。[开发指南](docs/开发指南.md) 介绍协议扩展、版本发布和更新验签。[设备索引 JSON](docs/devices.json) 记录各型号的证据、能力与源码路径。

在 Windows PowerShell 或 PowerShell 7 中进入源码根目录。以下命令使用 .NET Framework 自带的 C# 编译器构建 WPF 程序并运行离线测试，无需连接外设。

```powershell
.\build.ps1 -Test
.\build.ps1 -Portable -Test
```

输出分别位于 `out\installed` 和 `out\portable`。构建安装包还需 NSIS 3。开发和测试不需要发布私钥。

PolarDeck 由 n0rTh 独立开发，与上述品牌没有官方隶属关系。厂商品牌和产品图片归各自权利人所有。第三方参数表许可、产品图来源和参考项目见 [THIRD-PARTY.txt](THIRD-PARTY.txt) 及[产品图说明](research/键盘产品图.md)。
