# Rill

[English](README.md) · [简体中文](README.zh-Hans.md) · 繁體中文

Rill 把麥克風、應用程式的聲音和電腦的聲音混成一路，變成一支虛擬麥克風。支援 Windows 11，免費，開源。

**[下載 Rill](../../releases/latest)**

![Rill 的視窗：四個來源匯入虛擬麥克風](docs/screenshot.zh-Hans.png)

## 可以拿來做什麼

- 用 OBS 直播或錄影時，把 OBS 抓不到的應用程式聲音一起帶進去。
- 在 Discord、Zoom 這類軟體裡通話時，讓對方同時聽到你的聲音和你播的音樂、遊戲聲。
- 每一路的音量自己決定。背景音樂壓低一點，聲音太小的應用程式最高可以拉到 150%。

## 三步就能用

1. 安裝 Rill。第一次開啟時，它會帶你裝好免費的 VB-CABLE 驅動程式。如果 Windows 跳出警告，請看[安裝前先了解](#安裝前先了解)。
2. 按「添加来源」，選麥克風、某個應用程式，或是電腦的全部聲音。
3. 在 OBS、Discord 等軟體裡，把麥克風選成 `CABLE Output (VB-Audio Virtual Cable)`。

![新增來源：應用程式、麥克風，或是電腦的全部聲音](docs/add-source.zh-Hans.png)

## 貼心的小地方

- 應用程式還沒開也能先加進來，開啟後會自動接上。裝置拔掉再插回去，會自己恢復。
- 幾路聲音同時變大，也不會爆音。
- 可以先用自己的耳機聽聽混出來的效果。
- 關掉視窗後，Rill 會留在工作列右下角繼續執行，也可以設成登入後自動啟動。
- 無廣告，不用註冊，不連網，不收集任何資料。

## 用 Mac？試試 Auvra

[Auvra](https://auvra.jetstreamlabs.app/zh-hant/) 是 Rill 在 macOS 上的完整版，同樣出自 Jetstream Labs。支援同時建立多個虛擬裝置，每個來源都有等化器、壓縮器和噪音閘，支援 Audio Unit 外掛，聲道可以自由連線，能直接錄成檔案，還能在選單列一鍵切換場景。

![macOS 上的 Auvra 視窗](docs/auvra.zh-Hans.png)

免費版不限時間，可以建立 2 個裝置，每個裝置 2 個來源，全部功能都能用。完整版一次買斷。需要 macOS 14.4 或更新版本。

## 安裝前先了解

- 需要 Windows 11（64 位元）。安裝時不需要系統管理員密碼。
- [VB-CABLE](https://www.vb-cable.com) 是 VB-Audio 提供的免費驅動程式，多出來的那支麥克風就是它給的。第一次開啟 Rill 時會帶你裝好。覺得好用，可以贊助它的作者。
- 第一次執行安裝程式時，Windows 可能顯示「Windows 已保護您的電腦」。這是因為安裝程式沒有付費的數位簽章。按「其他資訊」，再按「仍要執行」就可以。
- 被擷取的應用程式仍然會從喇叭出聲。Windows 沒有提供擷取時靜音的方法。
- 只有一支虛擬麥克風。
- 裝完 VB-CABLE 後，它可能變成 Windows 的預設輸出或預設麥克風。Rill 發現後可以一鍵改回來。
- Rill 的介面目前只有簡體中文和英文。

## 給開發者

需要 .NET 10 SDK。

```bash
dotnet test tests/Rill.Core.Tests -c Release
dotnet test tests/Rill.App.Tests -c Release
dotnet publish src/Rill.App -c Release -r win-x64 --self-contained -o artifacts/app
```

`src/Rill.Core` 是混音引擎，不依賴 Windows。`src/Rill.Windows` 負責 Windows 音訊（WASAPI）。`src/Rill.App` 是介面，用 Avalonia 寫的。安裝程式由 Build 流程用 Inno Setup 產生，這個流程需要手動啟動。

每個版本的發布頁都列出安裝程式的 SHA-256，可以用來確認下載到的檔案和建置出來的一致。

## 授權

著作權所有 2026 Jetstream Labs。Rill 以 [Apache License 2.0](LICENSE) 釋出。它包含的第三方軟體列在 [THIRD-PARTY-NOTICES.md](THIRD-PARTY-NOTICES.md)。VB-CABLE 是 VB-Audio 的獨立軟體，適用它自己的條款。

如果 Rill 幫到了你，歡迎按個 Star，讓更多人看到它。
