# 八位堂猎户座 2.4G 蓝牙助手（BatteryPad）

用蓝牙把第一代八位堂猎户座 2.4G 手柄连到 Windows，BatteryPad 就能在任务栏右下角显示手柄上报的**真实电量百分比**，并让支持 XInput 的游戏把它识别为 Xbox 360 手柄。开启震动支持后，游戏还能分别控制左右两个马达。

**先确认连接方式。** 这里的“2.4G”是手柄型号。使用时请把背面的开关拨到 **D 档**，通过电脑蓝牙连接。使用 USB 数据线、原装 2.4G 接收器或 X 档时，本工具无法读取电量。

[快速开始](#快速开始) · [开启游戏震动](#开启游戏震动) · [协议说明（英文）](PROTOCOL.md) · [MIT 许可证](LICENSE) · [English](README.en.md)

## 适用设备

| 项目 | 已验证的配置 |
| --- | --- |
| 手柄 | 第一代 8BitDo Ultimate 2.4G，固件 2.04，蓝牙设备 ID 为 `2DC8:3012` |
| 电脑 | Windows 11 x64，外接 BARROT 蓝牙 5.4 适配器 |
| 游戏 | 《明日方舟：终末地》已验证手柄输入、电量显示和双马达震动 |

本项目不支持 NS 版、二代和 2C。公开版在实测方案的基础上加入了独立托盘图标和通用配置工具，其他固件及蓝牙适配器尚未验证。

## 快速开始

1. 准备 .NET Framework 4.8 和 [官方 ViGEmBus 驱动](https://github.com/nefarius/ViGEmBus/releases)。驱动项目已归档，请自行评估是否安装。编译脚本不会自动安装驱动。
2. 手柄拨到 D 档，短按 Home 开机。长按星号下方的椭圆配置键 5 秒切换无线模式，震一下代表蓝牙。长按星号 3 秒进入配对，在 Windows 里连接 **8BitDo Ultimate wireless**。可参照[官方说明书](https://download.8bitdo.com/Manual/Controller/Ultimate/Ultimate-2.4g-wireless-Controller.pdf)。
3. 在源码目录打开 Windows PowerShell 5.1 或 PowerShell 7，依次运行以下命令。

```powershell
.\build.ps1 -Test
.\build\BatteryPad.exe --probe | Out-String
.\build\BatteryPad.exe
```

脚本使用系统自带的 .NET Framework 编译器，从 NuGet 下载指定版本的 ViGEm 客户端并核对 SHA-256。离线构建可加 `-Package 本地包路径`。保留生成的 EXE 和同目录 DLL。

托盘数字表示电量百分比，悬停可看状态，右键可退出。先开转换程序再开游戏。若要登录自启，把生成的 EXE 快捷方式放入 `shell:startup`，删除快捷方式可取消。

- `--probe` 只读检查手柄、XInput 占用和震动格式。
- `--timing` 只读采样十秒。建议连续转动摇杆，静置时的上报间隔可能更长。间隔不能直接当成按键延迟。
- `--no-tray` 隐藏托盘图标，适合已有电量组件的用户。
- `--stop` 退出当前登录会话的转换程序。

诊断命令末尾请加 `| Out-String` 查看输出。程序只在找到一只匹配手柄且没有 XInput 槽位被占用时建立虚拟手柄。它保留原始手柄，若出现菜单一次跳两格，请退出其他映射软件或在游戏中只选 Xbox 手柄。

## 开启游戏震动

**只用输入和电量显示时，可以跳过本节。** 如果 `--probe` 已显示 `Rumble format: True`，不用修改。其余情况下，Windows 声明的输出格式可能阻止真实震动指令。下列操作会修改这只手柄在 Windows 中的两份蓝牙服务缓存，每份仅改两个字节。这一步不会改写手柄固件。重新配对或系统更新可能重建缓存。修改失败可能需要重新配对。

仅适用于可单独拔插的 USB 蓝牙适配器。请先结束游戏和自动任务，准备非蓝牙键鼠。拔掉电脑蓝牙棒会暂时断开所有蓝牙设备。不要拔集线器或误拔八位堂的 2.4G 接收器。

1. 保留手柄配对，先运行 `.\tools\ControllerCache.ps1 -Mode Check`。默认格式为编号 05、数据长 4。可用 `.\tools\ControllerCache.ps1 -Mode Apply -WhatIf` 预览。遇到多个匹配设备、格式未知或两份缓存不一致，请停下。
2. 退出转换程序，关手柄，拔出电脑的 **USB 蓝牙适配器**。
3. 管理员身份打开 Windows PowerShell，在源码目录执行 `.\tools\ControllerCache.ps1 -Mode Apply`，看清确认提示。工具会备份到 `%LOCALAPPDATA%\BatteryPad\Backup`，写后回读，遇错尝试恢复。切勿上传缓存备份。
4. 无论是否成功，都将蓝牙棒插回原口。手柄开机，运行 `.\build\BatteryPad.exe --probe | Out-String`，确认 `Rumble format: True` 后启动程序，在游戏内测试。实测只重连手柄不能让 Windows 重新加载描述。
5. **恢复原状**时按同样的离线步骤执行 `.\tools\ControllerCache.ps1 -Mode Restore`。若缓存已变化，不要强行覆盖，保留备份，必要时重新配对。

## 致谢

感谢 [Moonlight TCL 的双马达协议研究](https://github.com/pabragin/moonlight-tcl/pull/5)、[蓝牙电量研究](https://github.com/alexandreafz/8bitdo-ultimate2-linux/blob/pr3-bluetooth/docs/ULTIMATE_24G.md)、[SDL GameControllerDB](https://github.com/mdqinc/SDL_GameControllerDB) 和 [ViGEm.NET](https://github.com/nefarius/ViGEm.NET)。本项目为非官方独立实现。
