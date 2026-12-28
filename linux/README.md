# Mochi & the Dot · Ubuntu 版

支援目標是 Ubuntu Desktop 22.04 和 24.04 的 x86-64 電腦。Linux 版和 Windows 版共用角色模型、動作、游標位置計算、設定與音效。Linux 版另附 Mono 執行環境和繁中字型，不必安裝開發工具。

## 下載及啟動

**[下載 AppImage](https://github.com/LIA0o0o0/Mochi-the-Dot/releases/latest/download/MochiCursor-Linux.AppImage)**

把檔案放在你打算長期使用的位置。在檔案上按右鍵，開啟「屬性」，勾選允許執行，然後按兩下。也可以在該資料夾開啟終端機執行以下指令。

```bash
chmod +x MochiCursor-Linux.AppImage
./MochiCursor-Linux.AppImage
```

如果 AppImage 無法掛載，改用 **[下載免安裝壓縮檔](https://github.com/LIA0o0o0/Mochi-the-Dot/releases/latest/download/MochiCursor-Linux.tar.gz)**。在下載位置執行以下兩行，或用檔案管理員解壓縮，開啟資料夾中的 `AppRun`。保留整個資料夾。

```bash
tar -xzf MochiCursor-Linux.tar.gz
./MochiCursor-Linux/AppRun
```

不需要 sudo。更新前請先在設定中按「結束程式」，或從桌面選單結束 Mochi。若移動檔案，從新位置再啟動一次即可。

## 桌面模式

在終端機輸入 `echo "$XDG_SESSION_TYPE"` 可查看現在使用的工作階段。

- **x11**　執行後即可使用。沒有通知區時，重新執行相同檔案即可打開設定。程式透過 X11 讀取滑鼠位置、按鍵和捲動，並註冊暫停快捷鍵。
- **wayland**　支援 Ubuntu 預設的 GNOME Shell 42 或 46。首次執行會詢問是否安裝使用者層級的 Mochi 擴充功能。這個元件會在桌面上繪圖，把游標座標、滑鼠按鈕和捲動等狀態透過本機管線交給動畫程式，並在停止時還原游標。設定視窗需要 XWayland。
- 若 GNOME 尚未辨識新安裝的擴充功能，請登出再登入，然後重新執行 Mochi。若先前關閉了使用者擴充功能，請在 GNOME 的「擴充功能」中啟用 Mochi & the Dot。沒有圖形提示時，可從終端機執行 `./MochiCursor-Linux.AppImage --install-extension` 確認安裝。
- 若不想安裝擴充功能，或使用其他 Wayland 桌面，可在登入畫面選取帳號後，按齒輪並選擇 **Ubuntu on Xorg** 再登入。

## 使用及差異

按一下頭像切換糯米貓、柴犬、白兔或小熊貓。「外觀」提供原游標、紅點和貓掌。「滑鼠互動」和「待機動作」保留各項開關、飛撲靈敏度、待機間隔與入睡時間。音效預設關閉，使用系統的 PulseAudio 或 PipeWire Pulse 音訊服務。

- 按 `Ctrl + Alt + M` 暫停或繼續。若快捷鍵已被占用，請使用設定視窗的按鈕。
- 若看不見角色，請先檢查暫停狀態、桌面模式和 GNOME 擴充功能。重新執行啟動檔可再開啟設定。也可從終端機對同一個啟動檔加上 `--quit`。
- Linux 依輸出音量變化觸發角色反應。音量已達上限時，按鍵可能沒有反應。忙碌提示依 X11 游標名稱或 Wayland 的游標動畫判斷。
- X11 無法可靠地讓截圖工具略過角色。GNOME Wayland 可在偵測到內建截圖或分享時嘗試隱藏，但第三方工具未必適用。需要乾淨畫面時，請先暫停。
- 取代指標時，紅點或貓掌由桌面圖層繪製。高負載時顯示可能落後實際點擊位置。遊戲、鎖定畫面和自行繪製游標的軟體可能有不同行為。

## 停用與移除

結束程式後，可在 GNOME「擴充功能」停用 Mochi。若要移除隨附的擴充功能，請先執行以下指令，再刪除 AppImage。壓縮檔版可改用 `./MochiCursor-Linux/AppRun --remove-extension`。

```bash
./MochiCursor-Linux.AppImage --remove-extension
```

預設設定檔為 `~/.config/mochi-cursor/preferences.ini`。GNOME 擴充功能安裝在使用者的資料目錄 `gnome-shell/extensions/mochi-cursor@mochi-the-dot.github.io`，並透過設定目錄內的 `launcher` 記住啟動位置。這些位置遵循 XDG 環境變數。

## 建置與測試

在 Ubuntu 22.04 x86-64 上安裝 [CI 工作流程](../.github/workflows/desktop.yml) 列出的建置相依套件，從專案根目錄執行以下兩行。

```bash
bash linux/build.sh
bash linux/package.sh
```

第一步編譯共用的 C# 動畫程式、音量與通知區元件，產生兩個 GNOME 版本的擴充功能並跑動作測試。第二步產生 AppImage 和免安裝壓縮檔。CI 在兩個 Ubuntu 版本以虛擬螢幕測試實際打包成品。請只在隔離的測試桌面執行滑鼠模擬腳本。
