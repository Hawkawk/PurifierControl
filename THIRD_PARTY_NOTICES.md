# 来源与许可

PurifierControl 为 Windows 桌面实现，使用 C#、Windows Forms 和 Windows 系统组件。源码中的米家登录和云端传输逻辑参考了以下项目，并针对本工具进行了 C# 实现和修改。

- **mijia-api / mijiaAPI**，Do1e 及贡献者，GPL-3.0。参考二维码登录、米家云端接口、随机数及签名／RC4 传输流程。 [项目](https://github.com/Do1e/mijia-api) · [许可证](https://github.com/Do1e/mijia-api/blob/main/LICENSE)
- **MiHome-Windows**，huanyuejue 及贡献者，GPL-3.0。最初的设备接入与本地数据迁移参考来源。 [项目](https://github.com/huanyuejue/MiHome-Windows) · [许可证](https://github.com/huanyuejue/MiHome-Windows/blob/main/LICENSE)
- **MIoT Spec** 提供设备公开属性规格，本工具在识别设备时读取规格接口。 [规格服务](https://miot-spec.org/)

本项目的托盘、预设编辑、全局快捷键、主题、Windows 开关机处理和本地数据保存使用 Windows API 与 .NET Framework 实现。Logo 随源码提供，Emoji 通过系统字体渲染。

Copyright (C) 2026 PurifierControl contributors.

This program is free software. You can redistribute it and/or modify it under the terms of the GNU General Public License, version 3, as published by the Free Software Foundation.

This program is distributed in the hope that it will be useful, but WITHOUT ANY WARRANTY, including the implied warranties of MERCHANTABILITY or FITNESS FOR A PARTICULAR PURPOSE. See LICENSE for details.
