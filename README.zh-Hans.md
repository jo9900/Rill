# Rill

[English](README.md) · 简体中文

Rill 把麦克风、应用声音和电脑声音混成一路，变成一个虚拟麦克风。支持 Windows 11，免费，开源。

**[下载 Rill](../../releases/latest)**

![Rill 的窗口：四个来源汇入虚拟麦克风](docs/screenshot.zh-Hans.png)

## 为什么做它

Rill 是为直播做的。当时有个应用的声音是从内嵌网页里播出来的（一个 Tauri 应用，用的是 WebView2），OBS 的应用采集一直抓不到。Rill 能抓到这种声音，把它和麦克风混在一起，OBS 只需要选一个麦克风。

## 能拿来做什么

- 用 OBS 直播或录屏时，把 OBS 抓不到的应用声音一起带进去。
- 在 Discord、腾讯会议这类软件里通话时，让对方同时听到你的声音和你放的音乐、游戏声。
- 每一路的音量自己定。背景音乐压低一点，声音小的应用最高可以拉到 150%。

## 三步用起来

1. 安装 Rill。第一次打开时，它会带你装好免费的 VB-CABLE 驱动。
2. 点“添加来源”，选麦克风、某个应用，或者电脑的全部声音。
3. 在 OBS、Discord 等软件里，把麦克风选成 `CABLE Output (VB-Audio Virtual Cable)`。

![添加来源：应用、麦克风，或者电脑的全部声音](docs/add-source.zh-Hans.png)

## 省心的小地方

- 应用还没打开也能先加上，打开后自动接入。设备拔了再插回来，会自己恢复。
- 自带限幅，几路声音同时变大也不会爆音。
- 可以先用自己的耳机听一下混出来的效果。
- 关掉窗口后 Rill 留在通知区域，也可以设成登录时自动启动。
- 不用注册，不联网，不收集任何数据。

## 安装前了解一下

- 需要 Windows 11（64 位）。只装给当前用户，不需要管理员权限。
- [VB-CABLE](https://www.vb-cable.com) 是 VB-Audio 出品的虚拟声卡驱动，属于捐赠软件，Rill 不自带。
- 安装包没有代码签名，Windows 会提示“Windows 已保护你的电脑”。点“更多信息”，再点“仍要运行”。发布页上有文件的 SHA-256，可以先核对。
- 被抓取的应用仍然会从音箱出声。Windows 没有提供抓取时静音的办法。
- 只有一个虚拟麦克风。
- 装完 VB-CABLE，它可能变成 Windows 的默认输出或默认麦克风。Rill 发现后可以一键改回来。
- 界面有简体中文和英文。设置保存在 `%APPDATA%\Rill`。

## 用 Mac？试试 Auvra

[Auvra](https://auvra.jetstreamlabs.app/zh/) 是 Rill 在 macOS 上的完整版，同样出自 Jetstream Labs。Rill 能做的它都能做，还多出不少：同时建多个虚拟设备，每个来源都有均衡器、压缩器和噪声门，支持 Audio Unit 插件，通道可以随意连线，能直接录成文件，还能在菜单栏里一键切换场景。

免费版不限时间，可以建 2 个设备，每个设备 2 个来源，全部功能都能用。完整版一次买断。需要 macOS 14.4 或更高版本。

## 从源码构建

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
