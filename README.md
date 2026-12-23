# Rill

English · [简体中文](README.zh-Hans.md)

Rill is a small mixer for Windows 11. It takes your microphone, the sound of any app and the sound of the computer itself, mixes them, and sends the result to a virtual microphone. Choose that microphone in OBS, Discord, Zoom or any other program and it hears the mix.

![The Rill window: four sources flowing into the virtual microphone](docs/screenshot.png)

## What it does

A source can be an app, a microphone or other input device, or everything the computer plays. Each one has its own volume (up to 150%), a mute button and a level meter. The mix has a master volume and a limiter that keeps it from clipping.

Apps that play their sound from a web page inside them, such as Tauri and other WebView2 apps, are picked up as well. You can add an app before it is running, and Rill connects it when it opens. A device that was unplugged comes back on its own.

![Adding a source: apps, microphones, or all computer sound](docs/add-source.png)

You can listen to the mix on your own headphones. When you close the window, Rill stays in the notification area, and it can start when you sign in. The interface is in English and Simplified Chinese.

## Install

1. Download `Rill-Setup-x.y.z.exe` from [Releases](../../releases/latest).
2. Run it. It installs for your user account only and needs no administrator rights. The installer is not code-signed, so Windows shows "Windows protected your PC". Click "More info", then "Run anyway". The release page lists the file's SHA-256 if you want to check it first.
3. Rill sends its sound through [VB-CABLE](https://www.vb-cable.com), a virtual audio driver by VB-Audio. It is donationware and not included with Rill. The first time you open Rill, it shows you how to install it.
4. In the other program, pick `CABLE Output (VB-Audio Virtual Cable)` as the microphone.

## Good to know

- An app you capture still plays through your speakers. Windows offers no way to silence it while it is being captured.
- There is one virtual microphone.
- Installing VB-CABLE can make it the default output or microphone in Windows. Rill notices this and switches back with one click.
- Rill does not connect to the internet and collects nothing. Its settings are in `%APPDATA%\Rill`.

## On a Mac

Rill is the small Windows sibling of [Auvra](https://auvra.jetstreamlabs.app/), a virtual audio device app for macOS, also by Jetstream Labs. Auvra does much more: several virtual devices, effects on every source, channel routing, recording, scenes and automation. The free edition has no time limit and covers two devices with two sources each. The full edition is a one-time purchase. It needs macOS 14.4 or later.

## Build

You need the .NET 10 SDK.

```bash
dotnet test tests/Rill.Core.Tests -c Release
dotnet test tests/Rill.App.Tests -c Release
dotnet publish src/Rill.App -c Release -r win-x64 --self-contained -o artifacts/app
```

`src/Rill.Core` holds the mixing engine and runs on any system. `src/Rill.Windows` talks to Windows audio (WASAPI). `src/Rill.App` is the interface, built with Avalonia. The installer is made with Inno Setup by the Build workflow, which is started by hand.

## License

Copyright 2026 Jetstream Labs. Rill is released under the [Apache License 2.0](LICENSE). The software it includes is listed in [THIRD-PARTY-NOTICES.md](THIRD-PARTY-NOTICES.md). VB-CABLE is separate software by VB-Audio with its own terms.

If you find Rill useful, a star on GitHub helps other people find it.
