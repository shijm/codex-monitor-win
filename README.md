# Codex Monitor for Windows

一个用于 Windows 通知区域的 Codex 账号与用量监控工具。它会读取本机 Codex 配置，展示多个账号的用量、订阅信息和当前账号状态，并提供账号切换、刷新、登录和删除等操作。

> 本项目是基于 [wangxutech/codex-monitor-macos](https://github.com/wangxutech/codex-monitor-macos) 项目开发的 Windows 版本。感谢原项目提供的思路与基础设计。

## 功能

- Windows 通知区域图标，左键打开主界面，右键打开快捷菜单。
- 自动读取 `%USERPROFILE%\.codex` 中的 Codex 账号信息。
- 展示账号用量，包括 5 小时额度和每周额度。
- 支持多账号筛选、刷新、切换和删除。
- 支持调用官方 `codex login` 添加账号。
- 切换账号后提示是否立即重启 Codex。
- 提供 `win-x64` 单文件发布配置，方便分发给普通用户。

## 运行要求

项目基于 WPF 和 `.NET 9`：

- Windows 10 / Windows 11
- x64 架构
- 如果使用自包含单文件发布版本，用户不需要安装 .NET Runtime。
- 如果直接运行框架依赖版本，需要安装 `.NET 9 Desktop Runtime`。

## 开发环境

- Visual Studio 2022
- .NET 9 SDK
- Windows 桌面开发工作负载

## 构建

普通 Release 构建：

```powershell
dotnet build .\CodexMonitorWin\CodexMonitorWin.csproj -c Release
```

## 发布单文件 exe

项目已经包含发布配置：

```text
CodexMonitorWin\Properties\PublishProfiles\SingleExeWinX64.pubxml
```

命令行发布：

```powershell
dotnet publish .\CodexMonitorWin\CodexMonitorWin.csproj -p:PublishProfile=SingleExeWinX64
```

发布后的单文件程序位于：

```text
CodexMonitorWin\bin\Release\single-exe\CodexMonitor.exe
```

也可以在 Visual Studio 中右键项目，选择“发布”，使用 `SingleExeWinX64` 配置。

## 说明

本工具只读取本机 Codex 配置，并在本机保存账号索引与用量缓存。请不要将 `%USERPROFILE%\.codex` 中的真实认证文件提交到公开仓库。
