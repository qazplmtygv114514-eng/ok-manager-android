# OK脚本管家 Android 客户端（移植第一阶段）

这是与原 Windows 客户端并行的 Android 原生目标，不会修改或替换 `ScriptManager.App`、`ScriptManager.Win32`、`ScriptManager.Agent`。

## 当前已实现

- 从原项目 `scripts/*.json` 自动读取内置项目目录，不复制维护第二份目录数据。
- 展示项目名称、说明、分类和下载源数量。
- 按名称及说明搜索，按分类筛选。
- 查看项目详情及 Android 兼容性提示。
- 调用 Android 系统打开项目主页。
- 面向 `android-arm64` 构建。

## 当前明确不支持

原版脚本包中的大量目标是 Windows `.exe`、`.bat`、`.ps1` 和 Windows 模拟器自动化。Android 客户端不会尝试在手机上执行这些 Windows 程序。Windows 子会话、Win32 进程注入/管理、Windows 管理员权限等能力仍由原 Windows 客户端负责。

## 构建

需要 .NET 10 SDK、Android workload 和 Android SDK：

```bash
dotnet workload install android
dotnet restore src/ScriptManager.Android/ScriptManager.Android.csproj
dotnet publish src/ScriptManager.Android/ScriptManager.Android.csproj -c Debug -f net10.0-android -r android-arm64 -p:AndroidPackageFormat=apk
```

GitHub Actions 工作流 `.github/workflows/android-apk.yml` 可通过 Actions 页面手动触发，生成可供测试安装的 Debug APK。正式发布应配置长期受控的 Android 签名密钥，不应使用临时调试密钥作为正式签名。

## 后续开发顺序

1. 接入 GitHub Releases / Mirror酱的 Android 友好下载流程，增加下载队列、进度、取消、校验和恢复。
2. 增加 Android 本地文件库、导入/导出和安装包安装引导。
3. 为确实存在 Android 版本的脚本建立独立平台元数据；不得把 Windows 包误标为 Android 包。
4. 定义 Windows Agent 远程协议，后续由手机端安全地查看/控制 Windows 端任务。
