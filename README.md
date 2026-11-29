<div align="center">

<img src="docs/images/readme-hero-front.png" alt="PurifierControl 使用场景示意图：游戏本放在正面朝向的米家空气净化器上，通过 Windows 快捷键开关电源和循环风机预设" width="1200">

# 🍃 PurifierControl

**在 Windows 上，快速、简单地控制米家空气净化器**

全局快捷键 · 自定义风机预设 · 托盘面板 · 手机状态同步

[![Windows](https://img.shields.io/badge/Windows-10%20%7C%2011-0078D4?logo=windows)](#运行要求)
[![.NET Framework](https://img.shields.io/badge/.NET_Framework-4.8-512BD4)](#从源码构建)
[![License](https://img.shields.io/badge/License-GPLv3-blue.svg)](LICENSE)
[![Windows build](https://github.com/Hawkawk/PurifierControl/actions/workflows/build.yml/badge.svg)](https://github.com/Hawkawk/PurifierControl/actions/workflows/build.yml)

[下载程序](https://github.com/Hawkawk/PurifierControl/releases) · [快速开始](#快速开始) · [效果图](#效果图) · [使用说明](#使用说明) · [构建说明](#从源码构建) · [常见问题](#常见问题)

</div>

---

把小米空气净化器用作游戏本散热器时，调整风速是高频操作：游戏时需要更大的风量，日常使用时又想安静一些。打开手机米家，或在通用智能家居软件中寻找设备，都会打断当前操作。

PurifierControl 专注于这一个需求，常驻 Windows 通知区域，用全局快捷键开关电源、循环风机预设。单击托盘图标，也可以直接拖动滑杆或点击预设卡片。

为常用风速设置自己的名称、Emoji 和档位，例如 **🍃 静音 → ⚡ 均衡 → 🔥 强冷**。手机米家做出的电源和档位更改，会同步显示在面板中。

## 效果图

同一控制面板的真实运行截图，支持跟随 Windows 应用主题切换深色和浅色。截图中的预设与快捷键均可自定义。

<table>
  <tr>
    <th width="50%">🌙 深色模式</th>
    <th width="50%">☀️ 浅色模式</th>
  </tr>
  <tr>
    <td valign="top" align="center">
      <img src="docs/images/control-panel-dark.png" alt="深色控制面板：当前第 6 档，包含风机滑杆、静音／均衡／强冷预设卡片及电源、循环预设、设置按钮" width="488">
    </td>
    <td valign="top" align="center">
      <img src="docs/images/control-panel-light.png" alt="浅色控制面板：与深色模式相同的滑杆、预设卡片和快捷操作，采用明亮背景及蓝色强调色" width="488">
    </td>
  </tr>
</table>

<details>
<summary>查看设置与风机预设</summary>

<p align="center">
  <img src="docs/images/settings.png" alt="设置窗口，包含快捷键、开关机联动和带彩色 Emoji 的预设卡片" width="585">
</p>

</details>

## 功能

| 功能 | 说明 |
| --- | --- |
| 📱 扫码登录 | 使用手机米家扫码并确认，识别账号中的净化器并连接一台设备 |
| ⌨️ 全局快捷键 | 分别绑定电源开关与循环预设，程序收进托盘后继续生效 |
| 🎛️ 自定义预设 | 设置名称、Emoji 和档位，支持增删、编辑和调整循环顺序 |
| 🪟 托盘面板 | 单击图标向上滑出，支持预设卡片和档位滑杆 |
| 🔄 状态同步 | 正常情况下每两秒读取云端，跟随手机米家做出的更改 |
| 💬 切档提示 | 屏幕中下方显示暗色半透明底、白字预设名称 |
| 🎨 系统主题 | 支持深浅模式、高 DPI 和 Windows 11 云母背景 |
| 🔌 开关机联动 | 可选开机自启、开机开启净化器、关机关闭净化器 |

## 快速开始

### 运行要求

| 项目 | 要求 |
| --- | --- |
| 操作系统 | Windows 10 或 Windows 11 |
| 运行环境 | .NET Framework 4.8 |
| 米家账号 | 能在手机米家中访问目标空气净化器 |
| 网络 | 电脑可访问小米账号、米家云端和 MIoT 规格接口 |

### 1. 获取程序

从 [GitHub Releases](https://github.com/Hawkawk/PurifierControl/releases) 下载 `PurifierControl.exe`，直接双击运行。源码用户可以按下方的[构建说明](#从源码构建)生成单文件 EXE。

### 2. 连接净化器

1. 选择与手机米家一致的**地区**。
2. 使用手机米家扫描窗口中的二维码。
3. 在手机上确认登录，等待工具识别设备。
4. 找到一台可控净化器后会自动连接。若云端同时返回自有设备和共享设备，选择其中一台。

连接成功后，面板会显示净化器名称、实时电源状态和可用档位。

### 3. 设置常用预设

进入 **设置 → 风机预设**，为每项预设指定名称、Emoji 和档位。保存后就可以用循环快捷键切换，也可以直接点面板上的预设卡片。

## 使用说明

### 快捷键

| 默认按键 | 动作 |
| --- | --- |
| `Ctrl+5` | 根据设备当前状态开机或关机 |
| `Ctrl+6` | 按设置中的顺序循环预设 |

可在设置中选中快捷键输入框，按下新的组合键。截图中的 `Ctrl+1` 和 `Ctrl+2` 是自定义示例。

当前档位匹配预设时，循环从该项继续。设备处于其他模式或未匹配任何预设时，从第一项开始。设置风机档位时，工具会按设备规格开启电源并切入对应的手动／最爱模式。

### 面板与预设

- **打开或收起** — 单击通知区域图标。按 `Esc` 或关闭面板也可收起。
- **直接调节** — 拖动滑杆，松手后发送目标档位。
- **快速切换** — 点击带 Emoji 的预设卡片。
- **编辑预设** — 在设置中点击「编辑」，通过「更多」调整顺序或删除。
- **退出程序** — 右键托盘图标，选择「退出」。

预设数量上限为十五个。可用档位充足时至少保留三个，档位较少的型号随可用数量调整。不同预设使用不同档位，以便根据真实设备状态定位当前预设。

### 开机与关机

| 选项 | 行为 |
| --- | --- |
| 开机自启 | 登录当前 Windows 账户后启动工具并常驻托盘 |
| 开机时开启净化器 | 随开机自启执行一次，可选择一个预设或记忆上次档位 |
| 关机时关闭净化器 | Windows 确认关机或重启时发送米家关机指令 |

关机联动需要工具仍在运行、会话有效且网络可用。最近一次处理结果保存在本地的 `shutdown-status.txt`。

> [!TIP]
> 默认每两秒读取一次云端状态。手机操作还需要设备先向云端上报，面板更新会有相应延迟。

更详细的操作说明和排障步骤见 [使用手册](docs/USAGE.md)。

## 设备兼容性

| 范围 | 当前状态 |
| --- | --- |
| 米家空气净化器 4 Lite · `zhimi.airp.rma3` | 已验证实时电源和第 0–14 档控制 |
| 其他公开 MIoT 电源、模式和档位属性的净化器 | 按型号规格识别，具体控制效果需要实机验证 |
| 仅公开电源属性的型号 | 提供电源控制 |

档位范围会随设备型号变化。设备识别使用公开的 MIoT 规格。 [MIoT Spec](https://miot-spec.org/)

## 从源码构建

### PowerShell

```powershell
git clone https://github.com/Hawkawk/PurifierControl.git
cd PurifierControl
.\build.ps1
```

产物为 `dist\PurifierControl.exe`。脚本使用 .NET Framework 自带的 C# 编译器，图标、应用清单和 DPI 配置嵌入 EXE。

### Visual Studio / MSBuild

安装 .NET Framework 4.8 开发工具后，打开 `PurifierControl.csproj`，或执行

```powershell
msbuild .\PurifierControl.csproj /p:Configuration=Release
```

产物为 `bin\Release\PurifierControl.exe`。环境准备、输出目录和自动构建说明见 [构建文档](docs/BUILDING.md)。

## 常见问题

<details>
<summary><strong>需要同时运行 MiHome-Windows 吗？</strong></summary>

工具提供独立扫码登录。升级用户可以迁移本机已有的 mijia-api 会话，之后由本工具保存并使用自己的会话。

</details>

<details>
<summary><strong>二维码获取失败或扫码连接中断怎么办？</strong></summary>

确认电脑可连接小米账号服务，在窗口中刷新二维码。扫码等待期间出现临时断连时会自动重新连接，二维码过期后需要刷新。重新登录入口在「设置 → 管理连接」。

</details>

<details>
<summary><strong>为什么没有识别到手机里的设备？</strong></summary>

先确认工具与手机选择的是同一个米家地区，并确认当前账号能访问这台空气净化器。可刷新设备列表。型号是否能控制还取决于公开规格和云端权限。

</details>

<details>
<summary><strong>手机改档位后，工具要多久同步？</strong></summary>

正常情况下每两秒读取一次。设备向米家云端上报的速度、网络延迟和离线状态也会影响更新时间。

</details>

<details>
<summary><strong>设置和登录信息保存在哪里？</strong></summary>

数据目录为 `%LOCALAPPDATA%\PurifierControl\`。登录会话通过当前 Windows 用户的 DPAPI 加密保存，其余配置包括设备选择、预设和窗口尺寸。

</details>

## 已知限制与验证范围

- 真实设备测试目前以空气净化器 4 Lite 为主，其他型号需要继续验证。
- 二维码图片获取已验证，近期修改后的完整手机扫码授权流程仍需实机验证。
- Windows 关机消息、取消关机和超时重试已通过模拟测试，真实关机时的网络条件会影响云端指令结果。
- 工具通过米家云端控制设备，网络或小米接口变动可能影响可用性。

## 反馈与贡献

欢迎提交设备兼容性反馈、问题报告和改进建议。报告问题时请提供设备型号、Windows 版本、操作步骤、预期结果和实际表现。 [提交 Issue](https://github.com/Hawkawk/PurifierControl/issues)

提交截图和日志前，请遮盖登录二维码、账号、设备标识和登录凭据。修改代码后，可先执行 `build.ps1` 检查编译。

## 项目结构

```text
PurifierControl/
├─ Program.cs                 启动与单实例入口
├─ MainWindow.cs              主面板、托盘、快捷键与状态同步
├─ MiAccount.cs               小米扫码登录与会话保存
├─ Purifier.cs                设备发现和米家云端控制
├─ DeviceProfile.cs           型号规格与档位映射
├─ SetupWindow.cs             设置窗口
├─ PresetList.cs              预设卡片与编辑窗口
├─ Fluent.cs                  系统主题和界面控件
├─ ShutdownRequest.cs         Windows 关机识别
├─ docs/                      效果图、使用及构建说明
└─ build.ps1                  单文件 EXE 编译入口
```

## 许可证与致谢

以 **GNU GPL v3** 开源，详见 [LICENSE](LICENSE)。

米家登录和云端协议参考了 mijia-api 与 MiHome-Windows，设备属性来自 MIoT Spec。相关来源、修改说明和许可证见 [THIRD_PARTY_NOTICES.md](THIRD_PARTY_NOTICES.md)。
