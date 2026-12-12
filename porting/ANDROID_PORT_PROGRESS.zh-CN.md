# Android 移植进度

## 第一轮代码改造

已新增独立项目 `src/ScriptManager.Android`，采用 Avalonia Android，目标框架 `net10.0-android`，优先发布 `android-arm64`。项目从原始 `scripts/*.json` 直接嵌入资源，因此内置项目目录与 Windows 原工程保持同源。

当前完成：项目目录读取、搜索、分类筛选、详情展示、兼容性说明、打开项目主页、Android APK GitHub Actions 工作流。

当前未完成：实际 APK 编译验证、下载/更新、文件管理、Android 原生安装引导、远程 Windows Agent。

## 构建验证限制

本次执行容器没有安装 `dotnet` SDK，因此无法在本地完成 NuGet 还原和 Android 编译。请使用仓库 GitHub Actions 中的 `Android APK` 工作流执行真实构建；构建日志是确认 Avalonia/Android SDK 兼容性的依据。

## 平台边界

不得在 Android 端调用原 `ScriptManager.Win32`、Windows 子会话或 Windows Agent 启动逻辑。原 Windows 项目文件保持不变。Android 端只显示平台兼容信息，不会执行 Windows 可执行文件。
