---
trigger: always_on
description: Gemini Task (cloud agent) vs Antigravity (local agent) division of labor, prompt-first handoff workflow, multi-task prompt generation, and living pitfall/prompt-adjustment log.
---

# WLO Gemini Task 協作與交辦規則

## 1. Gemini-Task-First 原則（優先輸出 Prompt）
- 當使用者的需求適合交給 Gemini Task（非本地端、直接讀取 GitHub `asd81310/wlo-private-server` 的雲端 agent）實作或分析時，**優先輸出可直接複製貼上給 Gemini Task 的完整 Prompt**，不要直接在本機代做，除非使用者明確指定由 Antigravity 本機執行，或該任務依賴本機限定資源。
- **避免過度拆分（減少手動複製貼上負擔）**：若是相對容易、中小規模或同性質的任務（例如文件批次整理、小型功能補齊、單純測試擴充），**優先合併為 1～2 份 Prompt**，不要平行切太多份增加使用者手動 copy-paste 與下載 ZIP 的負擔；僅在單一任務上下文過大、改動範圍龐大或有明顯輸出長度／複雜度瓶頸時，才適度拆成多份並行。
- 若確實需要拆成多份獨立模組／PR，**在同一次回覆中一次輸出多個獨立、可複製的 Prompt**：
  - 為每個 Prompt 加上清楚的編號與標題。
  - 明確標註各任務可否**並行執行（Parallel）**，或需依序執行的**合併／執行順序**。
- 輸出 Prompt 前，先確認是否需要本機前置準備（例如：是否有尚未推上 `origin/main` 的本機修改、或需要先透過 `tools/re.ps1` 匯出缺少的 `client_re/ac_handlers/AC##.txt`）。若有，先處理或明確提醒使用者。

## 2. 分工判斷準則（Gemini Task vs Antigravity 本機）

### 適合交給 Gemini Task（優先出 Prompt）
- **跨檔案程式碼審計**：併發安全、資源洩漏、邊界條件、DB 持久化與交易一致性掃描。
- **純 `server_src/` 業務邏輯實作與重構**：如領域封包 Builder、`CharacterDataBase` 拆分、已驗證協定的功能補齊與 Bug 修復。
- **協定與文件對照**：對照 `client_re/ac_handlers/AC##.txt` 與 `docs/` 核對 C→S / S→C 封包欄位寬度、endianness 與格式一致性。
- **測試撰寫與擴充**：在 `tests/Phase4/` 依既有 `Phase4Ctx` 模式撰寫或擴充單元／回歸測試。
- **規格文件與靜態表**：`docs/` 規格書更新、`server_src/data/mall.csv` 批次編修。

### 留在 Antigravity 本機執行
- **未匯出的逆向與二進位工具鏈**：Ghidra 逆向尚未匯出之 `aLogin.exe` 函式、Frida / x32dbg / ReClass.NET / ImHex、`.dat` / `eve.Emg` 二進位解析。
- **本機執行環境與實機除錯**：檢視 `D:\Game\WLO\server\Logs\`、執行 `tools/dev.ps1` 編譯並跑 6 套回歸測試、操作本機 MariaDB、實機連線除錯。
- **審核、套用與同步**：審查 Gemini Task 產出的 patch/PR、套用至 `server_src/` 並跑完回歸測試、同步非版控本機檔案（如 `server/data/mall.csv`）及推送 Git。

## 3. Gemini Task Prompt 必備規範
產出的每一份 Gemini Task Prompt 必須自我完整（self-contained），並固定包含以下要素：
1. **任務目標、明確範圍與驗收標準**：具體列出目標檔案／模組與完成條件，避免無邊界修改。
2. **文件與逆向參考要求**：要求先讀 `docs/01_architecture-map.md`–`docs/05_dev-and-test-playbook.md` 及對應的 `client_re/ac_handlers/AC##.txt`。
3. **嚴格 C# 5 (`/langversion:5`) 語法限制**：明確禁止在 `server_src/` 使用 C# 6+ 語法（如 `?.`、`$"..."`、expression-bodied `=>`、`nameof`、`out var`、pattern matching 等）。
4. **修改邊界與環境假設**：只修改版控內檔案（`server_src/`、`tests/`、`docs/`），不修改二進位檔，且不假設雲端環境能執行本機 `csc.exe` 編譯或連線 MariaDB。
5. **測試同步與標準 ZIP 交付格式**：要求檢查並同步更新受影響的 `tests/` 測試案例；明確要求將所有產出打包為**單一 `.zip` 壓縮檔**（方便一次下載），內含：
   - `changes.patch`：標準 `git diff` unified diff（UTF-8、保留原檔換行、路徑自 repo 根目錄起算，可直接 `git apply`）。
   - `SUMMARY.md`：精簡 4 段式摘要（1. 基準 commit 與修改檔案清單、2. 變更摘要、3. 未確定／風險點、4. 建議本機驗證指令如 `tools/dev.ps1`）。
   - `files/`（選配）：僅放本次修改後的檔案（維持相對路徑）作為備援比對，不包含未修改檔案或二進位檔。
6. **動態帶入防呆條款**：從下方「第 4 節：Gemini Task 調整紀錄」挑選與該任務相關的條款，直接寫入 Prompt 的注意事項中。

## 4. Gemini Task 調整紀錄（Living Pitfall & Prompt-Adjustment Log）
每當本機審核、套用或驗證 Gemini Task 的產出時，若發現專案特有盲點、編譯錯誤、測試回歸或漏接線問題，**必須立即將該教訓追加到此清單**，並在後續產出對應 Gemini Task Prompt 時一併帶入限制與提醒：

1. **`Player.CurMap` 型別為 `Game.IMap` 而非 `GameMap`**：呼叫 `GameMap` 專屬方法（如 `HasPortal`）前，必須先檢查並轉型 `p.CurMap is GameMap && ((GameMap)p.CurMap).HasPortal(...)`。
2. **`User.GMlvl` 尚未從 DB 載入（永遠為 `0`）**：在 `UserDataBase.cs` 實作 DB 讀取之前，禁止把 `AC02.cs` 的測試／GM 指令（`:im`/`:item`/`:warp`/`:pet`/`:tent`）鎖在 `GMlvl > 0` 檢查之後。
3. **載具膠囊 `ItemID` ≠ `ActiveVehicleId`**：背包內的載具道具是膠囊 ID（如 `48061`），實際騎乘載具 ID 須透過 `Player.ResolveVehicleIdFunc` / `TrafficDatLoader.ResolveVehicleId` 解析（如 `48044`），不可直接比較 `bagItem.ItemID == p.ActiveVehicleId`。
4. **`QuestEventEngine.EvaluateCondition` 的 `(w0 < 1000 && w1 == 3)` 必須包含 `w0 == 1` 與 `w0 == 2`**：不可改寫為 `w0 >= 3`，否則會破壞 `clickId=1` 的可破壞任務物件（例如地圖 `12002` 瓦罐）。
5. **改動狀態機或生命週期行為須同步檢查既有回歸測試**：例如 `TradeManager` 改為鎖定後才能確認、`BattleManager.ForceClear` 會觸發 `FinishBattle` 敗北回呼時，必須同步檢查並更新 `tests/Phase3B..3F/` 與 `tests/Phase4/` 中對應的測試假設。
6. **修改 `server_src/data/mall.csv` 時須標註本機同步提醒**：在交付備註中明確提醒本機端須同步複製更新 `server/data/mall.csv`。

7. **`DbParam.value` 型別為 `string`**：在 C# 5 中 `parameters[i].value ?? DBNull.Value` 會觸發 CS0019，須寫成 `(object)parameters[i].value ?? DBNull.Value`。
8. **`server/MySql.Data.dll` 8.0.33 缺 `System.Threading.Tasks.Extensions` 4.2.0.1**：`DbConnection.BeginTransaction()` 會在執行期丟 `FileNotFoundException`；MySQL 交易請用同一條連線執行 `START TRANSACTION;` / `COMMIT;` / `ROLLBACK;`（見 `CharacterDataBase.RunInTransaction`）。
9. **`AC32.Recv2` 表情／姿勢廣播必須排除發送者本人**：須用 `p.CurMap.Broadcast(..., "Ex", p.CharID)`，不可回送給 `p` 本人，否則客戶端 `RE_00829c10` 會重複強制套用動作導致 `15 <-> 8` 無限迴圈與走路卡死。
10. **測試中設定 `Player.m_useracc` 時會改寫 `Player.CharID`**：`Player.CharID` 在 `UserAcc != null` 時會依 `Slot` 回傳 `UserAcc.Character1ID`（即 `DataBaseID + 10000`）或 `Character2ID`；若 `Slot == 0` 則回傳 `0`。測試中若注入 `User` 物件，務必同時設定 `testUsr.DataBaseID = cid - 10000u` 與 `p.Slot = 1`。
11. **`System.cGlobal` 為 `internal`、`IMap.MapID` 為 `uint`**：外部測試專案（`tests/Phase4/`）不可直接存取 `cGlobal.gCharacterDataBase`（須透過 `typeof(ServerBootstrap).Assembly.GetType("System.cGlobal")` 反射讀寫）；`Player.CurMap.MapID` 型別為 `uint` 而非 `int`。
12. **`DataFiles.eItemType` 與 `Phase4Ctx` 測試環境邊界**：防具枚舉名為 `eItemType.Body_Item`（非 `Armor`）；`Phase4Ctx` 未啟動 `cGlobal.gWorld`（為 `null`），`GenericMap.Teleport` 在 `gWorld == null` 時會安全回送 `AC 20, 8` 而非 `AC 20, 7`；戰鬥測試送出 `AC 50, 1` 後若怪物 SPD 較高會先行動，須推進 `TurnQueue`（`OnClientAnimDone`）才會執行玩家攻擊。
13. **`TentItem.ItemID` 為唯讀、無頭測試 `SocketClient(null)` 依賴出包佇列**：建立測試用 `TentItem` 須以 `ti.CopyFrom(new PhxItemInfo { ItemID = ... })` 設定 ID，不可直接指派 `ti.ItemID`；測試環境的 `SocketClient(null)` 在未呼叫 `Disconnect()`/`Dispose()` 前仍須允許 `SendPacket` 寫入 `OutgoingPacket` 佇列（不可於 `SendPacket` 中直接用 `isDisconnected()` 丟棄）。
14. **修改被測試透過反射 `GetMethod(...).Invoke(...)` 呼叫的私有方法簽章**：C# 選用參數（如 `ushort basicSkill = 10001`）不會被 `MethodInfo.Invoke` 自動補齊，而新增同名多載則會讓單名 `GetMethod(name)` 拋 `AmbiguousMatchException`；修改此類私有方法（例如 `BattleManager.ExecuteConfusedTurn`）參數數量時，務必同步檢查並更新 `tests/` 內所有 `GetMethod(...).Invoke` 呼叫端。
15. **常見型別命名與唯讀屬性（`ItemDatManager` / `MobFighter` / `DbParam` / `NpcInfo` / `Item.ItemID` / `Player`）**：`cGlobal` 內物品管理器為 `cGlobal.ItemDatManager`（非 `gItemManager`）；外部測試專案中 `MobFighter` 屬 `Game.Battle.MobFighter`、`DbParam` 屬 `RCLibrary.Core.DbParam`、`NpcInfo` 數值欄位為全大寫（`HP`/`SP`/`STR`/`CON`/`INT`/`WIS`/`AGI`）；`Item.ItemID`（含 `InvItem`/`Equip`/`TentItem`）為唯讀屬性須透過 `CopyFrom(new PhxItemInfo { ItemID = ... })` 設定；`Player` 無 0 參數建構子，測試請使用 `CreateTestPlayer(...)`。
16. **測試環境常見邊界（`Player.Gold` / `OnPlayerAction` 技能檢查 / 變身飯糰 `ExclusiveNpcID` / `Tent` 廣播）**：`Player.Gold` 型別為 `uint` 而 `Player.SetGold(int)` 接受 `int`（須顯式轉型）；透過 `BattleManager.OnPlayerAction` 測試非內建技能前，須先呼叫 `p.SetSkill(skillId, 1, false)` 並確保 `CurSP >= SpCost`（否則會被防作弊／SP 檢查靜默降級為普攻）；`Item.dat` 中 `34202..34227` 變身飯糰的 `ExclusiveNpcID` 存的是變身目標 NPC ID 而非 `0`；測試 `Tent.SetEnlarged`／配色封包時不可直接賦值 `p.CurMap = p.Tent`（未經 `onEnterTent` 加入玩家列表時，`Broadcast` 與 `_owner.CurMap != this` 皆不會回送封包）。
17. **`Phase4Ctx` 預設不掛 `cGlobal.gUserDataBase` 與 `Player.UserAcc`**：測試 `AC71`/`AC75` 扣點數（`payMode=1`）時，必須建立 `UserDataBase` 並 `TestEnv.ConfigureDb(udb)` 後以反射注入 `cGlobal.gUserDataBase`，同時為 `Player` 注入 `m_useracc`（`DataBaseID = cid - 10000u`、`Slot = 1`），並於 `finally` 還原；在 `wlo.pserver.core` 中引用道具類型枚舉須寫完整 `DataFiles.eItemType`。
18. **`Server.System` 命名空間遮蔽 `System.*`**：在 `namespace Server` 內（如 `MallBoxHelper.cs`、`BattleManager.cs`、`GmWebServer.cs`）存取 `System.Globalization` 等子命名空間時，不可寫 `System.Globalization.CultureInfo`，必須改寫為 `global::System.Globalization.CultureInfo` 或於檔頭加上 `using System.Globalization;`。
19. **手寫 JSON 字串須正確跳脫引號 `\"`**：使用 `StringBuilder.Append("{\"ok\":true")` 等 C# 字串拼接 JSON 時務必逐一核對反斜線跳脫，避免漏寫 `\` 造成 CS1026/CS1002。
20. **`eve.Emg` `CompareOp` 定義為 `4 = >=`、`6 = !=`（切勿顛倒）**：全 1,107 張地圖實證 `1=<, 2=>, 3=<=, 4=>=, 5===, 6=!=`；另 `w0=1,w1=2` 為 24-bit 金幣檢查（`target | (w4 << 8)`）、`w0=2,w1=6 (w2=0)` 為出戰夥伴 `NpcID` 比對、`w0=2,w1=7` 才是夥伴好感度比對。
21. **`Tent.SendMapInfo(Player, bool = false)` 反射須傳 2 個參數、`Player.RemovePet(slot)` 會往前緊縮槽位**：以反射呼叫 `Tent.SendMapInfo` 時須傳 `new object[] { player, false }`（C# 選用參數不會自動補齊）；`Player.RemovePet(2)` 會將 slot 3..4 往前緊縮至 2..3，空出的新槽位為末尾 slot 4 而非原位 2。
22. **`eve.Emg` 動作碼不可反推猜測、`Player.RecordMap` 為 `WarpData`、Lv.1 `GainExp` 升級會自動補滿 HP/SP**：`dp=11` 為 `GiveSkill`、`dp=14` 為採集冷卻標記、`dp=17` 為 `d1=varId, d2=1(inc)/2(reset)/3(set)`；`Player.RecordMap` 型別為 `WarpData`（欄位 `DstMap`/`DstX_Axis`/`DstY_Axis`）而非 `ushort`；在 `Phase4` 測試中對 Lv.1 角色呼叫 `GainExp`（含 `dp=1,d1=1,d2=5`）會升級並補滿 HP/SP，不可在同一個事件內同時斷言「未回血」。
23. **`AC20.OpenShop` 為 `internal`、`dp=14` 冷卻分鐘數須無號解碼、採集冷卻條件須限縮 `MarkID 11008..11043`**：外部測試專案呼叫 `AC20.OpenShop` 須用反射（`BindingFlags.NonPublic | BindingFlags.Static`）；`dp=14` 的 `d4 >> 8` 為無號位元組（如 `180` = `0xB4`），須用 `(ss.d4 >> 8) & 0xFF` 不可用 `(short)ss.d4 >> 8`（會符號擴充成 `-76`）；`EvaluateCondition` 的採集冷卻分支須以 `IsGatherMarkId(w0)`（`11008..11043`）限縮，避免劫持一般 `w1=2, w2=0, w3=0` 任務旗標（如 `50359`）。
24. **Phase4 測試日誌與 `AC20.BuildDialog` / `FindMatchingClickBranch` 邊界**：`tests/Phase4/` 中請用 `Console.WriteLine(...)`（無 `Log(...)` helper）；`AC20.BuildDialog` 對 `dp=2` 選單寫入 `b[11] = 3`、對 `dp=1` 選單寫入 `b[11] = 7`；`QuestEventEngine.FindMatchingClickBranch` 須顯式傳入 `mapId`（不可只依賴 `SafeMapId(p)`，因無頭測試中 `p.CurMap == null` 會回傳 `0` 導致 `GetPropState(p, mapId, clickId)` 失效）。
25. **寵物領出／寄存客戶端槽位同步鐵則**：`AC 31,5`（`FUN_007a78dc`）與 `AC 62,44`（`FUN_007d1a50` case `0x2c`）僅做 UI 彈出通知，**不會**在客戶端建立寵物物件或遞增 `player+0x1efe`；領出寵物前必須先送 `AC 15,1`（`SendPetAdd`）再補裝備與技能封包。另外客戶端 `AC 15,2` 不會像伺服器 `Player.RemovePet` 一樣把後方槽位左移緊縮，寄存非最後一格寵物後須呼叫 `AC31.ResyncCompactedPartyPets` 重新同步槽位。
26. **`PhxItemInfo` 無 `.Name` 屬性**：在 `WonderlandPrivateServer` 中要取得繁中道具名稱請呼叫 `DataFiles.ItemDatLoader.Get(itemId)`（回傳 `ItemPriceInfo.Name`），不可存取 `PhxItemInfo.Name`（會觸發 CS1061）。
27. **`WarpData` 位於 `Game.Maps.WarpData`**：在未 `using Game.Maps;` 的 `ActionCodes` 檔（如 `AC23.cs`）建立傳送資料須寫完整 `Game.Maps.WarpData`，避免 CS0246。
28. **`EquipmentPassiveHelper` 簽章與 `MobFighter.Element` 唯讀**：`GetPlayerLowHpDamageBonus(Player)` 僅接受 1 參數（直接讀 `p.CurHP/p.FullHP`）；`GetPlayerDamageReduction`／`GetPetDamageReduction` 4 參數版本順序為 `(actor, bool isMagic, Affinity attackElement, bool isRanged)`；`MobFighter.Element` 為唯讀屬性須透過 `NpcInfo.Element` 初始化。
29. **`EquipManager.SetBaseStat` 型別與屬性編號、戰鬥測試隨機種子邊界**：`SetBaseStat(object stat, object value)` 內部會將 `value` 直接拆箱為 `(ushort)`（傳 `int` 會拋 `InvalidCastException`），屬性編號為 `28=STR, 29=CON, 30=AGI, 27=INT, 33=WIS`（非 `31`）；此外 `ExecuteMobAttack` 僅有 35% 機率施放單體技能、且單次傷害比對易受隨機爆擊影響，測試反射或傷害倍率時請迴圈取樣避免隨機 flake。
30. **`BattleSession.TurnQueue` 元素型別為 `TurnGroup`**：透過反射對 `TurnQueue.Enqueue` 推入測試回合時，必須先建立 `TurnGroup` 並將 `PendingTurn` 加入 `TurnGroup.Turns`，不可直接傳入 `PendingTurn`。

31. **寵物槽位為 Sparse 4 格模型（已刪 `AC31.ResyncCompactedPartyPets`）**：`Player._pets` 與客戶端 `aLogin.exe` 一致為 4 格稀疏陣列，`RemovePet(slot, notify)` 只清空該格、不再往前緊縮（取代 #21 的緊縮說明與 #25 的 Resync 要求）；領出用 `AddPet` 填第一個空格，交換用 `ReplacePetInSlot`，轉生用 `RefreshRebornPetClient`；登入時 `CompactPetSlotsForLogin` 才會整理成 `1..N`。dev.ps1 全量 Phase4 偶發 T190 失敗／T191 卡住（單獨重跑皆通過、重跑全量 240/240 PASS），疑為首次執行與建置並行的時序問題。

32. **`PhxItemInfo.StatusUp` 為 `+100` 偏移量**：`Item.GetConsumeBonus(25/26)`（`RestoreHP` / `RestoreSP`）只採計 `StatusUp[i] > 100` 並減去 `100`；測試中自建補品 `PhxItemInfo` 時須寫 `StatusUp = new int[] { 180, 140 }`（代表 +80 HP、+40 SP），寫 `80/40` 會被判成回 0 而拒用。
