<p align="center">
  <a href="README.md">繁體中文</a> · <a href="README.en.md">English</a> · <strong>日本語</strong>
</p>

# 縁側 - Engawa
*(旧称 RemoteInputBridge)*

**iPhone・iPad・MacとWindowsをつなぐ、静かな「縁側」。**

同じローカルWi-Fiにつなぐだけで、WindowsとiPhone・iPad・Macの間でファイル、写真、動画、4Kスクリーンショットを双方向に無劣化転送。QR不要のワンタップLAN承認ペアリングやMacの全画面ドラッグ＆ドロップ送信、リアルタイム入力・音声入力、120Hzマルチタッチトラックパッド、メディアリモコン、Xbox / PS4 仮想ゲームパッド、さらに iPhone Duo / iPad 向け2画面レイアウトまでひとつに完結。クラウド不要・広告なし・サブスクなし。

**[App Store で入手（iPhone / iPad / Mac）](https://apps.apple.com/app/remoteinput/id6843201241)** · **[Windows版をダウンロード](https://github.com/lancer1234/Engawa/releases/latest)** · [公式サイト](https://makotolab.tw/projects/engawa/?lang=ja) · [プライバシーポリシー](https://makotolab.tw/privacy/)

<p align="center">
  <img src="docs/screenshots/ja/hero-showcase.jpg" alt="縁側 - Engawa 概要" width="100%" />
</p>

---

## Mac版スクリーンショット（macOS 14+）

<p align="center">
  <img src="docs/screenshots/ja/mac_01_workspace_light.jpg" alt="縁側 Mac専用2カラム画面とFinderドラッグ送信" width="100%" />
</p>

<p align="center">
  <img src="docs/screenshots/ja/mac_02_media_dark.jpg" alt="縁側 Macメディアリモコン" width="48%" />
  <img src="docs/screenshots/ja/mac_03_pairing_light.jpg" alt="縁側 MacワンタップLANペアリング" width="48%" />
</p>

---

## iPhone / iPhone Duo / iPad スクリーンショット

<table>
  <tr>
    <td align="center" width="33%"><img src="docs/screenshots/ja/01_sync_light.jpg" alt="リアルタイム入力" /></td>
    <td align="center" width="33%"><img src="docs/screenshots/ja/05_clipboard_light.jpg" alt="ファイルと4Kスクショ" /></td>
    <td align="center" width="33%"><img src="docs/screenshots/ja/02_media_dark.jpg" alt="メディア操作" /></td>
  </tr>
  <tr>
    <td align="center" width="33%"><img src="docs/screenshots/ja/03_gamepad_dark.jpg" alt="Xbox / PS4 コントローラー" /></td>
    <td align="center" width="33%"><img src="docs/screenshots/ja/04_trackpad_light.jpg" alt="120Hz ワイヤレストラックパッド" /></td>
    <td align="center" width="33%"><img src="docs/screenshots/ja/04_duo_dual_gamepad_dark.jpg" alt="iPhone Duo 上マウス＋下ゲームパッド" /></td>
  </tr>
</table>

<p align="center">
  <img src="docs/screenshots/ja/01_duo_split_light.jpg" alt="iPhone Duo 上下2画面" width="48%" />
  <img src="docs/screenshots/ja/02_duo_media_tabletop_dark.jpg" alt="iPhone Duo メディアコンソール" width="48%" />
</p>

---

## 主な機能

- **双方向・無劣化ファイル直接転送（Windows ↔ iPhone / iPad / Mac）**：
  - **Windows → Apple端末**：右クリック「縁側 (Engawa)：スマホへ送信」やドラッグ＆ドロップで複数ファイルを原画質のまま送信。一括保存・着信通知に対応。
  - **Apple端末 → Windows**：iPhone / iPad のシステム共有シート（アプリアイコン列「縁側」・下部アクション列「Windowsへ送信」）、アプリ内の複数選択、さらに **Mac の Finder からウィンドウ全面へのドラッグ＆ドロップ**で大容量動画や任意ファイルを `POST /upload` へストリーミング送信（メモリ消費なし・Windows側着信通知対応）。
- **Mac専用デスクトップUI（macOS 14+）**：リアルタイム入力・クリップボード履歴・メディアリモコン・全画面ドラッグ送信を2カラムに凝縮。デスクトップに不要なゲームパッドやトラックパッド画面を除いた軽快な設計です。
- **QR不要のワンタップLAN承認ペアリング**：設定画面で自動検出されたPCを選び、Windows側の「許可」を押すだけで安全に接続（PC再起動後のIP変更も自動修復）。Apple Universal Links（`makotolab.tw/pair`）対応の標準カメラQRスキャンも引き続き利用でき、Androidでは自動でローカルWeb版が開きます。
- **PCスクリーンショットを原画同期**：Windowsで画像をコピー（`Ctrl + C`）すると最新12枚が自動同期され、ワンタップでコピーや写真ライブラリへ保存できます。
- **リアルタイム入力＆URL共有**：Windowsの入力欄をクリックするだけでiPhone・iPad・Macから即座に入力・音声入力。Chrome/Edgeで `Ctrl + Alt + S` を押すと現在のWebページをSafariへ送信できます。
- **120Hzトラックパッド＆250Hzカーソル補間（iPhone / iPad）**：iOS側の60〜120Hz `CADisplayLink` 同期サンプリングとWindows側250Hz微細補間により、極めて滑らかな操作感を実現。2本指スクロール、右クリック、スライド送りにも対応。
- **Xbox 360 / PS4 仮想ゲームパッド（iPhone / iPad）**：切替時に自動で横向きフルサイズ表示になり、触覚フィードバックと `ViGEmBus` により Steam 等のPCゲームでネイティブ認識されます。
- **メディアリモコン＆Dynamic Island**：アートワーク、再生バー、PC音量の同期を Mac・iPhone・iPad すべてで利用可能。iPhoneでは Dynamic Island のリアルタイム波形表示にも対応します。
- **iPhone Duo / iPad 2画面最適化**：iPhone Duoのヒンジを避けた配置やiPadの縦横自動2画面分割で、入力＆ファイル受信、メディアコンソール、上トラックパッド＋下コントローラーの同時操作に対応。

> Windowsアプリはオープンソース無料（日本語・繁体字中国語・英語対応）で、ブラウザだけで使えるローカルWeb版も内蔵。Apple版（iPhone / iPad / Mac）は無料ダウンロード・広告なしで、縁側 Pro は **7日間無料試用**と**ユニバーサル買い切り（iPhone / iPad / Mac共通）**に対応しています。※ゲームパッド・トラックパッド・Dynamic Island は iPhone / iPad 専用機能です。

---

## クイックスタート（Windows 10 / 11）

1. [Releases](https://github.com/lancer1234/Engawa/releases/latest) から最新の **`RemoteInputBridge-Setup.exe`**（v1.6.3+）をダウンロードして実行（自動起動・ファイアウォール・`ViGEmBus` 仮想ゲームパッドドライバを自動設定）。
2. 同じWi-Fi上の iPhone・iPad・Mac で [App Store](https://apps.apple.com/app/remoteinput/id6843201241) から **縁側 - Engawa** をインストール。
3. アプリの「設定 → 自動検出されたPC」をタップしてWindows側で「許可」を押すだけで接続完了（または **iPhone / Android の標準カメラ**でQRコードをスキャン）。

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
