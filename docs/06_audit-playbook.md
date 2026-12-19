# 06. Static Architecture Audit Playbook（`tools/audit_arch.py`）

> 目的：在不啟動 MariaDB、不需連網、不執行遊戲伺服器的前提下，於本機與 `tools/dev.ps1` 流程中自動攔截四類高頻架構回歸，並搭配基線檔 `tools/audit_arch.baseline.json` 確保「既有債務受控、任何新增違規立即 FAIL」。

---

## 1. 快速指令

```powershell
# 預設稽核（對照基線，僅新增違規回傳 exit 1）
python tools/audit_arch.py --baseline tools/audit_arch.baseline.json

# 更新基線（僅於刻意清理既有項，或經審核確認需納管既有項時執行）
python tools/audit_arch.py --update-baseline

# 隨全量測試一併執行（位於 AuditAC23 之後，受 -SkipAudit 控制）
powershell -ExecutionPolicy Bypass -File tools\dev.ps1
```

---

## 2. 四條稽核規則

| 規則 ID | 掃描範圍 | 檢查內容 | 修正方式 |
| :--- | :--- | :--- | :--- |
| `session-cleanup` | `server_src/`（排除 `DataFiles/`、`PhoenixData/`） | 宣告為 `static ... (Concurrent)?Dictionary<uint, ...>` 的欄位，檢查其所屬類別是否有在 `WorldServer.CleanupPlayerSession` 被直接呼叫清理（自動略過 `MapId`/`ItemId`/`NpcId` 等明顯非 `charId` 鍵）。 | 在 `WorldServer.CleanupPlayerSession` 加入清理呼叫；若該字典為全域快取或刻意跨連線保留，請加註 `// [GLOBAL-CACHE]` 或 `// [SESSION-PERSIST]`。 |
| `missing-client-sync` | `server_src/` | 直接呼叫 `Player.GainExp(...)`（非 `GainExpAndSync`、非 `Player.cs`/`PetData.cs`、非寵物接收者）但同一方法內無 `Send8_1(`；或呼叫 `RebornPetInPlace(`（非 `PetHelper.cs`）但同一方法內無 `RefreshRebornPetClient(`。 | 改呼叫 `player.GainExpAndSync(exp)`，或確認同一方法內已呼叫 `Send8_1(...)` / `RefreshRebornPetClient(...)`。 |
| `swallow-exception-critical` | `ActionCodes/`、`QuestEventEngine.cs`、`MallBoxHelper.cs` | 空白 `catch { }` / `catch (...) { }`（去註解後無任何語句）且對應 `try` 區塊內含 `RemoveItem(`、`SavePetsNow(` 或 `SetGold(`。 | 於 `catch` 區塊補上錯誤 Log（切勿靜默吞掉道具扣除、寵物存檔或金幣變動例外）。 |
| `duplicate-ac-sub` | `server_src/WonderlandPrivateServer/**/AC*.cs` | 多檔重複宣告相同 `AC<N>` 類別或 `override int ID`，或同一 `switch` 區塊內出現重複 `case N:`。 | 合併重複的 AC 類別或移除重複的 `case` 分支。 |

---

## 3. 豁免標註（`session-cleanup`）

若新增的 `static Dictionary<uint, ...>` / `ConcurrentDictionary<uint, ...>` 屬於**跨玩家共用快取**或**刻意保留至伺服器重啟的狀態**，可在宣告行或其上方 1–2 行加上標註：

```csharp
// [GLOBAL-CACHE] 以 npcId 為鍵的唯讀模板快取，不綁定玩家連線
private static readonly ConcurrentDictionary<uint, MyTemplate> _templates = new ConcurrentDictionary<uint, MyTemplate>();

// [SESSION-PERSIST] 跨斷線保留的冷卻紀錄（由背景排程定期過期）
private static readonly ConcurrentDictionary<uint, DateTime> _cooldowns = new ConcurrentDictionary<uint, DateTime>();
```

標註不區分大小寫，支援 `[GLOBAL-CACHE]` 與 `[SESSION-PERSIST]`。

---

## 4. 基線檔（`tools/audit_arch.baseline.json`）維護流程

1. 正常開發若觸發 `AUDIT FAILED`，優先**修復程式碼**而非直接更新基線。
2. 當你修復了基線中既有的違規項，執行稽核時會顯示 `[FIXED]` 提示；此時再執行 `python tools/audit_arch.py --update-baseline` 縮減基線並隨 PR 提交。
3. 基線鍵值不含行號（例如 `file:field`、`file:method:catch(...)`），一般重排空行或註解不會造成基線漂移。
---

## 5. `eve.Emg` 靜態覆蓋與可達性稽核（`AuditEve` / `tools/audit_eve_coverage.py`）

> 目的：掃描 `server/Data/eve.Emg` 全部 1,107 張地圖的 `sec[4]` 事件與 `sec[9]` 前置事件，核對 `QuestEventEngine.cs` 現行條件／動作碼白名單與分支選取規則，搭配基線檔 `tools/audit_eve_coverage.baseline.json` 確保新增異常立即攔截；若環境無 `eve.Emg`（如雲端 CI）則預設安全略過（`exit 0`，可加 `--require-data` 強制失敗）。

### 快速指令

```powershell
# 首次建立或更新基線（需本機具備 server/Data/eve.Emg）
python tools/audit_eve_coverage.py --update-baseline

# 預設稽核（對照基線，僅基線外新增項目回傳 exit 1；基線不存在時輸出完整報告並回傳 exit 0）
python tools/audit_eve_coverage.py --baseline tools/audit_eve_coverage.baseline.json

# 精簡摘要模式（tools/dev.ps1 在 AuditArch 之後自動執行）
python tools/audit_eve_coverage.py --baseline tools/audit_eve_coverage.baseline.json --summary-only

# 無資料檔環境自我驗證（以記憶體合成 EvEvent 驗證三條規則）
python tools/audit_eve_coverage.py --self-test
```

### 三條稽核規則

| 規則 ID | 掃描範圍 | 檢查內容 | 修正／處置方式 |
| :--- | :--- | :--- | :--- |
| `unknown-condition` | 全圖 `sec[4]`、`sec[9]` 所有分支條件 `words[0..4]` | 比對 `QuestEventEngine.EvaluateCondition`（`w0==0`、`w0<1000 && 30<=w1<=45`、`w0<1000 && w1==3`、`w0>=1000`、`mapId>=30000` 副本變數、`w0==1`／`w0==2` 白名單、`w0=3..999` 副本計數器）及戰鬥結果／小遊戲結果條件，彙總未命中之 `(w0, w1, op)` 與範例位置。 | 補齊 `QuestEventEngine.EvaluateCondition` 對應分支後同步更新本腳本白名單，或確認為原廠廢棄資料後以 `--update-baseline` 納管。 |
| `unknown-action` | 全圖 `sec[4]`、`sec[9]` 所有 `EvSubSub` 動作碼 | 核對 `QuestEventEngine.AdvanceSession` 已處理的 `dp in {1..18} \ {6}` 與關鍵子碼（如 `dp==1` 之 `d1`/`d2`、`dp==3/9/10/12/17` 子碼），標出 `dp==0`、`dp==6`、`dp>18` 或未知子碼。 | 於 `QuestEventEngine.AdvanceSession` 實作或安全記錄 no-op，並同步更新本腳本白名單。 |
| `shadowed-branch` | 全圖 `sec[4]` 非選項（掃描整組 `Conditions`）、非戰鬥結果、非小遊戲結果之點擊分支 | 內建非負整數區間可滿足性（Interval-SAT）互斥判定器，排除互斥分支後，依 `GetBranchSpecificity`、同分由上而下與 `IsPureStateSetupBranch` 串接規則，抓出被前序分支完全遮蔽的確定不可達分支（`map=<id>:ev=<id>:SUB#<a>->SUB#<b>`）；非 `--summary-only` 模式另附「由 specificity 解救之重疊分支」資訊摘要（不計入 FAIL）。 | 檢查前序條件是否過寬或旗標 `<`/`<=` 語義誤判，調整引擎規則或於基線追蹤原廠死分支。 |
