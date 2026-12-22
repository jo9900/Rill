# Rill

把麦克风、应用声音和电脑声音混成一路，送进一个虚拟麦克风。会议、直播、语音软件选它当麦克风就能用。

只供自己使用，需要 Windows 11（x64）。虚拟声卡驱动用的是 VB-Audio 的 [VB-CABLE](https://vb-audio.com/Cable/)，捐赠软件，需要单独安装一次；Rill 不包含它，第一次打开时会带你安装。

## 功能

- 来源：任意应用、麦克风等输入设备、电脑的全部声音。每个来源有音量（0–150%）、静音和电平。
- 应用没打开也可以先添加，打开后自动接入；设备拔掉再插上会自动恢复。
- 总音量、整体静音、防爆音限幅。
- 监听：用自己的耳机听混音结果。
- 关掉窗口后在通知区域继续运行，可以设置登录时自动启动。
- 简体中文和英文，深色和浅色跟随系统。

不做录音、效果器、场景、规则和通道连线，需要这些功能请看 macOS 上的 Auvra。

## 要知道的事

- 抓取应用声音时，应用原来的声音照常从音箱播放，Windows 没有提供“抓取时静音”的接口。
- 只有一台虚拟设备，在其他软件里显示为 `CABLE Output (VB-Audio Virtual Cable)`。
- 安装 VB-CABLE 可能会把它设成 Windows 的默认输出或默认麦克风，Rill 发现后会提示你改回来。
- 安装包没有代码签名，第一次运行时 SmartScreen 可能提示“未知发布者”。
- Rill 不联网，不收集数据。设置保存在 `%APPDATA%\Rill`。

## 目录

| 目录 | 内容 |
| --- | --- |
| `src/Rill.Core` | 混音、时钟漂移补偿、限幅、设置、引擎调度。不依赖 Windows，可以在任何系统上测试 |
| `src/Rill.Windows` | WASAPI 采集和播放、按进程抓取声音、应用列表、登录启动 |
| `src/Rill.App` | 界面（Avalonia）、通知区域图标、多语言文字 |
| `tests/Rill.Core.Tests` | 混音和引擎的单元测试 |
| `tests/Rill.App.Tests` | 用假设备驱动真实窗口的测试；设置 `RILL_SNAPSHOTS` 可以导出截图 |
| `tests/Rill.EndToEnd` | 真实音频测试，只能在装了 VB-CABLE 的 Windows 上运行 |
| `installer` | 安装包脚本（Inno Setup），只装给当前用户，不需要管理员权限 |

## 构建

需要 .NET 10 SDK。

```bash
dotnet test tests/Rill.Core.Tests -c Release
dotnet test tests/Rill.App.Tests -c Release
dotnet publish src/Rill.App -c Release -r win-x64 --self-contained -o artifacts/app
```

安装包由 GitHub Actions 的 Build 流程生成，在运行结果页面的 Artifacts 里下载。这个流程只在 PR 和手动触发时运行，因为私有仓库的 Windows 机器按双倍分钟数计费。

## 第三方

- 界面图标线条来自 [Lucide](https://lucide.dev)（ISC 许可）。
- [Avalonia](https://avaloniaui.net)、[CommunityToolkit.Mvvm](https://github.com/CommunityToolkit/dotnet)（MIT 许可）。
