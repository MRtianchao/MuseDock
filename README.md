# Muse Dock

**Windows 上的 Muse 多账号管理与启动工具。** 为每个账号保留独立的本地配置，切换时自动退出并重新启动 Microsoft Store 版 Muse。

A Windows profile switcher and launcher for Muse from Meta. Each profile has its own local app data and optional HTTP proxy. Sign in through the official Muse app.

![Muse Dock 主界面，使用模拟账号](docs/dashboard.png)

## 功能

- **切换账号**　添加本地别名，按别名或备注搜索，归档和恢复不常用的账号。
- **管理启动**　启动、唤起或重启 Muse。确认一次后可选择以后直接切换。
- **网络设置**　首次使用跟随 Windows 系统设置。可设置默认 HTTP 代理，也可给单个账号单独指定代理并测试端口。
- **中断恢复**　移动资料前保存切换记录。失败时尝试回滚，遇到同名文件或资料缺失时停止操作。

## 运行环境

Windows x64、.NET Framework 4.8、Windows PowerShell 5.1。使用应用需要安装并首次运行 Microsoft Store 版 Muse。编译及模拟测试不依赖已登录的 Muse 账号。

开发时在 Windows 10 22H2 与 Muse 6.31.0.0 上测试过主账号与空白配置的往返切换。未验证两个真实账号的长期登录保持。Muse 更新可能改变本地存储结构。

## 从源码构建

在仓库根目录打开 PowerShell，执行以下命令。

```powershell
.\build.ps1
.\MuseDock.exe
```

构建使用系统自带的 C# 编译器，无需下载 NuGet 依赖。生成的本地程序未签名。

## 第一次切换

1. 先在 Muse 中登录第一个账号，再启动 Muse Dock。已有资料会对应“主账号”，可自行修改别名。
2. 点击“添加账号”，填写别名，选择“添加并切换”。先保存工作，确认当前没有正在执行的任务。
3. 在 Muse 官方窗口中登录另一个账号。浏览器若自动选择了之前的账号，请在授权页面核对身份。
4. 点击目标账号旁的“切换并启动”即可返回。不同账号不能同时运行。若需一键操作，可在“代理与设置”中关闭切换确认。

**切换时工具会关闭 Muse，并可能结束残留的托盘进程和浏览器桥接进程。** 这可能中断任务。不要在切换过程中从其他入口启动 Muse。

## 资料与代理

| 位置 | 用途 |
| --- | --- |
| `%LOCALAPPDATA%\Packages\Facebook.Muse_8xx8rvfyw5nnt\LocalState` | 当前账号正在使用的资料 |
| `%LOCALAPPDATA%\MuseDock\Profiles` | 暂未使用的账号资料 |
| `%LOCALAPPDATA%\MuseDock\accounts.json` | 本地别名、代理设置及切换记录 |

工具在同一台电脑上移动本地资料，保留 Muse 自己的登录状态。资料可能包含敏感信息，工具未额外加密。Windows 凭据、外部浏览器、系统权限和云端会话不在此隔离范围内。不要分享这些目录。

如遇异常中断，先完全退出 Muse，打开 Muse Dock 按提示恢复。切勿直接清空资料目录。停用工具前请先切回希望保留在 Muse 中的账号。更多内容见[安全说明](SECURITY.md)。

HTTP 代理支持主机名或 IPv4 和端口，不支持携带密码的 URL 或 SOCKS。修改代理后需要重启 Muse。端口测试只检查 TCP 可达性。内嵌页面和外部登录浏览器可能使用系统网络设置。工具不修改系统代理。

## 测试与贡献

```powershell
.\build.ps1 -Test
.\Check.exe
```

测试在新建的 `sandbox-*` 目录内运行，使用模拟账号，覆盖目录隔离、故障回滚、中断恢复、代理输入和账号搜索。预览图生成在仓库根目录。修改切换逻辑时，请补充相应的故障恢复测试。

图标由项目自行绘制。可选用 Python 3 在根目录执行 `python docs/generate-icon.py` 重新生成。

## 致谢与许可

账号列表与切换流程参考 [Cockpit Tools](https://github.com/jlcodes99/cockpit-tools)。Muse Dock 是独立第三方项目，与 Meta 和 Cockpit Tools 没有隶属关系。仓库不含 Muse 客户端或官方图标。

[MIT License](LICENSE) · Copyright © 2026 Muse Dock contributors
