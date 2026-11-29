# 构建说明

[返回项目首页](../README.md)

## 环境

- Windows 10 或 Windows 11。
- .NET Framework 4.8。
- Windows PowerShell 或 PowerShell 7。
- 使用 Visual Studio 时，安装 .NET Framework 4.8 开发工具。

源码使用 C# 和 Windows Forms，图形和托盘功能调用 Windows API。构建脚本使用系统 .NET Framework 编译器，程序集依赖均来自 .NET Framework 和 Windows。

## 使用编译脚本

```powershell
git clone https://github.com/Hawkawk/PurifierControl.git
cd PurifierControl
.\build.ps1
```

默认输出为 `dist\PurifierControl.exe`，可指定其他输出目录。

```powershell
.\build.ps1 -OutputDirectory .\artifacts
```

脚本通过明确的文件列表编译，打包程序图标、应用清单和 DPI 配置。输出的 EXE 可以单独运行，用户设置在首次运行时保存到 AppData。

## 使用 Visual Studio

打开根目录的 `PurifierControl.csproj`，选择 `Release | AnyCPU`，执行生成。

也可以在 Visual Studio Developer PowerShell 中执行

```powershell
msbuild .\PurifierControl.csproj /p:Configuration=Release
```

输出为 `bin\Release\PurifierControl.exe`。若提示目标框架引用程序集缺失，请安装 .NET Framework 4.8 Developer Pack，或使用前面的编译脚本。

## GitHub Actions

仓库包含 Windows 构建工作流。推送到 `main` 或创建 Pull Request 时，会执行 `build.ps1`，并上传编译产物。

在 Actions 页面打开一次成功的构建，可下载 `PurifierControl-windows` artifact。Artifact 的可用期取决于仓库保留设置。

## 运行参数

| 参数 | 行为 |
| --- | --- |
| 无参数 | 打开面板 |
| `--tray` | 启动后收进托盘 |
| `--windows-startup` | 启动后收进托盘，并执行已启用的开机联动 |

## 修改后检查

1. 运行 `build.ps1` 确认编译通过。
2. 从托盘退出之前运行的实例，再运行新产物。
3. 检查主面板、设置、预设编辑和取消保存。
4. 设备协议改动需要用相应型号实机验证。

关机联动的完整验证需要一次用户主动进行的 Windows 正常关机。桌面调试时可以验证消息处理和请求模拟，并记录实机测试范围。
