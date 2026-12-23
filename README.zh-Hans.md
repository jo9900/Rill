# Rill

[English](README.md) · 简体中文

Rill 是 Windows 11 上的一个小混音工具。它把麦克风、任意应用的声音和电脑本身的声音混在一起，送进一个虚拟麦克风。在 OBS、Discord、腾讯会议或其他软件里选这个麦克风，对方听到的就是混好的声音。

![Rill 的窗口：四个来源汇入虚拟麦克风](docs/screenshot.zh-Hans.png)

## 能做什么

来源可以是某个应用、麦克风等输入设备，或者电脑播放的全部声音。每个来源有自己的音量（最高 150%）、静音开关和电平显示。混音之后还有总音量，以及防止爆音的限幅。

有些应用的声音是从内嵌网页里播出来的，比如 Tauri 和其他基于 WebView2 的应用，Rill 也能抓到。应用还没打开时可以先添加，打开后会自动接上。设备拔掉再插回来，也会自己恢复。

![添加来源：应用、麦克风，或者电脑的全部声音](docs/add-source.zh-Hans.png)

可以用自己的耳机监听混音结果。关掉窗口后 Rill 留在通知区域继续运行，也可以设成登录时自动启动。界面有简体中文和英文。

## 安装

1. 在 [Releases](../../releases/latest) 下载 `Rill-Setup-x.y.z.exe`。
2. 运行安装包。它只装给当前用户，不需要管理员权限。安装包没有代码签名，Windows 会提示“Windows 已保护你的电脑”，点“更多信息”，再点“仍要运行”。发布页上有文件的 SHA-256，可以先核对。
3. Rill 通过 [VB-CABLE](https://www.vb-cable.com) 输出声音。这是 VB-Audio 出品的虚拟声卡驱动，属于捐赠软件，Rill 不自带。第一次打开 Rill 时会带你安装。
4. 在其他软件里，把麦克风选成 `CABLE Output (VB-Audio Virtual Cable)`。

## 需要知道的

- 被抓取的应用仍然会从音箱出声。Windows 没有提供抓取时静音的办法。
- 只有一个虚拟麦克风。
- 安装 VB-CABLE 后，它可能变成 Windows 的默认输出或默认麦克风。Rill 发现后可以一键改回来。
- Rill 不联网，也不收集任何数据。设置保存在 `%APPDATA%\Rill`。

## 用 Mac 的话

Rill 是 [Auvra](https://auvra.jetstreamlabs.app/zh/) 在 Windows 上的精简版，两者都是 Jetstream Labs 的作品。Auvra 是 macOS 上的虚拟声卡软件，功能多得多：多个虚拟设备、每个来源的效果器、通道连线、录音、场景和自动化。免费版不限时间，可以建 2 个设备，每个设备 2 个来源；完整版一次买断。需要 macOS 14.4 或更高版本。

## 构建

需要 .NET 10 SDK。

```bash
dotnet test tests/Rill.Core.Tests -c Release
dotnet test tests/Rill.App.Tests -c Release
dotnet publish src/Rill.App -c Release -r win-x64 --self-contained -o artifacts/app
```

`src/Rill.Core` 是混音引擎，不依赖 Windows。`src/Rill.Windows` 负责 Windows 音频（WASAPI）。`src/Rill.App` 是界面，用 Avalonia 写的。安装包由 Build 流程用 Inno Setup 生成，这个流程需要手动启动。

## 许可

版权所有 2026 Jetstream Labs。Rill 以 [Apache License 2.0](LICENSE) 发布。它包含的第三方软件列在 [THIRD-PARTY-NOTICES.md](THIRD-PARTY-NOTICES.md)。VB-CABLE 是 VB-Audio 的独立软件，适用它自己的条款。

如果 Rill 帮到了你，欢迎点个 Star，让更多人看到它。
