# Muse Dock

Windows 上的 **Muse 多账号管理与启动工具**。每个账号可以保留自己的本地配置和代理。切换前就能检查目标线路的出口 IP、国家或地区和请求耗时。

**[下载 v1.2.0 · Windows x64 单文件版](https://github.com/MRtianchao/MuseDock/releases/download/v1.2.0/MuseDock-v1.2.0-win-x64.exe)**　·　[更新说明](https://github.com/MRtianchao/MuseDock/releases/tag/v1.2.0)　·　[SHA-256 校验文件](https://github.com/MRtianchao/MuseDock/releases/download/v1.2.0/SHA256SUMS.txt)　·　[全部版本](https://github.com/MRtianchao/MuseDock/releases)

A Windows launcher for Muse from Meta with separate local profiles, per-account HTTP or SOCKS5 proxies, and exit IP checks.

![Muse Dock 主界面，展示模拟账号、独立代理和检测出口按钮](docs/dashboard.png)

## 下载与升级

运行需要 Windows x64、.NET Framework 4.8、Windows PowerShell 5.1，以及已安装并启动过的 [Microsoft Store 版 Muse](https://apps.microsoft.com/detail/9ppfk9b2fp5m)。

- **首次使用**　下载上方 EXE，放到固定目录后双击运行，无需编译。若下载的是 GitHub 自动生成的 Source code 压缩包，请回到发布页，选择文件名以 `.exe` 结尾的附件。
- **从旧版升级**　保存工作，完全退出 Muse 和 Muse Dock，包括托盘进程。将新版重命名为 `MuseDock.exe`，替换旧程序即可保留原来的快捷方式。无需删除账号资料。
- **校验下载**　程序未签名。可在下载目录打开 PowerShell，运行下面的命令，将结果与上方校验文件比对。

```powershell
Get-FileHash .\MuseDock-v1.2.0-win-x64.exe -Algorithm SHA256
```

## v1.2.0 · 系统托盘

点击 **×** 后，Muse Dock 默认隐藏到 Windows 通知区域。找不到图标时，点击任务栏右侧的 **∧** 查看隐藏图标。

| 操作 | 效果 |
| --- | --- |
| 双击托盘图标或再次启动 Muse Dock | 恢复原窗口，不重复启动 |
| 右键 → 启动 / 唤起 Muse | 使用当前账号打开 Muse |
| 右键 → 切换账号 | 选择未归档的账号，沿用主界面的切换确认设置 |
| 右键 → 代理与设置 | 调整代理或关闭行为 |
| 右键 → 退出 Muse Dock | 完全退出管理工具。若正在转发 SOCKS5，会先提示断开连接 |

偏好直接退出时，打开「代理与设置」，取消勾选「点击 × 隐藏到系统托盘」并保存。普通最小化仍会保留任务栏按钮。切换账号期间请等操作完成后再退出。如果托盘菜单暂不可用，先恢复窗口，完成或取消正在编辑的表单。

后台通过进程退出事件释放转发端口，取消定时扫描。隐藏窗口时会释放账号列表控件，恢复时重新加载。

## 第一次切换账号

1. 用第一个账号登录官方 Muse，再打开 Muse Dock。现有配置会显示为「主账号」，可点「编辑」修改别名和备注。
2. 等手头的任务结束，点击「添加账号」，填写别名，选择「添加并切换」。
3. 在官方 Muse 窗口登录第二个账号。如果浏览器自动选择了之前的账号，请在授权页面核对身份。
4. 返回 Muse Dock，点击目标账号旁的「切换并启动」。需要一键切换时，可在「代理与设置」中关闭切换确认。

> **切换会退出并重新启动 Muse。** 同一时间只运行一个账号，未完成的任务可能中断。切换过程中不要从其他入口打开 Muse。登录状态过期后仍需重新验证。

账号列表支持按别名和备注搜索。暂时不用的账号可以归档，之后从「已归档」恢复，原有资料仍会保留。

## 为每个账号设置代理

在「代理与设置」中设置全局默认值。要为某个账号单独指定线路，点击该账号右侧的「编辑」。

| 选项 | 适用场景 |
| --- | --- |
| 默认 | 继承 Muse Dock 的全局设置 |
| 系统 | 跟随 Windows 网络设置，系统已开代理时也可能走代理 |
| HTTP | 填写主机和端口，暂不支持用户名密码认证 |
| SOCKS5 | 填写主机和端口，例如 `proxy.example.com:1080`。需要认证时分别填写用户名和密码，免认证时两项都留空 |

![SOCKS5 账号配置示例，使用示例域名，未填写凭据](docs/socks5.png)

**先检测，再保存。** 编辑页中的「检测出口」使用当前输入的设置。账号列表中的同名按钮使用已保存的设置，无需切换账号。保存后，请从 Muse Dock 启动或重启 Muse，让新设置生效。

### 如何看检测结果

- 点击检测后，工具会通过所选配置访问 [country.is](https://country.is/)。服务会看到该请求的公网出口 IP。地区根据 IP 估算，结果不写入账号配置。
- 毫秒数表示一次 HTTPS 请求的总耗时，包含连接、握手和服务响应。两个账号显示相同 IP 时，先检查是否都选了「默认」，再确认代理商是否分配了相同出口。
- 检测结果只代表这次请求。工具不修改系统代理，内嵌页面及外部登录浏览器可能沿用系统设置。

### SOCKS5 使用提醒

- 启动前会检查 SOCKS5 协商和认证。更换节点地址会清空输入框中的旧凭据，请重新填写。
- 支持 TCP 和远程域名解析，不转发 UDP。隐藏到托盘后转发继续。退出 Muse 后会释放端口，Muse Dock 仍可从托盘打开。
- 本机转发端口只监听回环地址，同机其他进程仍可能使用它。用户名和密码由 Windows 当前用户的 DPAPI 加密保存。SOCKS5 用户名密码认证本身不加密传输，请使用可信代理和网络。

## 本地资料与异常恢复

| 位置 | 内容 |
| --- | --- |
| `%LOCALAPPDATA%\Packages\Facebook.Muse_8xx8rvfyw5nnt\LocalState` | 当前账号正在使用的 Muse 资料 |
| `%LOCALAPPDATA%\MuseDock\Profiles` | 其他账号暂存的本地资料 |
| `%LOCALAPPDATA%\MuseDock\accounts.json` | 账号别名、代理配置和切换记录 |

切换时，工具先记录要移动的文件和目录，再移动本地资料。遇到错误会尝试回滚。如果切换中断，请先完全退出 Muse，再打开 Muse Dock 按提示恢复。**不要清空、覆盖或合并这些目录。** 停用工具前请先切回希望保留在 Muse 中的账号。

代理凭据的加密不覆盖整个 Muse 资料目录。外部浏览器、Windows 凭据、系统权限和云端会话也不在本地配置的隔离范围内。反馈问题前请阅读[安全与隐私说明](SECURITY.md)，不要上传真实账号资料或未打码的截图。

## 从源码构建与测试

在仓库根目录打开 PowerShell。构建使用系统自带的 C# 编译器，无需下载 NuGet 依赖。

```powershell
.\build.ps1
.\build.ps1 -Test
.\Check.exe
```

测试使用模拟账号和本机临时代理，覆盖资料隔离、中断恢复、代理认证与转发。测试数据放在新建的 `sandbox-*` 目录中，界面预览图生成在仓库根目录。修改切换逻辑时请补充相应的故障恢复测试。

已在 Windows 10 22H2 和 Muse 6.31.0.0 上测试主账号与空白配置之间的往返切换。尚未验证两个真实账号的长期登录保持。Muse 更新可能改变本地存储结构。

可选用 Python 3 在根目录执行 `python docs/generate-icon.py` 重新生成项目图标。

## 致谢与许可

账号管理流程参考 [Cockpit Tools](https://github.com/jlcodes99/cockpit-tools)。Muse Dock 为独立第三方项目，与 Meta 和 Cockpit Tools 没有隶属关系。仓库不含 Muse 客户端或官方图标。

[MIT License](LICENSE) · Copyright © 2026 Muse Dock contributors
