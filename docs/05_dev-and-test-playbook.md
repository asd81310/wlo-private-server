# 05. Dev & Test Playbook（建置、測試、Log 與踩坑備忘）

---

## 1. 編譯與部署
- 語法限制：**嚴格使用 C# 5（`/langversion:5`）**，不可使用 C# 6+ 語法（`?.`、`$"..."`、expression-bodied members 等）。
- 建置前須先關閉執行中的 `Wonderland Private Server.exe`（否則覆寫鎖檔）。
- 建置並部署到 `D:\Game\WLO\server\`：
  ```powershell
  powershell -ExecutionPolicy Bypass -File D:\Game\WLO\server_src\build.ps1 -Deploy
  ```

---

## 2. 本機啟動與停止
- **一般玩家／實機測試**：直接執行 `D:\Game\WLO\一键启动.bat`（依序啟動 MariaDB `3306` → 伺服端 `6414` → `aLogin.exe`）與 `D:\Game\WLO\一键停止.bat`。
- **獨立啟動資料庫（MariaDB 10.11）**：
  ```powershell
  D:\Game\WLO\mysql\bin\mysqld.exe --defaults-file=D:\Game\WLO\mysql\my.ini --basedir=D:\Game\WLO\mysql --datadir=D:\Game\WLO\mysql\data
  ```
- **資料庫連線參數**：`127.0.0.1:3306` / DB `wlo` / User `wlodbadmin` / Pass `0penf1r3`。

---

## 3. 自動化回歸測試（6 套套件）
> **測試原始碼已納入版控 `tests/`**（`tests/Phase3B..3F/`、`tests/Phase4/` 依領域拆檔、共用 `tests/common/TestEnv.cs`），編譯輸出在 `tests/build/`（gitignored）。一鍵執行：`powershell -ExecutionPolicy Bypass -File D:\Game\WLO\tools\dev.ps1`（停服 → 建置部署 → 確保 MariaDB → 編譯並跑全部套件 → 摘要）。常用參數：`-SkipBuild`、`-BuildOnly`、`-Suite 3E,4`、`-TestFilter Tent`（Phase4 方法名稱子字串）。Phase4 每個測試以 `Phase4Ctx.Reset()` 取得全新 Player/DB 資料，互不污染；新增測試請加在 `tests/Phase4/<領域>Tests.cs`，命名 `T##_<領域>_<編號>(Phase4Ctx c)`。
- `TestPhase3B.exe` — 任務條件分支、步驟推進、MariaDB `charquest`/`charunlocks`
- `TestPhase3C.exe` — 技能表、`Send_5_3`、`charskills`、屬性相剋/護盾/AoE、`dp == 4` 戰後回呼
- `TestPhase3D.exe` — 寵物/坐騎/載具與 `charpets`
- `TestPhase3E.exe` — `Compound.dat` 鍊金、寵物裝備與倉庫存檔
- `TestPhase3F.exe` — `Compound2.dat` 工作台製造、小屋帳篷與家具持久化
- `TestPhase4.exe` — 組隊共戰、原子交易、好友、轉職、任務傳送、合擊 `AC 50,1`、自動註冊、可破壞物件 `AC 22,1 & w1==3`
- `AuditAC23` ＋ `AuditArch` ＋ `AuditEve`（`tools/dev.ps1` 預設自動執行，可用 `-SkipAudit` 略過）— `tools/audit_item_protocol.py`（商城/AC23 協定覆蓋）、`tools/audit_arch.py --baseline tools/audit_arch.baseline.json`（跨模組靜態架構稽核）與 `tools/audit_eve_coverage.py --baseline tools/audit_eve_coverage.baseline.json --summary-only`（全 1,107 張地圖 `eve.Emg` 條件／動作碼覆蓋與分支可達性稽核，無 `server\Data\eve.Emg` 時自動略過；規則與基線維護詳見 `docs/06_audit-playbook.md`）

### 常見測試地雷
1. **切勿把 `wlo.pserver.core.dll` / `PhoenixData.dll` / `Wonderland Private Server.exe` / `RCLibrary.dll` / `MySql.Data.dll` 複製到 `scratch\`**：否則測試會載入舊版 DLL 而非 `D:\Game\WLO\server\` 最新部署版。統一用 `AppDomain.CurrentDomain.AssemblyResolve`（加 `[ThreadStatic] _inResolve` 防遞迴）從 `D:\Game\WLO\server\` 載入。
2. **MySql.Data 8.0.33 BindingRedirect**：任何連線 MariaDB 的獨立測試 `.exe`，同目錄須配有 `.exe.config`（複製自 `D:\Game\WLO\server\Wonderland Private Server.exe.config`），將 `MySql.Data 0.0.0.0-6.9.7.0` 重導至 `8.0.33.0`。
3. **驗證封包不需走真實 Socket 編碼**：測試 `CreateTestPlayer` 設定 `is_sending = true`，所有 `Player.Send` 封包會直接排入 `Client3.m_OutgoingPackets`，透過反射 `TryDequeue` 即可精準驗證每個封包 byte。

---

## 4. 除錯 Log 對照（`D:\Game\WLO\server\Logs\`）
| Log 檔案 | 用途 |
| :--- | :--- |
| `_ac_dispatch.log` | 客戶端送入的所有 Action Code 明細 |
| `_unhandled.log` | `[UNHANDLED]` 未實作 AC 或 switch default subcode 之原始 hex（對應 `PacketTrace`） |
| `_packet_firstseen.log` | 每次開服首次出現之 `(AC, sub)` 原始 hex 與處理器名稱（`NO-HANDLER` 表尚未實作） |
| `_packet_trace.log` | 單一玩家 C→S / S→C 完整 Hex Trace（於執行檔旁建立 `trace.cfg` 熱重載啟用，刪檔即關閉） |
| `_ac20_debug.log` | NPC 點擊、冷卻跳過、踩傳點與 `Teleport` 紀錄 |
| `_quest_debug.log` | 任務分支命中、旗標讀寫、`GiveItem`、`PropState`、`AutoPropBreak`、`dp == 4` 戰後回呼 |
| `_battle_debug.log` | 開戰、技能、合擊、掉落、升級與離戰 |
| `_pet_debug.log` | 寵物入隊、出戰、捕捉與 `charpets` 存讀檔 |
| `_ac23_debug.log` / `_ac32_debug.log` / `_ac09_debug.log` | 背包合成、表情與創刪角 |
| `_writeplayer_debug.log` / `_loadfinal_debug.log` | 角色登入讀檔與登出存檔明細 |

---

## 5. Protocol-First 新功能解析與逆向工具鏈
標準開發節奏（先確認雙向協定與靜態資料再動手）：
1. **抓封包**：實機點擊觸發後看 `_unhandled.log` / `_packet_firstseen.log`，必要時於 `server\trace.cfg` 寫入角色名或 `CharID`（可加 `ac=62,25`）開啟 `_packet_trace.log`。
2. **查 Client**：執行 `powershell -ExecutionPolicy Bypass -File D:\Game\WLO\tools\re.ps1 ac <N>`（單次 JVM 啟動同時列出 RECV/SEND 跳表與反編譯；亦支援 `aclist`、`decompile`、`pseudo`、`disasm`、`xref`、`bytes`、`jt`、`func` 及 `-Batch`）。
3. **查靜態資料**：執行 `python D:\Game\WLO\tools\wlo_inspect.py <item|npc|mark|recipe|eve> ...` 反查 `Item.dat`、`Npc.dat`、`Mark.dat`、`Compound2.dat`、`eve.Emg`。
4. **寫規格與測試**：將驗證後格式寫入 `docs/02_opcode-index.md` / `docs/04_client-structs-and-eve.md`，實作後於 `tests/Phase4/` 補測試並跑 `tools\dev.ps1`。

- **Ghidra 12.2 參數化查詢**：`D:\Game\WLO\tools\re.ps1` ＋ `D:\Game\WLO\tools\ghidra_scripts\InspectWlo.java`（專案 `D:\Game\WLO\ghidra_out\project\wlo`，`-readOnly` 安全查詢）
- **靜態資料 CLI**：`D:\Game\WLO\tools\wlo_inspect.py`
- **動態除錯（32-bit `aLogin.exe`）**：`D:\Tools\x64dbg\release\x32\x32dbg.exe`
- **記憶體結構檢視**：`D:\Tools\ReClass.NET\x86\ReClass.NET.exe`
- **二進位結構檢視**：`C:\Program Files\ImHex\imhex-gui.exe`
- **封包時間軸**：`C:\Program Files\Wireshark\Wireshark.exe`
- **Hook 腳本**：`frida` ＋ `D:\Game\WLO\tools\frida_trace.py`
- **PE 辨識**：`D:\Tools\DIE\die.exe`
---

## 6. 伺服器內建本機 Web GM 後台（`http://127.0.0.1:8088/`）
- **啟動方式**：伺服端 `Wonderland Private Server.exe` 啟動完成後會自動以 `TcpListener` 僅綁定本機迴路 `127.0.0.1:8088`（免系統管理員權限／免 `URLACL`，無外部 DLL 相依），關閉伺服器時自動釋放。
- **快速開啟**：可直接在 WinForms 主視窗點擊 **「開啟 GM 後台」** 按鈕，或於本機瀏覽器開啟 `http://127.0.0.1:8088/`。
- **前端部署**：前端為單頁離線檔 `server_src/data/gm_panel.html`（不依賴外部 CDN）。執行 `server_src/build.ps1 -Deploy` 時會自動同步至 `D:\Game\WLO\server\data\gm_panel.html`。
- **六大分頁功能（線上即時同步免重登）**：
  1. **角色與點數**：線上角色自動置頂鎖定；支援線上／離線修改商城點數 `IM`（同步 `AC 75,3/9`）與金幣（同步 `AC 26,4`）、等級與五維屬性（`AC 8,1`）、轉生/職業、全補滿、強制脫戰、解除卡點、和平拉麵免遇敵與強制存檔。
  2. **道具與背包**：中文模糊／ID／分類搜尋 `Item.dat`、即時發放 `1..50` 個道具、單格刪除或清空背包。
  3. **地圖傳送**：透過 `SceneDataLoader` 搜尋 `Data/SceneData.Dat` 繁中地名並即時傳送（附威靈村 12000／克蘭村 11000／基督村 13000／遊樂場 11094／練功島 10066 快捷鈕）。
  4. **夥伴管理**：搜尋 `Npc.dat` 召喚夥伴（自動配專武）、調整等級／友好度／補滿／出戰／原地轉生（`PetHelper.RebornPetInPlace`）與移除。
  5. **技能與任務旗標**：搜尋學習或調整技能（`1..30` 級），以及新增／修改／刪除（設為 `0`）`charquest` 任務旗標。
  6. **商城上架與自訂禮包熱重載**：線上增刪改價 `data/mall.csv`（原子寫回並即時推送 `AC 75,1` 給所有線上玩家），以及編輯 `data/custom_boxes.csv` 自訂禮包固定／權重隨機獎勵（優先權高於動態解析，儲存即熱重載）。
