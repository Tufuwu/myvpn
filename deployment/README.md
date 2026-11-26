# VPN 配套代码

本目录保存与“我的vpn”界面配套的当前部署代码快照。客户端使用 sing-box 的 Hysteria2 出站，通过 TUN 接管流量，连接自建服务器。

## Windows 客户端

- `client/control.ps1` 提供连接、断开与串行操作控制。
- `client/start.ps1` 启动本地 sing-box 核心。
- `client/SG-DirectVPN.example.xml` 保存核心计划任务的参考定义。
- `client/sing-box.example.json` 是已脱敏的核心配置，包含 TUN、DNS 与本机流量查询 API。
- `client/settings.example.json` 对应界面后台采集使用的 API 口令配置。

配置示例中的 `198.51.100.10` 是文档示例地址。部署时填写实际服务器地址、认证口令及服务器证书，并将配置保存为 `C:\ProgramData\SG-REALITY\sing-box.json`。证书路径示例为同目录的 `server.crt`，客户端会验证服务器证书。

准备对应版本的 sing-box 后，按实际路径导入核心任务定义。将核心脚本、二进制和配置的写入权限授予管理员与 SYSTEM，并给使用者授予任务的读取、执行权限。随后按照项目根目录的说明构建界面、配置 `client.json` 和本地 API 口令，再运行 `Install.ps1`。

`sing-box.example.json` 和 `settings.example.json` 中的 `CHANGE_ME_LOCAL_API_SECRET` 需要替换成同一个随机口令。`settings.json` 放在 `C:\ProgramData\SG-VPN-App`，由 SYSTEM 后台采集任务读取。

## Linux 服务端

- `server/hysteria.example.yaml` 是 Hysteria2 服务配置示例。
- `server/hysteria-sg.service` 启动 Hysteria2，并依赖月度配额服务。
- `server/wg-monthly-quota` 保存并恢复月度配额状态，使用 nftables 约束出站流量，提供界面查询所需的 `status` JSON。
- `server/wg-monthly-quota*.service` 与 `*.timer` 保存对应的系统服务和定时器。
- `server/wg-quick-monthly-quota.conf` 对应备用 WireGuard 服务的 `wg-quick@wg0.service.d/monthly-quota.conf` 配额检查配置。

这些文件使用当前环境的路径与账户约定，包括 `xray-vpn` 服务账户、`eth0` 外网接口和 `wg0` 备用接口。迁移前应核对实际账户 UID、网卡名称和证书路径。配额脚本中用于 Hysteria2 的服务账户 UID 当前为 `997`，新服务器需要按 `id -u xray-vpn` 的结果调整。

服务端需要安装 Hysteria2、Python 3、nftables，以及脚本所调用的系统工具。将实际配置保存为 `/etc/xray/hysteria.yaml`，准备配置中指定的证书和私钥，放行相应 UDP 端口，再安装服务单元及定时器。服务端与客户端的认证口令需要一致。

## 本地配置与凭据

实际认证口令、本机 API 口令、SSH 密钥、TLS 私钥、运行日志和流量记录由部署机器自行保存。仓库中的示例用于填写各自环境的配置。
