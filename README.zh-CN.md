# BootDelta

[English](README.md) · Windows x64 · C# / WPF · MIT

**重启后，哪些开机设置变了？** BootDelta 把“允许怎样启动”和“这次有没有运行”分开显示，帮助你核查一次重启、软件更新或后台精简的结果。应用只读取 Windows 状态，不会启停服务、修改注册表或执行计划任务。

![使用虚构数据展示配置和状态的差别](docs/comparison-zh.png)

例如，图中的 Atlas Sync 从自动改成了手动，但此刻仍在运行。另一个示例 Cedar Print 从停止变成了运行，启动方式一直是手动。前者会出现在“配置变化”中，后者归入“仅状态变化”。图中均为虚构数据。

## 本地运行

适用于 64 位 Windows 10 或 11，需要 .NET Framework 4.8 或更高版本。构建使用 Windows 自带的 .NET Framework 编译器，无需安装 Visual Studio 或第三方依赖。

下载并解压源码，或使用 Git 克隆仓库。查看并双击 **build.cmd**，编译器会生成 **dist\\BootDelta.exe**。这个构建入口无需 PowerShell。要先看虚构示例，可以在项目目录的终端运行以下命令。

```powershell
.\dist\BootDelta.exe --demo
```

示例模式只加载虚构数据。直接双击 `dist\BootDelta.exe` 即可查看本机情况。程序是未签名的便携版，仓库中只提供源码、测试和示例图。

## 核查一次重启

1. 重启或更新软件前打开程序，点击 **保存快照**，选择本机私有目录和新文件名。
2. 重启后，用同一个 Windows 账号打开程序。点击 **对比快照**，选中上一步保存的 `.bootdelta.json` 文件。程序会重新读取本机状态。
3. 查看 **配置变化** 中的新增、移除和修改记录，再查看 **仅状态变化**。可以搜索软件名，点击某一行查看详情。
4. **刷新** 保留基准快照。**退出对比** 返回当前清单。

界面按本地时间显示采集时间，并提示两次系统启动时间是否相同。程序不采集设备序列号，也不会验证两个文件是否来自同一台电脑，请保持电脑、登录账号和权限级别一致。

## 0.1.0 的核查范围

| 来源 | 核查内容 | 边界 |
| --- | --- | --- |
| 服务 | 启动方式、延迟启动、运行状态 | 按用户创建的服务会按模板合并。多个实例不一致时显示提示。未采集驱动。 |
| 计划任务 | 任务开关、触发类型与开关、起始时间、按天间隔、重复间隔，以及本次开机后是否有运行记录 | 包括能读取的隐藏任务，跳过系统目录 `\Microsoft\Windows`。不比较执行程序、参数、重复结束条件和周月日历细节。有运行记录不代表执行成功。 |
| 登录项 | 当前用户和本机 Run 注册项，包括本机 32 位条目，及 StartupApproved 标记 | 标记供参考，以 Windows 设置为准。未覆盖 RunOnce、启动文件夹及打包应用，也不推断对应进程是否在运行。 |

如果某一类来源报告读取失败，缺失项目会标为“待核实”。系统也可能静默隐藏条目。对比结果只反映表格中列出的字段，不用于判断软件是否安全或电脑提速多少。

## 隐私与测试

程序不会联网、上传数据、注册开机启动或常驻监控。只有点击保存才会写入快照。快照为明文 JSON，含软件名称、任务名称和目录、规则摘要、时间及用于匹配的稳定标识。已遮盖部分标识，但自定义名称仍可能包含个人信息。**请勿公开真实快照。** 当前支持格式版本 1，最大 16 MiB，不覆盖已有文件。

开发时可在 PowerShell 7 中按本机正常脚本策略运行 `.\build.ps1 -Test`，使用虚构数据测试对比、文件读写和界面交互。如需测试本机采集与对比，可在本地运行以下命令。每次生成独立的私有测试快照。

```powershell
.\build.ps1 -Test -LocalCapture "$env:TEMP\BootDelta-$([guid]::NewGuid()).bootdelta.json"
```

反馈问题时，请说明 Windows 版本、预期结果和虚构的复现示例。请勿上传真实软件清单、快照或系统日志。欢迎提交改进，保持只读设计，并为对比逻辑的修复补充可复现的测试。

## 实现依据

采集使用 [Win32_Service](https://learn.microsoft.com/en-us/windows/win32/cimwin32prov/win32-service)、[任务计划程序](https://learn.microsoft.com/en-us/windows/win32/taskschd/taskfolder-gettasks) 和 [Run 注册项](https://learn.microsoft.com/en-us/windows/win32/setupapi/run-and-runonce-registry-keys)。由于[按用户创建的服务](https://learn.microsoft.com/zh-cn/windows/application-management/per-user-services-in-windows)名称可能随登录变化，程序会先检查服务类型，再合并动态后缀。

[MIT 许可证](LICENSE)
