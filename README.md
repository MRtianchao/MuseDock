# Muse Dock

**Windows 上的 Muse 多账号管理与启动工具。** 为每个账号保留独立的本地配置，切换时自动退出并重新启动 Microsoft Store 版 Muse。

A Windows profile switcher and launcher for Muse from Meta. Each profile has its own local app data and optional HTTP or SOCKS5 proxy. Sign in through the official Muse app.

![Muse Dock 主界面，使用模拟账号](docs/dashboard.png)

## 功能

- **切换账号**　添加本地别名，按别名或备注搜索，归档和恢复不常用的账号。
- **管理启动**　启动、唤起或重启 Muse。确认一次后可选择以后直接切换。
- **网络设置**　首次使用跟随 Windows 系统设置。可按账号指定 HTTP 或 SOCKS5 代理，检测出口 IP、国家或地区与延迟。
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

### SOCKS5 与出口检测

1. 在“代理与设置”里选择全局网络，或在账号右侧点“编辑”，选择 **SOCKS5**，为该账号单独绑定线路。选择“默认”会继承全局配置，“系统”则跟随 Windows。
2. 输入主机和端口，例如 `proxy.example.com:1080`。用户名和密码分别填写。免认证节点请将两项都留空。更换节点地址会清空旧凭据，避免把密码交给其他节点。
3. 点击“检测出口”，通过所选线路访问 https://api.country.is/ 。检测返回本次请求的公网 IP、国家或地区和 HTTPS 请求总耗时，包含代理连接、握手和服务响应时间。它不是 ICMP ping，IP 地理数据也可能不准确。检测结果不写入账号配置。账号列表中的“检测出口”使用已保存的设置，无需切换账号。
4. 保存后，从 Muse Dock 启动或重启 Muse。切换前先检查 SOCKS5 协商及认证。启用 S5 时，Muse Dock 在随机本机回环端口提供 HTTP 转发，关闭管理窗口会最小化。退出 Muse 后会释放端口。请勿在转发时强制退出管理工具。

支持 HTTP 和 SOCKS5 上游的主机名或 IPv4 地址。HTTP 上游不支持认证。SOCKS5 支持 TCP、远程域名解析和用户名密码认证，不转发 UDP。凭据由 Windows DPAPI 当前用户保护，不随地址显示。SOCKS5 本身不加密认证数据，请使用可信代理和网络。请勿将索引或备份文件分享给他人。

检测针对所选网络配置，不能证明 Muse 的每个请求都经过该线路。内嵌页面、外部浏览器或单独的网络组件可能沿用系统设置。工具不修改系统代理，不保证不同代理具有不同出口。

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
