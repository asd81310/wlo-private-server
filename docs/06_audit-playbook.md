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
