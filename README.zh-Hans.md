# Rill

[English](README.md) · 简体中文 · [繁體中文](README.zh-Hant.md)

Rill 把麦克风、应用声音和电脑声音混成一路，变成一个虚拟麦克风。支持 Windows 11，免费，开源。

**[下载 Rill](../../releases/latest)**

![Rill 的窗口：四个来源汇入虚拟麦克风](docs/screenshot.zh-Hans.png)

## 能拿来做什么

- 用 OBS 直播或录屏时，把 OBS 抓不到的应用声音一起带进去。
- 在 Discord、腾讯会议这类软件里通话时，让对方同时听到你的声音和你放的音乐、游戏声。
- 每一路的音量自己定。背景音乐压低一点，声音小的应用最高可以拉到 150%。

## 三步用起来

1. 安装 Rill。第一次打开时，它会带你装好免费的 VB-CABLE 驱动。如果 Windows 弹出警告，看[安装前了解一下](#安装前了解一下)。
2. 点“添加来源”，选麦克风、某个应用，或者电脑的全部声音。
3. 在 OBS、Discord 等软件里，把麦克风选成 `CABLE Output (VB-Audio Virtual Cable)`。

![添加来源：应用、麦克风，或者电脑的全部声音](docs/add-source.zh-Hans.png)

## 省心的小地方

- 应用还没打开也能先加上，打开后自动接入。设备拔了再插回来，会自己恢复。
- 几路声音同时变大，也不会爆音。
- 可以先用自己的耳机听一下混出来的效果。
- 关掉窗口后 Rill 会留在任务栏右下角继续运行，也可以设成开机登录后自动启动。
- 无广告，不用注册，不联网，不收集任何数据。

## 用 Mac？试试 Auvra

[Auvra](https://auvra.jetstreamlabs.app/zh/) 是 Rill 在 macOS 上的完整版，同样出自 Jetstream Labs。支持同时建多个虚拟设备，每个来源都有均衡器、压缩器和噪声门，支持 Audio Unit 插件，通道可以随意连线，能直接录成文件，还能在菜单栏里一键切换场景。

![macOS 上的 Auvra 窗口](docs/auvra.zh-Hans.png)

免费版不限时间，可以建 2 个设备，每个设备 2 个来源，全部功能都能用。完整版一次买断。需要 macOS 14.4 或更高版本。

## 安装前了解一下

- 需要 Windows 11（64 位）。安装时不需要管理员密码。
- [VB-CABLE](https://www.vb-cable.com) 是 VB-Audio 提供的免费驱动，那个多出来的麦克风就是它给的。第一次打开 Rill 时会带你装好。觉得好用，可以向它的作者捐赠。
- 第一次运行安装包时，Windows 可能提示“Windows 已保护你的电脑”。这是因为安装包没有做付费的数字签名。点“更多信息”，再点“仍要运行”就可以。
- 被抓取的应用仍然会从音箱出声。Windows 没有提供抓取时静音的办法。
- 只有一个虚拟麦克风。
- 装完 VB-CABLE，它可能变成 Windows 的默认输出或默认麦克风。Rill 发现后可以一键改回来。

## 给开发者

需要 .NET 10 SDK。

```bash
dotnet test tests/Rill.Core.Tests -c Release
dotnet test tests/Rill.App.Tests -c Release
dotnet publish src/Rill.App -c Release -r win-x64 --self-contained -o artifacts/app
```

`src/Rill.Core` 是混音引擎，不依赖 Windows。`src/Rill.Windows` 负责 Windows 音频（WASAPI）。`src/Rill.App` 是界面，用 Avalonia 写的。安装包由 Build 流程用 Inno Setup 生成，这个流程需要手动启动。

每个版本的发布页都列出安装包的 SHA-256，可以用来确认下载到的文件和构建出来的一致。

## 许可

版权所有 2026 Jetstream Labs。Rill 以 [Apache License 2.0](LICENSE) 发布。它包含的第三方软件列在 [THIRD-PARTY-NOTICES.md](THIRD-PARTY-NOTICES.md)。VB-CABLE 是 VB-Audio 的独立软件，适用它自己的条款。

如果 Rill 帮到了你，欢迎点个 Star，让更多人看到它。
