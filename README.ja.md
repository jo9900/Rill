# Rill

[English](README.md) · [简体中文](README.zh-Hans.md) · 日本語 · [Español](README.es.md)

Rill は Windows 11 用の小さなミキサーです。マイク、好きなアプリの音、パソコン全体の音をまとめて、仮想マイクに送ります。OBS や Discord、Zoom などでそのマイクを選べば、ミックスした音がそのまま相手に届きます。

![Rill のウィンドウ。4 つのソースが仮想マイクに流れ込んでいる](docs/screenshot.png)

## できること

ソースにできるのは、アプリ、マイクなどの入力デバイス、パソコンで鳴っているすべての音です。ソースごとに音量（最大 150%）、ミュート、レベルメーターがあります。ミックス全体にもマスター音量と、音割れを防ぐリミッターが付いています。

Tauri など WebView2 を使ったアプリのように、内蔵のウェブページから音を出すアプリも拾えます。アプリは起動前に追加しておけば、起動したときに自動でつながります。抜いたデバイスを挿し直した場合も、自動で元に戻ります。

ミックスした音は自分のヘッドホンで確認できます。ウィンドウを閉じても通知領域で動き続け、サインイン時に自動で起動させることもできます。画面の表示は英語と簡体字中国語です。

## インストール

1. [Releases](../../releases/latest) から `Rill-Setup-x.y.z.exe` をダウンロードします。
2. 実行します。現在のユーザーにだけインストールされ、管理者権限は要りません。インストーラーにはコード署名がないため、「Windows によって PC が保護されました」と表示されます。「詳細情報」を押してから「実行」を選んでください。気になる場合は、リリースページにある SHA-256 と照合できます。
3. Rill は [VB-CABLE](https://www.vb-cable.com) を通して音を出します。VB-Audio 製の仮想オーディオドライバーで、ドネーションウェアです。Rill には同梱していません。初回起動時に、インストール手順を案内します。
4. 相手側のアプリで、マイクに `CABLE Output (VB-Audio Virtual Cable)` を選びます。

## 知っておくこと

- キャプチャ中のアプリの音は、スピーカーからも鳴り続けます。Windows にはキャプチャ中だけ消す仕組みがありません。
- 仮想マイクは 1 つだけです。
- VB-CABLE を入れると、Windows の既定の出力やマイクが VB-CABLE に変わることがあります。Rill が気づいて、ワンクリックで元に戻せます。
- Rill はインターネットに接続せず、データも集めません。設定は `%APPDATA%\Rill` に保存されます。

## Mac をお使いなら

Rill は、macOS 用の仮想オーディオデバイスアプリ [Auvra](https://auvra.jetstreamlabs.app/ja/) を Windows 向けに小さくまとめたものです。どちらも Jetstream Labs が作っています。Auvra のほうがずっと多機能で、複数の仮想デバイス、ソースごとのエフェクト、チャンネルのルーティング、録音、シーン、自動化に対応しています。無料版は期限なしで、デバイス 2 つ、デバイスごとにソース 2 つまで使えます。製品版は買い切りです。macOS 14.4 以降が必要です。

## ビルド

.NET 10 SDK が必要です。

```bash
dotnet test tests/Rill.Core.Tests -c Release
dotnet test tests/Rill.App.Tests -c Release
dotnet publish src/Rill.App -c Release -r win-x64 --self-contained -o artifacts/app
```

`src/Rill.Core` はミキシングエンジンで、Windows に依存しません。`src/Rill.Windows` は Windows のオーディオ（WASAPI）を扱います。`src/Rill.App` は Avalonia で作った画面です。インストーラーは Build ワークフローが Inno Setup で作ります。このワークフローは手動で開始します。

## ライセンス

Copyright 2026 Jetstream Labs. Rill は [Apache License 2.0](LICENSE) で公開しています。含まれている第三者のソフトウェアは [THIRD-PARTY-NOTICES.md](THIRD-PARTY-NOTICES.md) にまとめています。VB-CABLE は VB-Audio による別のソフトウェアで、同社の条件が適用されます。
