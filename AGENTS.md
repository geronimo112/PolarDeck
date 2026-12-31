# PolarDeck 开发入口

本目录是 **PolarDeck 1.0 Public Beta 6** 的源码根目录。开发者 **n0rTh**，发布版本 `1.0.0-beta.6`。请在此目录执行命令。用户功能见 [README](README.md)，代码路径和扩展示例见[开发指南](docs/开发指南.md)。

## 接手任务

新改动先作为[本地测试进度](docs/测试进度.md)保留。优先运行 `.\build.ps1 -LocalTest -Test`，使用独立的 `out\preview\PolarDeck.Test.exe`。每次发布需要用户明确授权，在此之前保留当前发行版本号、日用程序和更新源，不打发行包、不签名、不打标签、不发布或推送发行更新。

1. 先定位设备和连接方式。在 [docs/devices.json](docs/devices.json) 中用 `profiles[].id` 或 `title` 找到型号，再用 `kind` 索引 `families`。里面有入口文件、测试、USB 描述和验证级别。程序的实际判定以 `src/DeviceModels.cs`、`src/DeviceWire.cs` 和设备回包为准。`hardware` 只说明有部分实机记录，详见[验证范围](research/设备适配与验证.md)。
2. 阅读相应实现和相邻测试，先用模拟设备复现问题。构建与测试均在 Windows x64 下使用 .NET Framework 4.8 自带的 C# 5 编译器。项目没有解决方案文件。`src/*.cs` 直接参与编译，`tests/*Tests.cs` 与 `tests/DeviceFakes.cs` 在测试构建里加入。
3. 保持改动集中，加入能重现旧问题的用例。UI 检查浅色、深色以及 904 × 610 的紧凑窗口。协议修改至少覆盖成功、设备身份变化、传输失败和读回不符。新增测试类要在 `tests/Tests.cs` 或其调用链中执行。
4. 正常回归命令如下。三个命令只用模拟设备和临时数据。看最后的 `PASS … assertions. No hardware access.`，不要依赖固定断言数。

```powershell
.\build.ps1 -Test
.\build.ps1 -Portable -Test
.\build.ps1 -LocalTest -Test
```

## 按任务找文件

| 任务 | 先读 | 回归入口 |
| --- | --- | --- |
| 启动、版本、图标、托盘和数据目录 | `Program.cs`、`ReleaseInfo.cs`、`Artwork.cs`、`DesktopShell.cs`、`Residence.cs` | `ReleaseTests.cs`、`DesktopTests.cs` |
| 设备卡片、插拔、识别 | `DeviceHub.cs`、`DeviceDiscovery.cs`、`DeviceModels.cs`、`DevicePaths.cs`、`ReceiverName.cs`、`DeviceWire.cs`、`KnownProducts.cs`、`Gallery.cs` | `DiscoveryTests.cs`、`ModelTests.cs`、`ModelViewTests.cs` |
| 自动写入、预设和板载位置 | `ImmediateUpdates.cs`、`DeviceSettings.cs`、`Onboard.cs`、`BoardCopy.cs`、`BoardArchive.cs` | `DeviceTests.cs`、`HubTests.cs`、`ArchiveTests.cs` |
| 磁轴实按与 AP 拖动 | `LiveKeys.cs`、`MagneticFeed.cs`、`SwitchMotion.cs`、`TriggerPanel.cs`、`TriggerEditing.cs` | `TriggerDialTests.cs` |
| 超级键、宏、灯效 | `SuperView.cs`、`SuperEditor.cs`、`SuperWire.cs`、`MacroEditor.cs`、`LightingView.cs`、`Made68.cs` | `PairDialogTests.cs`、`AdvancedTests.cs` |
| ATK 性能与映射 | `Duckbill.cs`、`MouseView.cs`、`MouseBindings.cs`、`MouseMacros.cs` | `MouseRulesTests.cs`、`ModelTests.cs` |
| 耳机播放与耳麦输入 | `BlackShark.cs`、`Equalizer.cs`、`HeadsetView.cs`、`Boom*.cs` | `DeviceTests.cs`、`BoomTests.cs`、`BoomFileTests.cs` |
| NT1 调音 | `Hid.cs`、`Engine.cs`、`Codec.cs`、`Graph.cs`、`Profiles.cs` | `Tests.cs`、`GraphTests.cs`、`InteractionTests.cs` |
| 瓦尔基里水冷屏 | `CoolerPanel.cs`、`CoolerUsb.cs`、`CoolerProtocol.cs`、`CoolerPlayer.cs`、`CoolerState.cs`、`CoolerRestore.cs`、`CoolerLook.cs`、`CoolerView.cs`、`CoolerDriver.cs` | `CoolerTests.cs`、`CoolerPanelTests.cs`、`CoolerViewTests.cs`、`CoolerMediaTests.cs`、`CoolerStartupTests.cs` |
| 开机自启、托盘启动 | `LoginStart.cs`、`Program.cs`、`Residence.cs` | `LoginTests.cs`、`DesktopTests.cs` |
| 系统音频、固件检查 | `AudioPage.cs`、`SessionMixer.cs`、`AppRoute.cs`、`UpdateCenter.cs`、`ReleaseSources.cs`、`FirmwareFile.cs` | `AudioPageTests.cs`、`UpdateTests.cs` |
| 安装、迁移和卸载 | `packaging/SetupWindow.xaml`、`packaging/SetupWindow.cs`、`packaging/PolarDeck.nsi` | `packaging/Test-Installer.ps1`、`packaging/Test-SetupWindow.cs` |
| GitHub 软件更新 | `SoftwareReleases.cs`、`SoftwareUpdates.cs`、`SoftwareUpdateView.cs`、`SignedUpdate.cs`、`UpdateInstaller.cs`、`PortableUpdate.cs` | `SoftwareReleaseTests.cs`、`UpdateInstallTests.cs`、`packaging/Test-Update.ps1` |

实现文件在 `src/`，测试在 `tests/`。`Desk` 是分散在多个文件中的 WPF partial class。`NT1Desk` 是沿用的命名空间，`DeviceDesk` 和 `NT1Desk` 仍用于旧预设、目录和单实例兼容。

## 设备与用户数据

- 保持本地 WPF 界面和按实机识别的入口。进入页面先读设备。历史卡片、接收器在位和产品图均不代表当前设备允许写入。
- RØDE 调音默认保留草稿。键鼠和耳机普通参数沿用 `DeviceEdited → FlushChanges → CommitProduct`，耳麦音效进入 `CommitBoom`。不要在页面初始化、预览、取消或未确认的编辑窗口中提交。
- 水冷屏在本机预览。仅在点击发送、更新，或启用启动恢复且有匹配的成功发送记录时传输。启动恢复只执行一次。手动停止会暂停恢复。遵守 CoolerPanel 的完整型号与尺寸表、同一设备的 MI_00 与 MI_03 和 EDID 校验。外观不影响协议。MCVKA03 有既往实机记录，新增面板仅经模拟测试。不要在启动、检测或预览时安装驱动，驱动备份不随发布包分发。
- 保留当前型号、接口、板载位置和原值校验，备份后写入，再读回核对。传输中断时先确认身份，无法证明恢复成功就提示重新读取。不要将不明设备降级为通用可写设备。
- 选键示意只跟随真实按压。保持键盘灯光和灯箱同页、耳机与耳麦同入口、Windows 音频独立。无虚拟环绕声、应用自动联动、固件刷写或配对修改。
- `-CheckConnected` 会访问真实设备。`-CheckSilentMixer` 会临时调整测试进程的音频偏好。它们不属于离线回归。实机操作以当前用户明确允许的对象和范围为准，历史验证记录不代表新授权。
- 文档、测试样本和发布包使用合成数据。不要收集或打包用户的 `Data`、预设、备份、个人文件路径、厂商 DLL 或固件。
- 软件更新仅信任固定 GitHub 项目的发布包。保持清单验签、版本与版本类型校验、同版本拒绝、下载限制及回滚。关闭到托盘、系统结束会话和正在进行的设备写入均不得触发升级。签名私钥不进源码或构建产物。

## 完成交付

功能或型号改变时同步 README、设备索引、测试和用户说明。图标调整用 `.\build.ps1 -Icon -Test` 重新生成。发布脚本为 `package.ps1`，实际打包和隔离安装测试见[开发指南](docs/开发指南.md)。报告列出改动、验证方式、未实测的功能或设备。
