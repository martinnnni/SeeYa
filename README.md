# See Ya

See Ya 是一个 Windows 桌面网络信息小组件。界面为半透明深色科技风格，可拖动并记住位置。右侧滚动条已隐藏，仍可用鼠标滚轮浏览内容。

## 功能

- 每 5 秒检测直连、系统代理和自定义 HTTP 代理出口的 IPv4 / IPv6，并显示国家旗帜、地区、运营商及 ASN。
- 展示本机网络接口、DNS、网关和 MAC 地址；支持手动测试实际 DNS 解析器。
- 使用 Windows 系统定位显示坐标及最近城市。该位置可能来自 Wi-Fi 等来源，不保证由 GPS 卫星提供。
- 显示世界昼夜地图与城市时间，支持托盘运行和登录后自动启动。

## 构建

需要 Windows 和 .NET 10 SDK：

```powershell
dotnet build NetAtlas.csproj -c Release
dotnet publish NetAtlas.csproj -c Release -r win-x64 --self-contained true -p:PublishSingleFile=true -p:EnableCompressionInSingleFile=true -o publish
```

发布后的 `SeeYa.exe` 可以改名为 `See Ya.exe`。请将 `flags`、`cities.geojson`、`land.geojson` 和发布目录中的原生依赖文件保留在程序旁边。代理密码只存放在本机 Windows 凭据库，其他设置位于 `%LOCALAPPDATA%\NetAtlas\settings.json`。

## 数据来源

- 公网 IP：[ipify](https://www.ipify.org/)
- IP 地理信息：[ipwho.is](https://ipwho.is/)
- DNS 探测：[dnsleak.dev](https://dnsleak.dev/)
- 地图及城市数据：[Natural Earth](https://www.naturalearthdata.com/)
- 国旗：[flag-icons](https://github.com/lipis/flag-icons)，MIT 许可，见 `flags/LICENSE`

“直连”仅绕过应用层代理，仍可能经过 VPN 或系统路由。公网 IP 地理位置是网络推断，不等同于设备定位。
