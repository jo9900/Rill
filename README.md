# Rill

English · [简体中文](README.zh-Hans.md) · [繁體中文](README.zh-Hant.md)

Rill mixes your microphone, any app and your computer's sound into one virtual microphone. It runs on Windows 11, and it is free and open source.

**[Download Rill](../../releases/latest)**

![The Rill window: four sources flowing into the virtual microphone](docs/screenshot.png)

## What it's for

- Streaming or recording with OBS, and bringing along the apps OBS misses.
- Sharing music or game sound in Discord, Zoom or any other call, together with your voice.
- Setting every level yourself. Keep the music low under your voice and push a quiet app up to 150%.

## Three steps

1. Install Rill. The first time it opens, it walks you through installing the free VB-CABLE driver. If Windows shows a warning, see [Before you install](#before-you-install).
2. Click "Add source" and pick a microphone, an app, or everything the computer plays.
3. In OBS, Discord or wherever you need it, choose `CABLE Output (VB-Audio Virtual Cable)` as the microphone.

![Adding a source: apps, microphones, or all computer sound](docs/add-source.png)

## Small things that help

- Add an app before it is running, and Rill connects it when it opens. A device you unplug comes back on its own.
- The mix does not distort when several sources get loud at once.
- Listen to the mix on your own headphones before anyone else hears it.
- Close the window and Rill keeps running in the system tray. It can start when you sign in.
- No ads, no account, no internet connection, nothing collected.

## On a Mac? Try Auvra

[Auvra](https://auvra.jetstreamlabs.app/) is Rill's bigger sibling for macOS, also from Jetstream Labs. It supports several virtual devices at once, an EQ, compressor and noise gate on every source, Audio Unit plug-ins, free channel routing, recording straight to a file, and scenes you switch from the menu bar.

![The Auvra window on macOS](docs/auvra.png)

The free edition never expires and gives you two devices with two sources each, with every feature included. The full edition is a one-time purchase. Auvra needs macOS 14.4 or later.

## Before you install

- Rill needs Windows 11 (64-bit). It installs for your user account only and does not ask for an administrator password.
- [VB-CABLE](https://www.vb-cable.com) is a free driver from VB-Audio that gives Windows the extra microphone. Rill helps you install it the first time it opens. If you like it, you can donate to its author.
- The first time you run the installer, Windows may show "Windows protected your PC". That is because the installer has no paid digital signature. Click "More info", then "Run anyway".
- An app you capture still plays through your speakers. Windows offers no way to silence it while it is being captured.
- There is one virtual microphone.
- Installing VB-CABLE can make it the default output or microphone in Windows. Rill notices and switches back with one click.

## For developers

You need the .NET 10 SDK.

```bash
dotnet test tests/Rill.Core.Tests -c Release
dotnet test tests/Rill.App.Tests -c Release
dotnet publish src/Rill.App -c Release -r win-x64 --self-contained -o artifacts/app
```

`src/Rill.Core` holds the mixing engine and runs on any system. `src/Rill.Windows` talks to Windows audio (WASAPI). `src/Rill.App` is the interface, built with Avalonia. The installer is made with Inno Setup by the Build workflow, which is started by hand.

Each release lists the SHA-256 of its installer, so you can check that the file you downloaded is the one that was built.

## License

Copyright 2026 Jetstream Labs. Rill is released under the [Apache License 2.0](LICENSE). The software it includes is listed in [THIRD-PARTY-NOTICES.md](THIRD-PARTY-NOTICES.md). VB-CABLE is separate software by VB-Audio with its own terms.

If Rill is useful to you, a star on GitHub helps other people find it.
