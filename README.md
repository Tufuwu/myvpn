# myvpn · 我的vpn

<img src="myvpn.png" width="96" alt="myvpn icon">

一个轻量的 Windows VPN 管理界面，使用 C# / WinForms 和 .NET Framework 实现。界面采用低饱和蓝灰配色、透明猫咪图标，以及随窗口大小调整的紧凑布局。

## 功能

- 连接、断开已有的 sing-box VPN 计划任务。
- 实时上传和下载速度、按月保存的本机累计流量。
- 手动读取服务器月度出站流量快照。
- 点击延迟数值测试服务器 RTT：复用同一条已认证 SSH 连接，预热后测量五次小数据回显，不计连接和认证耗时。
- 设置页控制登录自启，并查看本机每月记录。
- 窗口可缩放，单实例按桌面隔离，托盘单击可恢复窗口。

## 构建

支持 Windows 10/11，需要 .NET Framework 4.8。无需下载第三方 NuGet 包。

```powershell
powershell -NoProfile -ExecutionPolicy Bypass -File .\build.ps1 -RunTests
```

输出为 `bin\MyVpn.exe`。也可以通过 Visual Studio / MSBuild 打开 `MyVpn.csproj` 构建。

可选的本地窗口缩放检查：

```powershell
.\bin\MyVpn.exe --layout-selftest "$PWD\bin\layout-test.txt"
```

## 运行前提

管理界面连接已有 VPN 环境。`deployment/` 保存配套的客户端控制脚本、服务端服务单元和脱敏配置示例。sing-box 与 Hysteria 二进制由部署时另行安装。

1. 已存在 `SG-DirectVPN` 任务，用于启动/停止 VPN；停止任务时应完整退出核心进程。
2. sing-box Clash API 仅监听 `127.0.0.1:17909`，并设置随机口令。
3. `C:\ProgramData\SG-VPN-App\settings.json` 包含本机 API 口令，例如 `{"secret":"YOUR_LOCAL_API_SECRET"}`。此文件应只允许管理员和 SYSTEM 读取。
4. 复制 `client.example.json` 到同目录并命名为 `client.json`，填写自己的服务器地址、SSH 用户和 sing-box 路径。
5. 现有 SSH 私钥保留在用户自己的 `.ssh` 目录。首次使用前应单独核实服务器主机密钥并写入 `known_hosts`；应用始终进行严格主机密钥检查。

`SshIdentityPath` 留空时使用当前用户的 `~/.ssh/id_ed25519`。可以指定其他本地路径，不要将密钥放入仓库。

管理员可以运行安装脚本注册界面和采集任务：

```powershell
powershell -NoProfile -ExecutionPolicy Bypass -File .\Install.ps1
```

安装器不创建或修改 VPN 核心配置，要求上面的现有环境先准备好。

## 服务器流量接口

查询命令固定为 `/usr/local/sbin/wg-monthly-quota status`，应返回 JSON：

```json
{"month":"2026-11","timezone":"Asia/Shanghai","used_bytes":0,"limit_bytes":500000000000}
```

这是服务器整机出站计数快照，并非云厂商账单，也不是本机上传与下载的合计。本机流量从启用采集起累计，无法补回此前没有记录的数据。月份按 `Asia/Shanghai` 划分。

服务器计数工具与服务单元位于 `deployment/server/`。个人服务器地址、口令及运行记录保存在本地配置中。建议为统计读取配置最小权限的专用 SSH 身份。

## 文件

- `VpnApp.cs`：界面、后台采集、SSH 查询和 RTT 测试。
- `Install.ps1`：注册后台采集、登录自启和桌面快捷方式。
- `PackIcon.cs`：透明多尺寸 ICO 打包工具。
- `myvpn.png` / `myvpn.ico`：AI 生成的猫咪图标及 Windows 图标资源。

关闭界面不会断开 VPN，也不会停止后台采集。设置页的“开机自启”只控制窗口是否随登录打开。运行配置、累计流量、服务器快照、日志、密钥和构建产物均由 `.gitignore` 排除。

## 配套部署代码

参见 [deployment/README.md](deployment/README.md)，其中包含当前 Windows VPN 核心控制脚本、Hysteria2 服务配置示例和服务器月度配额代码。
