<p align="center">
  <img src="assets/ScreenRecoder.png" alt="ScreenRecoder 应用图标" width="104">
</p>

<h1 align="center">ScreenRecoder · Windows 屏幕录制</h1>

<p align="center">录下整个屏幕、指定窗口，或只保留你框选的区域。</p>

<p align="center">
  <a href="#下载">下载</a> ·
  <a href="#界面预览">界面预览</a> ·
  <a href="#主要功能">主要功能</a> ·
  <a href="#快速开始">快速开始</a> ·
  <a href="#构建与运行">构建与运行</a> ·
  <a href="#发布说明">发布说明</a>
</p>

---

## 这是什么

ScreenRecoder 是面向软件演示、操作教程和课程汇报的 Windows 录屏工具。选定来源后，可在实时预览里框出要保留的区域，录完在应用内回放，再把视频保存到指定文件夹。录制和保存都在本机完成。

| 项目 | 信息 |
| --- | --- |
| 应用版本 | v1.0 |
| 平台 | Windows x64 |
| 运行依赖 | .NET Framework 4.6.2 或更高版本、Microsoft Edge WebView2 Runtime |
| 输出分辨率 | 原始尺寸、720p、1080p、1440p，预设适配横竖屏 |
| 目标帧率 | 15、24、30、60 fps |
| 文件格式 | 优先输出 MP4，编码环境不支持时使用 WebM |
| 实现 | C# WinForms、WebView2、HTML/CSS/JavaScript |

## 下载

在 [v1.0 发布页](../../releases/tag/v1.0) 获取 Windows x64 版 `ScreenRecoder.exe`。双击运行即可。发布页提供 `SHA256SUMS.txt`，可用 PowerShell 的 `Get-FileHash` 核对下载文件。

## 界面预览

截图取自 v1.0 在 Windows 上的实际运行界面。框选和回放所显示的是本地演示窗口。

### 设置录制参数

分辨率、帧率和保存文件夹都可在主界面设置。文件夹下方显示该磁盘的剩余空间。

<p align="center">
  <a href="docs/screenshots/01-settings.png"><img src="docs/screenshots/01-settings.png" alt="ScreenRecoder 的主界面，显示分辨率、帧率、保存文件夹、磁盘剩余空间和两项复选框" width="680"></a>
</p>

| 框选要录制的区域 | 回放并保存 |
| :---: | :---: |
| <a href="docs/screenshots/02-region.png"><img src="docs/screenshots/02-region.png" alt="从直接屏幕截取预览中框选手机画面，右侧工具栏位于框外" width="395"></a> | <a href="docs/screenshots/03-playback.png"><img src="docs/screenshots/03-playback.png" alt="录像回放与保存成功提示，画面只保留框选内容" width="395"></a> |
| 绿框内的内容进入成片，右侧工具栏留在框外。 | 停止后可回放，保存成功后界面显示文件路径。 |

## 主要功能

| 功能 | 用法 |
| --- | --- |
| 窗口与整屏采集 | 点「选择画面」，用缩略图选择器选定窗口或显示器。 |
| 屏幕截取录制 | 勾选「采用屏幕截取录制」后，直接读取显示器可提供的桌面画面。多显示器环境先选显示器。 |
| 录制区域裁剪 | 在预览中拖出矩形后，选择「录制框选区域」。也可以录制整幅画面。 |
| 分辨率与帧率 | 原始尺寸按选区像素输出。分辨率预设保留画面比例，必要时加黑边。实际帧率取决于来源和机器性能。 |
| 麦克风旁白 | 勾选后按 Windows 提示开启麦克风权限，可同步录制讲解。 |
| 本地回放与保存 | 停止后即可回放。点击「保存录像」会直接写入设置的目录。分辨率、帧率和目录会在重启后保留。 |

## 快速开始

1. 启动 `ScreenRecoder.exe`，选择分辨率、目标帧率和保存文件夹。
2. 点「选择画面」，选定窗口或显示器。需要录制显示器可见区域时，可先勾选「采用屏幕截取录制」。
3. 等待预览出现，框住想录的区域，点击「录制框选区域」。需要录制整个来源时，点击「录制整幅画面」。
4. 点「停止录制」，回放确认后点击「保存录像」，在界面提示的目录中获取成片。

录制显示器时，框内的遮挡窗口和弹窗也属于可见画面。系统保护的内容可能无法采集。若目标窗口在预览中黑屏，可先用非敏感画面短录检查采集路径。

## 仓库结构

```text
ScreenRecoder/
├── src/
│   ├── Program.cs           # Windows 宿主、WebView2 桥接、设置和保存
│   ├── DesktopCapture.cs    # Windows 桌面像素截取
│   ├── recorder.html        # 界面、框选、录制编码与回放
│   └── app.manifest         # Win32 清单和 DPI 设置
├── assets/                  # PNG 应用图标和多尺寸 ICO
├── docs/
│   ├── screenshots/         # Windows 运行截图
│   └── releases/            # 版本发布说明
├── vendor/                  # WebView2 SDK 随附许可和声明
└── build.ps1                # Windows x64 构建脚本
```

## 构建与运行

在安装了 .NET Framework 的 Windows x64 环境中，从仓库根目录运行构建脚本。

```powershell
powershell -NoProfile -File .\build.ps1
.\ScreenRecoder.exe
```

首次构建会从 NuGet 获取固定版本的 WebView2 SDK 并校验 SHA-256，随后使用 Windows .NET Framework 自带的 C# 编译器构建。运行时使用本机的 [Microsoft Edge WebView2 Runtime](https://learn.microsoft.com/en-us/microsoft-edge/webview2/concepts/distribution)。应用设置和运行时数据存放在 `%LOCALAPPDATA%\ScreenRecoder`，录像写入你选定的目录。

## 发布说明

[v1.0 发布说明](docs/releases/v1.0.md)
