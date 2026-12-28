# Mochi & the Dot

糯米貓是 Windows 桌面上的動物游標。紅點中心就是實際點擊的位置。移動滑鼠時，小動物會轉身追趕紅點，停下來就坐著盯住它。

**[下載 Windows 免安裝版 ZIP](https://github.com/LIA0o0o0/Mochi-the-Dot/releases/latest/download/MochiCursor-Windows.zip)** · [查看版本更新](https://github.com/LIA0o0o0/Mochi-the-Dot/releases)

適用於 Windows 10 或 11，需有 .NET Framework 4.8。下載後將 ZIP 全部解壓縮，按兩下 `MochiCursor.exe` 即可啟動。更新前請先在工作列通知區的貓臉圖示按右鍵，選「結束糯米貓」。

![糯米貓、柴犬、白兔與小熊貓追紅點和拍爪的動畫](docs/Mochi-Pets.gif)

[小黑貓追紅點](docs/Mochi.gif) · [三花貓理毛與伸展](docs/Grooming-Calico.gif)

## 開始使用

首次啟動會開啟「糯米貓設定」。之後可按兩下工作列通知區的貓臉圖示，或再次執行 `MochiCursor.exe`。設定會立即套用並自動儲存。

- **角色** 點選頭像即可切換糯米貓、柴犬、白兔或小熊貓。新角色使用專屬立體造型。切回糯米貓時會恢復原本的毛色與造型，其他互動設定由四隻動物共用。
- **滑鼠互動** 可分別開關拍爪、長按、拖曳推拉、定向翻滾等十種動作。飛撲靈敏度可調整為 1%～100%，預設 50%。
- **待機動作** 可分別選擇舔毛、洗臉、抓耳朵與伸懶腰。角色會隨機輪替已開啟的動作，間隔可調整為 1～30 秒，預設 3 秒。
- **暫停或繼續** 按 `Ctrl + Alt + M`。要結束程式，在貓臉圖示按右鍵，選「結束糯米貓」。

紅點和貓掌模式會暫時替換 Windows 標準指標，並啟動一個用來還原指標的輔助程序。暫停或結束時會還原系統指標。更多選項請見[使用說明](使用說明.txt)。

## 開發與測試

程式使用 C# 和 Windows Forms。建置腳本會呼叫 .NET Framework 的 C# 編譯器，並產生圖示和執行檔。重新建置前請先結束執行中的糯米貓。

若要從原始碼建置，請在專案根目錄開啟 Windows PowerShell，執行以下兩行。

```powershell
.\Build.ps1
.\MochiCursor.exe
```

| PowerShell 指令 | 用途 |
| --- | --- |
| `.\Build.ps1 -Test` | 建置後測試動作、設定與桌面視窗，需要互動式 Windows 桌面 |
| `.\Build.ps1 -Preview` | 在專案根目錄產生動作預覽 `Mochi.gif` 和四種角色的 `Mochi-Pets.gif` |
