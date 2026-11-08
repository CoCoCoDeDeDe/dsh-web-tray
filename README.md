# dsh-web-tray

在 Windows 任务栏/通知区域管理 WSL 里的 **dsh Web UI**：启动、停止、重启、查看日志、开机自启，不用一直占着一个终端窗口。

![DSH Web 菜单](docs/menu-preview.png)

## 功能

- **鲸鱼图标**：蓝色 = 运行中，灰色 = 已停止；多尺寸 ICO，按 Windows DPI 自动选择
- **现代菜单**：自绘圆角卡片、品牌蓝高亮、图标与文字视觉中心对齐、跟随浅色/深色主题
- **后台托管**：WSL 侧用 `setsid` 启动，关闭终端不影响 dsh web
- **双击打开**：双击托盘图标切到已打开的 DSH 窗口，没有则新开一个；服务未运行时先询问
- **自动重新认证**：打开 Web UI 时带上 dsh 的启动 token，cookie 过期也能恢复
- **两个独立自启开关**：
  - 托盘开机自启
  - dsh web 开机自启（独立 Startup 快捷方式，不依赖托盘）
- **桌面 + 开始菜单快捷方式**
- 单实例托盘；日志和 PID 在 `~/.local/state/dsh-web/`
- 托盘菜单支持：打开 Web UI、启动、停止、重启、查看日志、退出托盘

## 目录

```
dsh-web-tray/
├── src/
│   └── DshWebTray.cs          # 单文件 exe 源码（C# WinForms）
├── bin/
│   └── dsh-web                 # WSL 侧后台管理器
├── windows/                    # 旧版 PowerShell 托盘
│   ├── dsh-web-tray.ps1
│   ├── dsh-web-tray.vbs
│   ├── dsh-web-autostart.vbs
│   ├── install.ps1
│   ├── README.txt
│   └── icons/
│       ├── dsh-web-running.ico
│       └── dsh-web-stopped.ico
├── tools/
│   └── build-icons.js          # 从 dsh favicon 生成多尺寸 ICO
├── docs/
│   └── menu-preview.png
├── build.cmd                   # 调用系统 csc.exe 编译 exe
├── build.sh                    # WSL 里构建（自动暂存到 Windows 临时目录）
├── install.sh                  # 部署 PowerShell 版
└── README.md
```

## 环境要求

- Windows 10/11，Windows PowerShell 5.1
- WSL2（任意发行版）；`install.sh` 会自动探测发行版、用户、家目录和端口
- 已安装 `dsh`，并且 `dsh web` 能正常启动
- Windows 能通过 `127.0.0.1` 访问 WSL 里的 dsh web（默认 NAT 和 mirrored 网络都满足）
- 重新生成图标需要 Node.js 和 dsh 自带的 `sharp`（脚本会自动定位）

## 安装

```bash
git clone https://github.com/CoCoCoDeDeDe/dsh-web-tray.git ~/projects/profession/dsh-web-tray
cd ~/projects/profession/dsh-web-tray
./install.sh --restart
```

`install.sh` 会：

1. 探测 WSL 发行版、用户、家目录和端口
2. 生成 `%LOCALAPPDATA%\DSH\dsh-web-tray.config.ps1`（已存在则保留）
3. 安装 `bin/dsh-web` 到 `~/.local/bin/dsh-web`
4. 复制 Windows 文件到 `%LOCALAPPDATA%\DSH`
5. 创建桌面和开始菜单快捷方式 `DSH Web Tray`
6. `--restart` 时重启正在运行的托盘（不会停止 dsh web）

它不会改动你已有的两个开机自启设置。

探测结果可以用环境变量覆盖：

```bash
DSH_WSL_DISTRO=Debian DSH_WSL_USER=me DSH_WEB_PORT=3090 ./install.sh --refresh-config
DSH_WIN_APPDIR=/mnt/c/Users/<you>/AppData/Local/DSH ./install.sh --restart
```

## 单文件 exe（推荐）

`release/DSHWebTray.exe` 是完整的托盘程序，不依赖仓库里的 PowerShell/VBS 文件：

- **首次运行**：自动探测 WSL 发行版、用户、dsh 位置和端口，生成
  `%LOCALAPPDATA%\DSH\dsh-web-tray.config.ps1`，部署 `dsh-web` 到 WSL，
  创建桌面/开始菜单快捷方式，然后启动托盘
- **日常运行**：双击 exe 或快捷方式
- **命令行**：
  - `DSHWebTray.exe --install` 重新探测并写配置
  - `DSHWebTray.exe --start-web` 只启动 dsh web（登录自启快捷方式用）
  - `DSHWebTray.exe --uninstall` 删除快捷方式和开机自启
  - `DSHWebTray.exe --diagnose` 把探测结果写到 `%TEMP%\dsh-web-tray-diagnose.txt`

运行时依赖 Windows 10/11 自带的 .NET Framework 4.8，不需要安装 .NET SDK，
也不需要管理员权限。exe 未签名，首次运行 SmartScreen 可能提示「更多信息 →
仍要运行」。两个自启在 Windows 启动管理里显示为 `DSHWebTray.exe` 和
`DSH Web Server`，不会重复。

构建：

```bash
./build.sh          # 用系统 csc.exe 编译到 release/DSHWebTray.exe
```

`release/` 是构建产物，不提交到 git；发布时上传到 GitHub Releases。
旧版 PowerShell 托盘仍在 `windows/`，与 exe 共用同一个配置文件。

## 两个开机自启

菜单里有两个独立开关：

| 菜单项 | 实现 | 登录时行为 |
| --- | --- | --- |
| 托盘开机自启 | Startup\`DSH Web Tray.lnk` → exe | 启动托盘 |
| dsh web 开机自启 | `HKCU\...\Run` 的 `DSH Web Server` → `exe --start-web` | 运行 `dsh-web start` |

exe 版把 dsh web 自启放在 Run 键里，所以 Windows「设置 → 应用 → 启动」会显示
`DSHWebTray.exe` 和 `DSH Web Server` 两个不同名字，不会出现两个同名 exe。
PowerShell 版仍用两个 Startup 快捷方式。

它们互不依赖：

- 只开托盘自启：登录后托盘在，但 dsh web 要手动点“启动”
- 只开 web 自启：登录后 dsh web 自动启动，托盘可以不启动
- 两个都开：登录后托盘和服务都启动

切换开关会立即创建/删除 Startup 快捷方式，但“自动启动服务”只在下一次登录时发生。本次想立即启动，点托盘里的 **启动**。

## 菜单

- **打开 Web UI**：服务未运行时先启动，再打开配置里的地址
- **启动 / 停止 / 重启**
- **查看日志**：用记事本打开最近的 WSL 日志
- **托盘开机自启 / dsh web 开机自启**：两个独立勾选项
- **退出托盘**：只退出托盘，不停止 dsh web

### 双击托盘图标

- dsh web 已运行：查找标题含 `DeepSeek Harness` 的可见窗口，找到就切到前台；
  没有就新开一个标签页
- dsh web 未运行：先弹窗询问，选“是”才启动，启动后再打开
- 有多个窗口时，激活最近使用的那一个
- 限制：浏览器只在窗口标题里显示当前活动标签的标题。如果 dsh 在后台标签页，
  标题里没有 `DeepSeek Harness`，就会新开一个标签

## WSL 命令

```bash
~/.local/bin/dsh-web start
~/.local/bin/dsh-web stop
~/.local/bin/dsh-web restart
~/.local/bin/dsh-web status
~/.local/bin/dsh-web url
~/.local/bin/dsh-web logs
```

`url` 打印当前实例带 token 的地址（仅托盘启动的实例有）。

- 日志：`~/.local/state/dsh-web/web.log`
- PID：`~/.local/state/dsh-web/web.pid`
- 端口默认 `3080`，可用 `DSH_WEB_PORT` 覆盖

## 图标

图标来自 dsh 自带的前端 favicon：

```
<dsh package>/node_modules/@deepseek-ai/dsh-web-frontend/dist/favicon.svg
```

重新生成：

```bash
node tools/build-icons.js
```

- 自动从 `dsh` 定位 dsh 包和其中的 `sharp`
- 输出到 `%LOCALAPPDATA%\DSH`，可用 `DSH_WIN_APPDIR` 覆盖
- 生成 16/20/24/28/32/40/48/64/128/256 多尺寸 ICO
- 小尺寸用 32-bit BMP 条目，256 用 PNG 条目

## 预览菜单

```bash
powershell.exe -File windows/dsh-web-tray.ps1 -PreviewMenu
```

会在 `%LOCALAPPDATA%\DSH\menu-preview.png` 生成一张纯色背景的菜单预览图，然后退出。

## 配置

部署目录里的 `dsh-web-tray.config.ps1` 是唯一配置源，托盘和 web 自启 VBS 都读它：

```powershell
$script:Distro    = 'Ubuntu'
$script:WslUser   = 'yanyifan'
$script:WslScript = '/home/yanyifan/.local/bin/dsh-web'
$script:WslLog    = '/home/yanyifan/.local/state/dsh-web/web.log'
$script:WebHost   = '127.0.0.1'
$script:WebPort   = '3080'
```

- 由 `install.sh` 生成，不在 git 里
- 已存在时默认保留；`./install.sh --refresh-config` 重新探测并覆盖
- 端口同时用于 `dsh-web`（通过 `DSH_WEB_PORT`）和托盘菜单里的地址
- 只支持同机 `127.0.0.1` 回环；dsh 在远程主机时需要自行做端口转发

## Git 远程

仓库名建议：**`dsh-web-tray`**。

```bash
git remote add origin https://github.com/CoCoCoDeDeDe/dsh-web-tray.git
git push -u origin main
```

或 Gitee：

```bash
git remote add origin git@gitee.com:<you>/dsh-web-tray.git
git push -u origin main
```

## 浏览器认证

dsh web 用 cookie 认证（默认 30 天，绑定 `Host`）。cookie 丢失或过期后，
直接访问 `http://127.0.0.1:3080/` 会显示：

```text
dsh web authentication required; reopen the URL printed by dsh web.
```

托盘启动实例时会记录 dsh 打印的带 `token` 的 URL，把 token 和进程 pid
一起存到 `~/.local/state/dsh-web/web.url`。菜单「打开 Web UI」和双击托盘
新开标签时都用这个 URL，会重新认证并刷新 cookie。

限制：只有通过 `dsh-web start` 启动的实例才有这个 URL。如果你在终端里
手动运行 `dsh web`，托盘只能拿到裸地址（cookie 仍然有效时可用）。遇到
401 时，用托盘「重启」让服务回到托盘管理即可。

## 说明

- 停止/重启 dsh web 会中断当前浏览器页面，刷新即可恢复。
- 托盘管理 `dsh-web-tray.config.ps1` 里配置的地址（默认 `127.0.0.1:3080`）。
- 页面显示 `dsh web authentication required` 时，点托盘「打开 Web UI」重新认证；
  仍不行就用「重启」让服务归托盘管理。
- 如果托盘图标被 Windows 折叠到 `^` 溢出区，拖到任务栏即可常驻。
- 若更改 Windows 显示缩放，退出托盘再启动会按新 DPI 重载。
- dsh 鲸鱼图标来自 dsh 自带 favicon，版权归 DeepSeek；本仓库只做 Windows 图标包装。
