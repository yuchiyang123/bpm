# 表單流程

拖曳設計表單、對應到流程圖的條件，發布後送件，由各關負責人一路簽到結束。

- 後端：.NET 9 minimal API＋EF Core＋SQLite（`api/`）
- 前端：Nuxt 4 SPA＋Nuxt UI（`web/`），建置成靜態檔後由後端同一個 port 提供
- 流程圖：後端用 GET 讀 toolAPI 的公開 API，發布時存一份快照；主站連不到也不影響已發布的表單

## 在本機執行

需要 Node 22 以上和 .NET 9 SDK。

```
npm start
```

打開 http://127.0.0.1:3240 。第一次會安裝套件並建置，要等一兩分鐘。換 port：設環境變數 `PORT`。

| 指令 | 用途 |
| --- | --- |
| `npm start` | 建置後執行，和正式環境一樣只有一個 port |
| `npm run dev` | 開發用，改了就更新。網頁 3240、API 5240 |
| `npm test` | 後端測試、型別檢查、前端測試 |

資料（SQLite 與上傳的檔案）在根目錄的 `data/`。停掉程式後刪掉這個資料夾，就會重新開始。

## 試一遍

1. 右上角選「周以安 申請人」，在工作台打開「採購與差旅申請」，填好後送出。
2. 案件頁會寫現在等誰，點旁邊的「切換成…」就換成那個人，填完按「完成這一關」。一直到結案。
3. 再送一件，在「主管簽核」選駁回，流程會走到「駁回通知」。
4. 右上角選「戴明哲 流程管理員」，到「表單設計」開新表單：拖元件、在「流程」選流程並產生元件、在「試跑」看路線，最後發布。

角色切換每個分頁各自記住，開兩個分頁就能同時扮演兩個人。

## 規則

- **關卡**有三種：自動通過、有指派才停（觸發了流程的指派規則才等人）、一定要處理。
- **並行與匯合**：匯合點會等所有還可能走到它的分支，而且只啟動一次。
- **每一關在一個案件裡只走一次**。流程繞回已完成的關卡時，案件會標成卡住並說明原因。
- **卡住**代表沒有任何出口的條件成立。案件頁會列出目前的值和各出口需要的值。
- **版本**：案件綁定送出當時發布的那一版，之後改表單或流程都不影響。
- 只有該關的負責角色能處理；兩個人同時送出時只有一個成功，另一個會收到提示。

## 設定

用環境變數或 `api/appsettings.json`。

| 名稱 | 預設 | 說明 |
| --- | --- | --- |
| `Auth__Mode` | `None` | `None` 時所有 API 都回 401；`DevSwitch` 開啟角色切換 |
| `Storage__Root` | `../data` | 資料庫與檔案的位置，在網站根目錄之外 |
| `Storage__MaxFileMb`、`Storage__TotalMb` | 10、1024 | 單檔與全部檔案的上限 |
| `Seed__Demo` | `true` | 啟動時補上示範表單（採購、請假） |
| `FlowApi__BaseUrl` | toolAPI 正式站 | 只會送 GET |
| `Roles` | 見設定檔 | 角色代號、名稱、用來猜負責人的關鍵字 |

`DevSwitch` 沒有任何保護：任何人都能選任何身分。不要用在外面連得到的網址。

## 接 Mini-SSO

1. 實作 `api/Identity/CurrentUser.cs` 的 `ICurrentUser`。`Id` 要固定不變，案件用它記錄是誰；`Roles` 放設定檔裡的角色代號。
2. 在 `api/Program.cs` 的 `switch (authMode)` 加一個 case 註冊它。
3. 前端改 `web/app/stores/session.ts` 的 `headers()`，帶上登入憑證。
4. 刪掉 `api/Identity/DevSwitch.cs` 和 `web/app/components/shell/identity.vue` 裡的切換清單。

## Docker

```
BPM_AUTH_MODE=DevSwitch docker compose up -d --build
```

只開在 `127.0.0.1:3240`，對外由 tunnel 轉進來。`BPM_AUTH_MODE` 沒設定就不會啟動，避免不小心把角色切換放上線。資料在 `bpm-data` volume。

## 目錄

```
api/Flow      流程引擎（純函式，沒有資料庫）、條件、流程分析、讀取 toolAPI
api/Forms     表單結構、填寫檢查、發布前檢查、版本
api/Cases     送件、處理關卡、時間軸、待辦
api/Identity  目前是誰；角色切換全部在 DevSwitch.cs
api.Tests     引擎、權限、並行、檔案的測試
web/app       畫面；design/ 是設計器，form/ 是填表，flow/ 是流程圖
scripts       啟動指令；make-demo-form.mjs、make-leave-form.mjs 產生示範表單與內建流程
```
