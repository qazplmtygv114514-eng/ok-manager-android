# OK-Manager Android 移植审查

## 审查结论

当前仓库不能直接发布 Android APK。原工程是 Windows 桌面自动化管理器，不是跨平台脚本执行器。不能通过把 `net10.0-windows` 改成 `net10.0-android` 就完成移植；这样会在编译阶段或运行阶段遇到平台 API 缺失，而且即使界面启动，核心自动化能力也无法按原样工作。

本文件是对上传源码的移植审查，不代表已完成 Android 版本，也不代表已生成 APK。

## 源码确认的技术基线

- UI：C# / .NET 10 / Avalonia 12.2.0 / MVVM。
- 桌面项目：`src/ScriptManager.App/ScriptManager.App.csproj`，目标框架 `net10.0-windows`，平台限定 x64，输出类型 `WinExe`。
- Agent：`src/ScriptManager.Agent/ScriptManager.Agent.csproj`，目标框架 `net10.0-windows10.0.19041.0`，平台限定 x64。
- Core：`src/ScriptManager.Core/ScriptManager.Core.csproj`，当前目标框架也是 `net10.0-windows`。
- Win32：`src/ScriptManager.Win32/ScriptManager.Win32.csproj`，启用了 Windows Forms，并包含 Windows 专用实现。
- 仓库要求 Windows 10/11 x64 与 .NET 10 SDK；`global.json` 固定 SDK 10.0.404。

## 必须拆分或重写的 Windows 能力

| 现有能力 | Android 可移植性 | 移植方向 |
|---|---|---|
| Avalonia 桌面 UI | 可移植，但需 Android 平台启动入口和触屏适配 | 单独建立 Android 前端，复用可移植 ViewModel/业务逻辑 |
| GitHub Release 查询、下载 | 可移植 | 使用 HTTPS API；增加断点续传、网络错误与权限处理 |
| ZIP/7z 解压 | 部分可移植 | 保留安全解压逻辑，适配 Android 应用私有目录与 SAF |
| 脚本项目 JSON 清单 | 可移植 | 增加平台字段、架构字段、安装方式与能力声明 |
| 启动 Windows `.exe` / `.bat` / `.cmd` / `.ps1` | 不可原生运行 | 不纳入 Android 本机执行；仅可作为远程 Windows 设备任务或标记为不兼容 |
| Windows 注册表发现游戏/模拟器 | 不可移植 | 使用 Android PackageManager 查询已安装应用；用户授权后通过 SAF 访问文件 |
| Windows 管理员/UAC | 不存在对应机制 | 删除管理员启动流程，改为 Android 运行时权限与用户授权 |
| Windows Job Object 进程树管理 | 不可移植 | 使用 Android 前台服务/WorkManager 管理应用自身任务；不能强制管理任意应用进程 |
| Windows 子会话、WTS、RDP、命名管道代理 | 不可移植 | 从 Android 本地版移除；如确有需要，另做远程 Windows Agent 协议 |
| Windows 窗口捕获、鼠标键盘注入、GPU 注册表设置 | 不可直接移植 | 只能使用 Android 公开 API；受系统版本、权限和应用沙箱严格限制 |
| Inno Setup / Windows 安装更新 | 不可移植 | APK/AAB 分发；应用内更新必须遵守 Android 安装来源与用户确认机制 |

## 推荐的 Android 产品边界

Android 版应作为“脚本项目目录与下载管理器”，而不是声称在手机上运行所有 Windows 自动化脚本。

第一阶段可实现：
1. 内置项目目录浏览、搜索、详情和兼容性标识。
2. GitHub Release 查询、下载进度、下载校验与文件管理。
3. Android APK 项目的安装引导（交由系统 Package Installer，并由用户确认）。
4. 支持 Android 的脚本/工具仅在明确声明兼容时启用；可选通过 Termux 等外部运行环境集成，但必须由用户安装并授权，不能假设系统自带。
5. 设置、日志、下载记录、语言与主题。

第二阶段再评估：
- 远程 Windows OK-Manager Agent：Android 负责查看队列、下发命令和接收状态，Windows 设备负责运行原有 `.exe`、子会话和桌面自动化。
- 对 Android 自动化工具的深度集成；必须逐个确认目标工具是否有 Android 版本、公开接口和合法可用的控制方式。

## 对现有代码的移植要求

1. 把 `ScriptManager.Core` 拆成真正的跨平台核心与 Windows 专用服务；核心项目目标框架改为 `net10.0`，不能继续引用 `Microsoft.Win32.Registry`、WindowsIdentity、Win32 P/Invoke 等平台实现。
2. 建立 `IPlatformProcessService`、`IAppDiscoveryService`、`IFileAccessService`、`IInstallerService`、`INotificationService` 等抽象，并分别提供 Windows 与 Android 实现。
3. 将 `ScriptManager.Win32` 从通用业务依赖中隔离。Android 项目不得引用它，也不得构建 `ScriptManager.Agent`。
4. 给每个脚本清单增加平台兼容性，例如 `platforms: ["windows-x64", "android-arm64"]`、`artifactType`、`installMethod`、`launchMode`。没有明确声明的旧项目默认仅 Windows，不能错误地显示为 Android 可运行。
5. 将应用更新、项目安装、文件访问、后台下载改为 Android 生命周期与权限模型；长时间下载使用合适的后台任务机制并显示通知。
6. 为触屏重做布局：窄屏单列、触控尺寸、系统返回键、状态栏/导航栏安全区、横竖屏适配。
7. 为 Android 建立独立测试矩阵：arm64-v8a、最低/目标 Android 版本、网络中断、存储授权撤销、安装来源限制、后台任务被系统回收等。

## 构建环境阻塞

本次执行环境没有安装 `dotnet` SDK，也没有 Android workload、Android SDK/Build Tools 或可用的 APK 签名配置。因此无法在此环境中编译、签名或验证 APK。不能把未编译的源码包伪称为 APK。

## 验收标准

- `net10.0-android` 独立项目可在干净环境 restore/build。
- 生成并签名 arm64-v8a APK；在真实 Android 设备安装启动。
- 不引用 Windows-only 项目或 P/Invoke。
- 下载、校验、文件授权、APK 安装引导、日志、设置均通过真机测试。
- Windows 原版仍能独立构建，原有 Windows 功能不回归。
- 不兼容 Windows 脚本明确标记，不允许在 Android 页面误导为可运行。
