<p align="center">
  <a href="README.md">繁體中文</a> · <a href="README.en.md">English</a> · <strong>日本語</strong>
</p>

# 縁側 - Engawa
*(旧称 RemoteInputBridge)*

**iPhoneとWindowsをつなぐ、静かな「縁側」。**

同じローカルWi-Fiにつなぐだけで、WindowsからiPhoneへの無劣化ファイル＆4Kスクリーンショット転送、リアルタイム入力・音声入力、マルチタッチトラックパッド、メディアリモコン、Xbox / PS4 仮想ゲームパッド、さらに iPhone Duo 向けヒンジ最適化2画面操作までひとつに完結。クラウド不要・広告なし・サブスクなし。

**[App Store で入手](https://apps.apple.com/app/remoteinput/id6843201241)** · **[Windows版をダウンロード](https://github.com/lancer1234/RemoteInputBridge/releases/latest)** · [公式サイト](https://makotolab.tw/projects/engawa/?lang=ja) · [プライバシーポリシー](https://makotolab.tw/privacy/)

<p align="center">
  <img src="docs/screenshots/ja/hero-showcase.jpg" alt="縁側 - Engawa 概要" width="100%" />
</p>

---

## スクリーンショット

<table>
  <tr>
    <td align="center" width="33%"><img src="docs/screenshots/ja/01_sync_light.jpg" alt="リアルタイム入力" /></td>
    <td align="center" width="33%"><img src="docs/screenshots/ja/05_clipboard_light.jpg" alt="ファイルと4Kスクショ" /></td>
    <td align="center" width="33%"><img src="docs/screenshots/ja/02_media_dark.jpg" alt="メディア操作" /></td>
  </tr>
  <tr>
    <td align="center" width="33%"><img src="docs/screenshots/ja/03_gamepad_dark.jpg" alt="Xbox / PS4 コントローラー" /></td>
    <td align="center" width="33%"><img src="docs/screenshots/ja/04_trackpad_light.jpg" alt="ワイヤレストラックパッド" /></td>
    <td align="center" width="33%"><img src="docs/screenshots/ja/04_duo_dual_gamepad_dark.jpg" alt="iPhone Duo 上マウス＋下ゲームパッド" /></td>
  </tr>
</table>

<p align="center">
  <img src="docs/screenshots/ja/01_duo_split_light.jpg" alt="iPhone Duo 上下2画面" width="48%" />
  <img src="docs/screenshots/ja/02_duo_media_tabletop_dark.jpg" alt="iPhone Duo メディアコンソール" width="48%" />
</p>

---

## 主な機能

- **複数ファイルの無劣化直転送**：Windowsの右クリック「縁側 (Engawa)：スマホへ送信」やドラッグ＆ドロップで複数ファイルをそのまま転送。一括保存・着信通知に対応。
- **PCスクリーンショットを原画同期**：Windowsで画像をコピー（`Ctrl + C`）すると最新12枚が自動同期され、ワンタップで写真ライブラリへ保存できます。
- **リアルタイム入力＆URL共有**：Windowsの入力欄をクリックするだけでiPhoneのフリック入力・音声入力がそのままカーソルに届きます。Chrome/Edgeで `Ctrl + Alt + S` を押すと現在のWebページをiPhoneのSafariへ送信。
- **標準カメラで即ペアリング**：Apple Universal Links（`makotolab.tw/pair`）対応により、iPhone標準カメラでQRコードをスキャンするだけで直接アプリを起動して接続。Androidでは自動でローカルWeb版が開きます。
- **精密トラックパッド＆プレゼン操作**：カーソル移動、2本指スクロール、右クリック、スライド送りやショートカットに対応。
- **Xbox 360 / PS4 仮想ゲームパッド**：切替時に自動で横向きフルサイズ表示になり、触覚フィードバックと `ViGEmBus` により Steam 等のPCゲームでネイティブ認識されます。
- **メディアリモコン＆Dynamic Island**：アートワーク、再生バー、PC音量の同期に加え、Dynamic Island のリアルタイム波形表示に対応。
- **iPhone Duo 最適化**：ヒンジを避けた2画面分割で、入力＆ファイル受信、専用メディアコンソール、上トラックパッド＋下コントローラーの同時操作に対応。

> Windowsアプリはオープンソース無料（日本語・繁体字中国語・英語対応）で、ブラウザだけで使えるローカルWeb版も内蔵。iOS版は無料ダウンロード・広告なしで、縁側 Pro は **7日間無料試用**と**買い切り**に対応しています。

---

## クイックスタート（Windows 10 / 11）

1. [Releases](https://github.com/lancer1234/RemoteInputBridge/releases/latest) から **`RemoteInputBridge-Setup.exe`** をダウンロードして実行（自動起動・ファイアウォール・`ViGEmBus` 仮想ゲームパッドドライバを自動設定）。
2. 同じWi-Fi上のiPhoneで [App Store](https://apps.apple.com/app/remoteinput/id6843201241) から **縁側 - Engawa** をインストール。
3. アプリの自動検出、または **iPhone / Android の標準カメラ**でWindows画面のQRコードをスキャンして接続完了。

## プライバシー設計

- ファイル、スクリーンショット、入力テキスト、操作信号はすべてローカルWi-Fi上で直接通信し、外部サーバーには一切保存されません。
- パスワード入力欄は自動で除外されます。

## ソースからのビルド

追加SDK不要の C#（.NET Framework 4.8）で構築されています：

```powershell
.\build.ps1
```

出力ファイルは `bin\RemoteInputBridge-Setup.exe` と `bin\RemoteInputBridge.exe` に生成されます。

## ライセンス

[MIT License](LICENSE) の下で公開されています。
