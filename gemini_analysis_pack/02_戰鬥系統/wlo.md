# 《飄流幻境 (WLO)》單機私服核心程式碼 — 深度健檢報告

> **適用環境**：C# 5 / .NET Framework 4.5（`csc.exe /langversion:5`）、本地 MariaDB（`wlo`）  
> **檢視範圍**：`00_專案現況與客戶端協議筆記.md`、`01_核心與登入系統.txt`、`02_戰鬥系統.txt`、`03_道具裝備與商店.txt`、`04_任務NPC與地圖事件.txt`、`05_帳篷與資料庫.txt`

---

## 一、 資料持久化與存檔漏洞

追蹤角色完整生命週期：**登入（`AC63` / `AC09` → `WorldServer.CommenceLogin`）→ 遊玩 → 登出（`AC63.Recv0` / `OnCharacterLeave` → `WritePlayer`）**，目前存在以下「只存記憶體」或「讀寫不對稱」的漏洞：

### 1. 帳號角色綁定、刪除密碼與商城扣點完全沒寫入資料庫
- **檔案／方法**：`UserDataBase.cs` → `Update_Player_ID(uint user, uint id, byte slot)`、`UpdateUser(uint user, string delete = null, ...)`
- **程式碼片段**：
  ```csharp
  Dictionary<string, string> dictionary = new Dictionary<string, string>();
  dictionary.Add(key, id.ToString());
  return true; // UpdateUser 同樣只建了 dictionary 就直接 return true;
  ```
- **成因**：兩個方法都是空殼，沒有呼叫 `Update(...)` 或參數化 SQL 執行 `UPDATE user`。
- **影響**：
  - `AC09.Recv1` 創角後重開伺服器，選角畫面找不到新角色且 `char_delete_code` 遺失。
  - `AC35.Recv2` 刪角後帳號欄位的 `character1ID` / `character2ID` 不會歸零。
  - `AC75.Buy` 商城消費扣除 `r.UserAcc.IM` 後呼叫 `UpdateUser`，重登點數會回溯（可無限刷商城道具）。
- **C# 5 修復方向**：在 `Update_Player_ID` 與 `UpdateUser` 中使用參數化 SQL（`DbParam`）實際執行 `UPDATE`：
  ```csharp
  if (user == 0 || string.IsNullOrEmpty(key)) return false;
  string sql = string.Format("UPDATE {0} SET {1} = @val WHERE {2} = @uid", TableName, key, DataBaseID_Ref);
  ExecuteNonQuery(sql, new DbParam("@val", id), new DbParam("@uid", user));
  return true;
  ```

### 2. 「回到選角畫面（登出）」未觸發存檔，且導致 `CharID` 錯亂覆寫別人的角色
- **檔案／方法**：`AC63.cs` → `Recv0(ref Player p, RecievePacket r)`；`Player.cs` → `CharID` 屬性
- **程式碼片段**：
  ```csharp
  // AC63.Recv0
  p.Slot = 0;
  p.UserAcc.UserName = "";
  p.UserAcc.DataBaseID = 0u;
  p.Send(Tools.FromFormat("bb", 63, 3));
  ```
  ```csharp
  // Player.cs
  public override uint CharID {
      get { return (base.Slot == 1) ? UserAcc.Character1ID : UserAcc.Character2ID; }
  }
  ```
- **成因**：`AC63.Recv0` 沒有呼叫 `cGlobal.gCharacterDataBase.OnCharacterLeave(p)` 存檔，也沒有退出地圖或清理 `BattleManager`；更危險的是把 `p.Slot` 設為 `0` 後，`Player.CharID` 的三元運算子會回傳 `UserAcc.Character2ID`。若玩家隨後斷線觸發 `OnCharacterLeave`，會把欄位 1 角色的資料寫進欄位 2 的 `CharID`（或存檔失敗）。
- **C# 5 修復方向**：在 `AC63.Recv0` 清空 `Slot` 與 `UserAcc` **之前**，先執行 `BattleManager.ForceClear(p.CharID)`、將玩家從 `p.CurMap` 移除，並呼叫 `cGlobal.gCharacterDataBase.OnCharacterLeave(p)` 完成存檔；同時將 `Player.CharID` 改為 `Slot == 1 ? Character1ID : (Slot == 2 ? Character2ID : 0u)`。

### 3. 登入載入流程覆蓋玩家 EXP 與 HP/SP，且 `TotalExp` 計算讀寫不對稱
- **檔案／方法**：`Player.cs` → `Load_CharacterInfo(Character data)`；`CharacterDataBase.cs` → `GetCharacterData(uint charID, ref Player t)`；`EquipManager.cs` → `TotalExp`、`CurExp`
- **程式碼片段**：
  ```csharp
  // Player.cs Load_CharacterInfo
  base.TotalExp = 0L;
  ...
  FillHP();
  FillSP();
  ```
  ```csharp
  // EquipManager.cs
  public long TotalExp {
      get { lock (m_Lock) { return Level * 6 + m_totalexp; } }
      set { lock (m_Lock) { m_totalexp = value; m_totalexp -= Level * 6; } }
  }
  ```
- **成因**：
  1. `Load_CharacterInfo` 寫死 `base.TotalExp = 0L` 且強制補滿血魔（`FillHP(); FillSP();`）。
  2. `GetCharacterData(uint charID, ref Player t)` 命中 `Cache` 時**只複製基本外觀與座標，完全漏讀 `stats` 與裝備**；即使走 DB 查詢也**漏讀 `potential`（潛力值）**。
  3. `TotalExp` 的 `set` 會減去當下計算的 `Level * 6`，但剛從 DB 讀檔時 `Job` 與 `m_totalexp` 的賦值順序會讓 `Level` 判定不準，且 `CurExp` 沒有在載入後同步重算（登入後 `m_currexp` 永遠是 `0`）。
  4. `EquipManager.CurExp` 升級給 `5` 點 `SkillPoints`，但 `BattleManager.FinishBattle` 升級給 `(newLv - oldLv) * 3` 點，兩處規則衝突。
- **C# 5 修復方向**：移除 `Load_CharacterInfo` 的 `TotalExp = 0L` 與強制補滿血魔；統一由 `EquipManager` 單一方法處理經驗增加與升級給點；若不打算啟用 `CharacterDataBase.Cache`，建議先移除 `Cache` 讀取分支以免誤觸過期或不完整快取。

### 4. 背包「多格物品」存檔遺失 `Parent` 佔位資訊，重登後會重疊覆寫
- **檔案／方法**：`Inventory.cs` → `InventoryDBData`、`AddItem`；`GameDataBase.cs` → `LoadFinalData(Player c)`
- **程式碼片段**：
  ```csharp
  // GameDataBase.cs LoadFinalData
  case 0u:
      if (num == 0) break;
      ...
      c.Inv[byte.Parse(dataTable.Rows[i]["pos"].ToString())].CopyFrom(invItem);
  ```
- **成因**：寬或高大於 1 的裝備／道具放入背包時，主格存 `ItemID`，佔用的其他格子只設定 `Parent = b`（`ItemID = 0`）。但 `InventoryDBData` 沒有存 `Parent`，`LoadFinalData` 讀到 `itemID == 0` 就直接跳過。重登後原本被佔用的附屬格變回空格，玩家再撿新物品就會直接疊上去覆寫。
- **C# 5 修復方向**：在 `LoadFinalData` 把主格填入 `c.Inv[slot]` 後，依 `invItem.Width` 與 `invItem.Height` 重新計算並標記附屬格的 `Parent = slot`（建議在 `Inventory` 新增 `RebuildOccupancy()` 方法統一重建）。

### 5. `WritePlayer` 背包與裝備用 `UPDATE` 而非 `INSERT/REPLACE`，缺失列會靜默遺失
- **檔案／方法**：`CharacterDataBase.cs` → `WritePlayer(uint charID, Player player)`
- **成因**：`WritePlayer` 對倉庫（`storID = 2`）採用 `DELETE` + `INSERT`，但對背包（`storID = 0`）與裝備（`storID = 1`）卻用 `UPDATE ... WHERE charID=... AND storID=... AND invIdx=...`。只要該角色當初沒有預先塞滿 50 格背包 + 6 格裝備列，該格物品會靜默更新 0 筆資料，登出即消失。
- **C# 5 修復方向**：將背包與裝備存檔也改為在單一 DB Transaction 內先 `DELETE FROM inventory WHERE charID = @cid AND storID IN (0, 1)`，再批次 `INSERT` 非空欄位。

### 6. 只存在記憶體、完全未接上資料庫的遊戲狀態
| 狀態 / 系統 | 現況說明 | 涉及檔案 |
|---|---|---|
| **人物配點（加點）** | 升級有給 `SkillPoints`，但無處理加點封包（無法消耗點數加到 `baseStr` 等） | `EquipManager.cs`（缺封包處理） |
| **任務進度與解鎖** | `VerifySetup()` 建了 `charquest`、`charunlocks`，但全專案無任何讀寫 SQL | `CharacterDataBase.cs`、`AC20.cs` |
| **帳篷與家具** | `VerifySetup()` 建了 `chartent`，但無讀寫邏輯；地板/牆壁顏色寫死記憶體 | `Tent.cs`、`CharacterDataBase.cs` |
| **角色技能與熟練度** | DB 無技能表，登入無載入已學技能，戰鬥也未消耗 SP | `WorldServer.cs`、`BattleManager.cs` |
| **即時存檔 / 定時存檔** | 僅在 `OnCharacterLeave` 存檔；若伺服器異常關閉，打怪 EXP/金幣/買賣全數遺失 | `WorldServer.cs`、`BattleManager.cs` |
| **資料表大小寫混用** | 建表用 `charactersextdata`，`WritePlayer` 寫 `charactersExtData`，在區分大小寫的 DB 環境會失敗 | `CharacterDataBase.cs` |

---

## 二、 併發、執行緒安全與崩潰風險

### 1. `WorldServer.MainLoop()`：非執行緒安全佇列與無例外保護（高機率整服當機）
- **檔案／方法**：`WorldServer.cs` → `OnLogin(Player client)`、`MainLoop()`、`GetMap(ushort ID)`
- **程式碼片段**：
  ```csharp
  if (QueuedPlayerLogin.Count > 0 && !(src = QueuedPlayerLogin.Dequeue()).isDisconnected())
  {
      CommenceLogin(src);
  }
  ```
- **成因**：
  1. `QueuedPlayerLogin` 是 `Queue<Player>`（非執行緒安全），Socket 執行緒 `Enqueue` 與 `MainLoop` 執行緒 `Dequeue` 同時執行會破壞內部陣列，拋出 `InvalidOperationException` 或讀到 `null` 觸發 `NullReferenceException`。
  2. `MainLoop()` 迴圈沒有 `try-catch`，且 `CommenceLogin` 在找不到地圖時會直接 `throw ex;`。只要任何一個玩家登入失敗或 `TickAll()` / `TickMobWandering()` 拋出例外，**`Mainthrd` 會直接終止**，全服卡死。
- **C# 5 修復方向**：將 `QueuedPlayerLogin` 改為 `ConcurrentQueue<Player>` 並用 `TryDequeue(out src)`；在 `MainLoop()` 每次迴圈的登入、戰鬥 Tick、地圖 Tick 外層加上獨立 `try-catch` 記錄 log，確保單一玩家異常不會拖垮主迴圈。

### 2. `GameMap.m_playerlist` 集合遍歷修改崩潰（`InvalidOperationException`）
- **檔案／方法**：`GenericMap.cs` → `TickMobWandering()`；`GameMap.cs` → `Warp_In`、`Warp_Out`、`Broadcast`、`Process`
- **程式碼片段**：
  ```csharp
  // GenericMap.cs TickMobWandering (跑在 MainLoop 執行緒)
  Player[] players = m_playerlist.ToArray();
  ...
  Broadcast(movePkt); // 內部呼叫 m_playerlist.ForEach(...) / .Where(...)
  ```
- **成因**：`m_playerlist` 是普通 `List<Player>`。`MainLoop` 執行緒定期在 `TickMobWandering()` 執行 `ToArray()` 與 `Broadcast`，同時 Socket 執行緒在玩家切圖或斷線時執行 `Warp_In`（`Add`）與 `Warp_Out`（`Remove`），極易拋出 `InvalidOperationException: Collection was modified`。
- **C# 5 修復方向**：在 `GameMap` 中針對 `m_playerlist` 的所有讀寫與 `Broadcast` 統一加上 `lock (mlock)`（在 `Broadcast` 中先 `lock (mlock)` 複製快照 `Player[] targets = m_playerlist.ToArray();`，離開 `lock` 後再逐一 `Send`，避免持鎖發包造成死鎖）。

### 3. `GameMap.onItemDrop` / `onItemPickup` 必炸 `ArgumentOutOfRangeException`
- **檔案／方法**：`GameMap.cs` → 建構子、`onItemDrop`、`onItemPickup`
- **程式碼片段**：
  ```csharp
  ItemsDropped = new List<Item>(255); // Count 仍為 0！
  ...
  if (num < b && ItemsDropped[i].ItemID == 0) // 直接用索引 0..255 存取
  ```
- **成因**：`new List<Item>(255)` 只配置 Capacity，元素數量為 `0`，一執行就越界；且 `onItemDrop` 建立 `DroppedItem` 後也沒有塞進 `ItemsDropped`。
- **C# 5 修復方向**：改為固定長度陣列 `new DroppedItem[256]` 並在建構子初始化每個元素，同時加上 `lock` 保護（移除原本不安全的 `QueuedTasks` 非同步延遲修改）。

### 4. `AC20` / `AC32` 靜態 `Dictionary` 多執行緒競態
- **檔案／方法**：`AC20.cs` → `_lastClick`、`_lastBuyWindow`、`_lastSellWindow`、`_lastNpcClick`；`AC32.cs` → `_lastDialog`
- **成因**：這 5 個靜態成員都是非執行緒安全的 `Dictionary<,>`，在多個 Socket 執行緒同時寫入時會損毀內部結構（拋出 `InvalidOperationException` 或導致 CPU 100% 無窮迴圈），且玩家離線後從未清除，會持續累積記憶體。
- **C# 5 修復方向**：全部改為 `ConcurrentDictionary<,>`，並在玩家登出／斷線時清除對應 `CharID` 的紀錄。

### 5. `BattleManager` 的空序列 `.Max()` 與空指標風險
- **檔案／方法**：`BattleManager.cs` → `DispatchNextTurn`、`StartWildBattle`、`FinishBattle`
- **程式碼片段**：
  ```csharp
  int maxMobLv = session.Mobs.Where(m => m.CurHP > 0).Max(m => (int)m.Level);
  ```
- **成因**：若 `session.Mobs` 中剛好沒有 `CurHP > 0` 的怪，`.Max()` 會拋出 `InvalidOperationException`。另外 `AC06.Recv1` 與 `AC02.Recv2` 呼叫 `p.CurMap.Broadcast(...)` 前未檢查 `p.CurMap != null`。
- **C# 5 修復方向**：先用 `.Where(m => m.CurHP > 0).ToList()` 檢查 `Count > 0` 再取最大值；所有 `p.CurMap` 存取前加上 `if (p.CurMap != null)` 檢查。

### 6. `Inventory` 邊界越界、移動吃裝與 `PhxItemDat` 空委派崩潰
- **檔案／方法**：`Inventory.cs` → `CanPlace`、`MoveItem`、`onItemCanceled`；`AC30.cs` → `DepositToSlot`；`PhxItemDat.cs` → `GetItemByID`
- **程式碼片段**：
  ```csharp
  // Inventory.cs CanPlace
  byte key = (byte)MatrixtoNumber(array[0] + i, array[1] + j);
  if (this[key].ItemID != 0 || this[key].Parent != 0) // 先存取 this[key] 才檢查邊界！
  {
      if (array[0] + (item.Height - 1) > 51 && array[1] + (item.Width - 1) > 6)
  ```
- **成因與風險**：
  1. `CanPlace` 先存取 `this[key]` 再檢查邊界（且邊界寫錯成 `> 51 && > 6`），放 2 格寬/高的道具在背包邊緣會直接 `IndexOutOfRangeException`。
  2. `Inventory.MoveItem` 與 `AC30.DepositToSlot` 都是**先 `RemoveItem` 刪除來源物品，再檢查目標格是否放得下**；若目標格已有不同道具，道具會直接被吃掉消失。
  3. `Inventory.onItemCanceled` 直接存取 `m_Items[slot]`（應為 `slot - 1` 且未檢查範圍）。
  4. `PhxItemDat.GetItemByID` 找不到道具時直接呼叫 `onDebug(...)`，未檢查 `if (onDebug != null)`，會拋出 `NullReferenceException`。
- **C# 5 修復方向**：`CanPlace` 應在存取 `this[key]` 前先檢查 `row < 1 || row > 10 || col < 1 || col > 5`；`MoveItem` 與 `DepositToSlot` 應先驗證目標格可放入（或實作交換/失敗回滾）再刪除來源。

### 7. `CharacterDataBase` 的 SQL Injection、N+1 效能與「誤刪整張表」風險
- **檔案／方法**：`CharacterDataBase.cs` → `VerifySetup()`、`WriteNewPlayer`、`WritePlayer`、`DeleteCharacter`、`GetCharacterData`、`LockName`
- **成因與風險**：
  1. **毀滅性建表邏輯 (`VerifySetup`)**：當 `GetDataTable("select " + key + " from characters") == null` 時（例如 DB 暫時連線失敗或鎖表超時），會直接執行 **`drop table if exists ...` 把整張資料表與所有玩家存檔刪光**！
  2. **SQL Injection**：`WriteNewPlayer`、`WritePlayer`、`GetCharacterData`、`DeleteCharacter` 大量使用字串拼接，若角色名稱或暱稱含單引號 `'` 會直接報錯或被注入。
  3. **無 Transaction 與 N+1 查詢**：`WritePlayer` 單次登出執行超過 100 次獨立 SQL 請求，無 Transaction 保護；且若底層 `RCLibrary.Core.DataBase` 共用單一 `MySqlConnection`，多執行緒同時讀寫會發生 `DataReader` 衝突或連線洩漏。
  4. **`LockName` 記憶體洩漏**：`client_requested_names` 是無鎖 `List<string>`，創角失敗或斷線未進 `AC63.Recv0` 時名稱會永久鎖死。
- **C# 5 修復方向**：移除 `VerifySetup` 的 `drop table` 自動重建邏輯（改為拋錯中止啟動）；所有查詢全面改為 `DbParam` 參數化查詢；`WritePlayer` 包入 `MySqlTransaction`；`client_requested_names` 改用 `ConcurrentDictionary<string, byte>` 或加上 `lock`。

---

## 三、 封包處理缺口與半成品功能清單（依單機體驗影響排序）

### P0（嚴重影響基本遊玩與存檔，建議優先修復）
1. **DB 帳號寫入空殼（`UserDataBase.Update_Player_ID` / `UpdateUser`）**：修復創角綁定、刪角與商城扣點持久化。
2. **登出流程與存檔一致性（`AC63.Recv0`、`Load_CharacterInfo`、`WritePlayer`、`Inventory` 多格佔位）**：確保回到選角與斷線都能完整儲存 EXP、金幣、HP/SP、背包多格物品、潛力值與裝備，且不再覆寫另一格角色。
3. **人物配點功能（`SkillPoints` 分配）**：目前升級拿得到點數卻沒有封包處理器可加點，角色無法成長。
4. **消耗品與背包使用（`Inventory.onItemUsed` / `AC23`）**：實作紅水/藍水補血補魔、回城卷軸等常用消耗品（並扣除數量與發送 `Send8_1` 同步），以及地面物品撿取後的地圖移除/重生機制。

### P1（影響核心戰鬥、任務推進與完整度）
5. **戰鬥技能與掉落結算（`BattleManager.cs`）**：
   - 支援主動技能（消耗 SP、區分物理 `FullAtk` 與法術 `FullMatk`、治療技能 `sign = 0`、多目標合擊）。
   - 實作戰利品掉落（依據 `NpcDatLoader` 或掉落表發送物品進背包）與統一升級給點公式。
   - 解決 `AC27` 買物 / `AC75` 商城買完後重複發送 `AC 23, 6` 造成客戶端數量顯示異常的問題。
6. **任務與事件系統串接（`AC20.cs`、`AC32.cs`、`charquest`）**：
   - 移除 `AC32.Recv3` 殘留的寫死傳送 `11016` 熱修補邏輯，以及 `AC20.Recv1` 測試用特判。
   - 實作 `EveEventLoader` 多分支（`subs`）條件判斷與 `charquest` / `charunlocks` 讀寫，讓主支線任務能正確接取、檢查道具、發放獎勵並存檔。
7. **清理舊戰鬥遺留與除錯指令**：移除 `AC02.cs` 的 `:btest` / `:bround` / `:rtest` / `:mtest` 與 `BattleManager` 測試方法，避免與正式流程混淆。

### P2（進階系統與單機豐富度擴充）
8. **寵物系統（`AC15`）**：實作抓寵（戰鬥中捕獲）、跟隨、出戰、寵物經驗／忠誠度計算與專屬 DB 資料表讀寫。
9. **帳篷系統（`AC65` + `Tent.cs` + `chartent`）**：補齊 `Tent.SendMapInfo` 遺漏的 `t.Send(...)`（並將 `async void` 改為同步）、實作 `AC65` 家具擺設／製作台合成與 `chartent` 存檔，以及出帳篷傳送回原地圖。
10. **外圍空殼補齊**：`WorldServer.Broadcast`（全服廣播／公告）、`WorldServer.isOnline` / `DisconnectPlayer`（防重複登入踢人）、`AC75.MallItems` 改由設定檔或資料表載入完整商城清單。
