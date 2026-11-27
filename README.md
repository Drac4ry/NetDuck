<p align="center">
  <img src="Assets/NetDuck.png" width="120" alt="NetDuck" />
</p>

<h1 align="center">🦆 NetDuck</h1>

<p align="center">
  <strong>一只住在屏幕边缘的网络流量小鸭子</strong><br />
  C# · WPF · .NET 8 · Windows x64 · MIT License
</p>

<p align="center">
  <a href="#中文介绍">中文</a> · <a href="#english">English</a>
</p>

---

## 中文介绍

### ✨ 这是什么？

NetDuck 是一款独立实现的 Windows 桌面网络流量监控工具。它把实时网速、进程排行、连接明细和累计流量收进一个可贴边隐藏的小窗口，需要时再展开查看。

项目起源于作者想要一个类似于火绒流量监控的工具 —— 小巧、贴边吸附、光柱显示流速、有每个应用流量详情。但又不想装整个软件，网上众多绿化版又有后门，遂自建一个。本项目与火绒无隶属关系，也未使用火绒的源码、资源。

### 🚀 主要功能

- **📡 实时网速**：同时显示上传与下载速度，光柱随速率变化。窄边光柱平时完全无感，只有在后台应用偷跑流量的时候会醒目显示加粗的亮色光柱。
- **📊 进程排行**：查看当前网络流量较高的进程及其上传、下载速度。
- **🔌 连接明细**：查看 TCP / UDP、IPv4 / IPv6 连接状态与进程信息。
- **🪄 智能贴边**：窗口距离屏幕边缘 `32px` 内才会吸附到左、右、上边缘，底部贴边可关闭；其他位置保持普通悬浮窗。收起后为 `5px` 厚光条，长度可选 `120 / 180 / 220 / 320 / 480px`（目前调整之后偶尔会出现失败的BUG）。
- **👆 悬停恢复**：鼠标移到光条附近即可展开，移开后自动贴边隐藏；未吸附的悬浮窗不会自动变成光条。
- **🎨 四款主题**：暗夜科技、浅色清新、低干扰护眼、粉色公主梦，光条颜色同步搭配。
- **📈 累计流量**：分别统计总上传、总下载和每个应用的累计流量。
- **🧹 灵活重置**：支持重置单个应用、全部重置，也可选择重启后清零。
- **💾 本地持久化**：重启后保留累计流量、主题、窗口大小、光条长度、贴边位置和自由悬浮坐标。
- **🖥️ 托盘图标**：悬停查看实时上传/下载速度，双击或通过右键菜单恢复窗口，再次启动会激活已有实例。
- **🫥 仅托盘模式**：隐藏主界面和光条，只保留托盘图标与实时网速提示。
- **⌨️ 全局快捷键**：`Ctrl + Alt + M` 展开、收起或从托盘恢复。
- **⚙️ 窗口选项**：开机启动、总是置顶、自动贴边隐藏、底部贴边、仅托盘模式、重启后清零。
- **📏 四边缩放**：拖动上、下、左、右边框或四角调整大小，最小宽度为 `120px`。

### 🖼️ 示例截图

<p align="center">
  <img src="docs/images/overview.png" width="420" alt="NetDuck 主界面" />
</p>

<p align="center">
  <img src="docs/images/themes.png" width="720" alt="NetDuck 四款主题" />
</p>

### 🎨 主题一览

| 主题 | 风格 |
| --- | --- |
| 🌙 暗夜科技 | 深色背景，橙色上传与绿色下载 |
| 🌤️ 浅色清新 | 浅色蓝绿配色，清爽明亮 |
| 🌿 低干扰护眼 | 柔和暖色与低对比度，适合长时间使用 |
| 🌸 粉色公主梦 | 玫瑰粉与浅粉配色，甜嫩梦幻 |

### 🧭 使用说明

1. 下载 Release 中的 `NetDuck.exe`。
2. 首次运行时允许管理员权限，ETW 进程流量统计需要该权限。
3. 将窗口拖到距离屏幕边缘 `32px` 以内，松开后才会吸附并选择最近的一边；放在其他位置会保持悬浮。如不希望贴到底部，可在设置中关闭“启用底部贴边”。
4. 鼠标移到贴边光条上展开；点击“详情”或“设置”查看完整内容。
5. 拖动窗口四边或四角调整大小；在设置中选择光条长度，收起后会保持固定长度。
6. 点击“托盘”隐藏窗口，双击托盘图标或按 `Ctrl + Alt + M` 恢复；悬停托盘图标可查看实时网速。
7. 如需完全隐藏悬浮窗和光条，可在设置中开启“仅显示托盘图标”。

> 开机启动只对当前 Windows 用户生效。启用后，登录时会以贴边光条启动，并可能显示 UAC 授权提示；若已开启仅托盘模式，则登录后只显示托盘图标。

### 🔒 数据与隐私

NetDuck 不包含上传、遥测、广告或自动更新功能，所有数据仅保存在本机：

```text
%LocalAppData%\NetDuck\settings.json
%LocalAppData%\NetDuck\traffic.json
```

- `settings.json` 保存主题、窗口、光条长度、贴边、托盘和启动选项。
- `traffic.json` 保存累计流量；其中可能包含进程名和可执行文件路径。
- 连接明细只在内存中读取，不写入磁盘。
- 退出 NetDuck 后删除 `traffic.json` 即可清除已保存的累计流量。

### 🛠️ 从源码构建

**运行要求**

- Windows 10 / 11 x64
- [.NET 8 Desktop Runtime x64](https://dotnet.microsoft.com/download/dotnet/8.0)（运行发布版）
- .NET 8 SDK（从源码构建）

在项目目录执行：

```powershell
dotnet publish NetDuck.csproj -c Release -r win-x64 --self-contained false -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true -o publish
```

也可以直接双击 `build.cmd`。发布结果为：

```text
publish\NetDuck.exe
```

这是框架依赖的单文件程序，目标电脑仍需安装 .NET 8 Desktop Runtime x64。

### 🌳 项目结构

```text
NetDuck/
├─ Assets/          # 图标与 SVG 素材
├─ Converters/      # WPF 数值转换器
├─ Models/          # 流量、连接与快照模型
├─ Native/          # Win32 互操作
├─ Services/        # ETW、连接、持久化、托盘与启动
├─ Themes/          # 四套 WPF 主题
├─ ViewModels/      # 界面绑定与命令
├─ docs/images/     # README 示例截图
├─ App.xaml
├─ MainWindow.xaml
├─ NetDuck.csproj
├─ app.manifest
└─ build.cmd
```

### 📄 许可证

本项目基于 [MIT License](LICENSE) 发布。

---

## English

### ✨ What is NetDuck?

NetDuck is an independently implemented Windows desktop network monitor. It combines real-time speeds, process rankings, connection details, and cumulative traffic in a compact window that docks to a screen edge and hides when not needed.

It is not affiliated with Huorong and does not use Huorong source code, assets, or closed-source implementation.

### 🚀 Features

- Real-time upload and download speeds with animated light bars.
- Per-process traffic ranking and TCP/UDP connection details.
- Smart docking within `32px` of the left, right, or top screen edge, with optional bottom docking; windows elsewhere remain freely floating. Collapsed bars are `5px` thick and support `120 / 180 / 220 / 320 / 480px` lengths.
- Hover to expand; automatic edge hiding only while docked, never for a free-floating window.
- Four themes: Midnight Tech, Fresh Light, Low-Distraction Eye Care, and Pink Princess Dream.
- Persistent global and per-application cumulative traffic.
- Reset one application, reset all, or optionally reset totals on restart.
- System-tray icon with live upload/download speeds on hover, a global `Ctrl + Alt + M` hotkey, and single-instance activation.
- Tray-only mode that hides both the main window and the edge bar.
- Optional startup, always-on-top, auto-hide, bottom-docking, tray-only, and reset-on-restart settings.
- Resize from any edge or corner, with a minimum width of `120px`.

### 🖼️ Screenshots

The screenshots above show the compact overview, the settings page, and all four themes.

### 🧭 Usage

1. Run `NetDuck.exe` from the Release page.
2. Allow administrator access so ETW can attribute traffic to processes.
3. Drag the window within `32px` of the left, right, or top edge to dock it; elsewhere it stays floating. Disable “Enable bottom docking” in Settings if you do not want bottom docking.
4. Hover over the edge bar to expand it. Drag any edge or corner to resize the window, and choose the bar length in Settings.
5. Use the tray icon or `Ctrl + Alt + M` to restore a hidden window. Hover over the tray icon to see live speeds.
6. Enable “Tray icon only” in Settings to hide both the floating window and the edge bar.

### 🔒 Privacy

NetDuck has no upload, telemetry, advertising, or auto-update functionality. Data stays on the local machine under:

```text
%LocalAppData%\NetDuck\settings.json
%LocalAppData%\NetDuck\traffic.json
```

The settings file stores theme, window size and free-floating position, bar length, docking, tray, and startup preferences. The traffic file may contain process names and executable paths. Connection details remain in memory only.

### 🛠️ Build from source

Requirements: Windows 10/11 x64 and the .NET 8 SDK. The published app requires the .NET 8 Desktop Runtime x64.

```powershell
dotnet publish NetDuck.csproj -c Release -r win-x64 --self-contained false -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true -o publish
```

Or run `build.cmd`. The output is `publish\NetDuck.exe`.

### 📄 License

Released under the [MIT License](LICENSE).
