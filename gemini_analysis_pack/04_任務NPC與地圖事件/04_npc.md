# 04_任務NPC與地圖事件 — 逐檔深度問題分析報告

> **分析範圍**：`AC20.cs`、`AC30.cs`、`AC34.cs`、`AC35.cs`、`AC63.cs`、`EveEventLoader.cs`、`EveWarpLoader.cs`（共 7 檔，完整逐行核對）  
> **目標環境**：C# 5 / .NET Framework 4.5（`csc.exe /langversion:5`）、繁中 Big5 客戶端（`aLogin.exe ver 200050`）  
> **嚴重度分級**：`[P0 致命]` 導致崩潰、吃裝、刷物漏洞、登入失敗或存檔錯亂；`[P1 高]` 嚴重功能缺失、併發競態、事件引擎殘缺；`[P2 中]` 邊界錯誤、封包參數誤差、解析潛在風險；`[P3 低]` 死碼、除錯殘留、結構清理。

---

## 總覽：本區塊最關鍵的 8 大地雷

| 優先級 | 檔案與位置 | 核心問題摘要 |
|---|---|---|
| **P0** | `AC63.cs:195–207` | **空角色槽位登入必炸 `NullReferenceException`**：`GetCharacterData(Character1ID/2ID).ToArray()` 未判 `null`，新帳號或只創一隻角直接無法進選角畫面 |
| **P0** | `AC63.cs:36–86` | **登出回選角（`AC 63, 0`）完全沒存檔且造成 `CharID` 錯亂**：未呼叫 `OnCharacterLeave`，且將 `p.Slot = 0` 會使 `Player.CharID` 錯指到角色 2 |
| **P0** | `AC30.cs:174–264` | **倉庫 3 大刷物／吃裝漏洞**：`DepositToSlot` 拖到已有異物格**直接吃掉道具**；滿格退回／部分堆疊退回 `p.Inv.AddItem(invItem, 0)` 未重設 `Ammt` **直接複製刷物**；`WithdrawToSlot` 目標格放不下剩餘物品直接消失 |
| **P0** | `AC20.cs:244–327` | **點擊地面物件後 fall-through 必炸 `NullReferenceException`**：`npc == null` 查到 `EvGroundItem` 並記 log 後**沒有 `return`**，直接往下執行 `foreach (byte item4 in npc.ev)` 崩潰踢斷線 |
| **P1** | `AC20.cs:24–30, 148–236, 463` | **任務與 NPC 事件引擎嚴重未完成**：4 個靜態 `Dictionary` 非執行緒安全；大量硬編碼船長/羅賓遜/蘿卡/威靈商人（`23/24`）；永遠只跑 `subs[0]`，完全沒對接 `charquest` / `charunlocks` |
| **P1** | `AC35.cs:41–73` | **刪角未清記憶體綁定且 DB 層無效**：`UserDataBase.Update_Player_ID` 與 `UpdateUser` 皆為空殼，刪角後帳號仍指向已刪 `CharID` 且 `Cipher` 清空不落盤 |
| **P1** | `EveWarpLoader.cs:73–90` | **未檢查 `num7 == 0`（無傳點區塊）**：當某張地圖沒有傳點表時，會把地圖開頭當成傳點數量 `num9` 亂讀直到陣列越界被 `catch` 吞掉 |
| **P2** | `AC30.cs:285` & `AC63.cs:140–162` | `AC30.SendStorageOpen` `FromFormat("bbbbbb", ...)` **6 格式傳 7 參數**（靜默丟棄最後 1 byte）；`AC63.Recv4` 先 `Array.Copy(..., b)` 才檢查 `b <= 15` |

---

## 一、 `AC20.cs`

### 1. `[P0]` 點擊地面物品（`npc == null`）未 `return`，往下執行 `npc.ev` 必炸 `NullReferenceException`
- **位置**：`AC20.cs:244–327`
- **問題片段**：
  ```csharp
  if (npc == null || npc.ev.Count == 0) // L244
  {
      ...
      if (evGroundItem == null) { p.Send(...); return; } // L304-315
      File.AppendAllText(..., "grounditem click=...");   // L318：找到地面物品後沒有 return！
  }
  ...
  foreach (byte item4 in npc.ev) // L326：npc 為 null，直接 NRE 踢斷線！
  ```
- **成因與影響**：當地圖上存在可點擊但沒有 `EvNpc` 資料的物件（或由 `AC20` 觸發的地面物品），找到 `evGroundItem != null` 後沒有 `return`，導致 `npc` 為 `null` 進入 L326 `npc.ev`，觸發 `Player.ProcessSocket` 例外強制斷線。
- **C# 5 修復方向**：在 L322 結束處（若由 `AC20` 接手則處理後，否則直接回 `AC 20, 8`）加上明確的 `return;`；同時檢查 `npc == null` 時絕不可進入 L326。

### 2. `[P1]` 四個靜態 `Dictionary` 非執行緒安全、無清理；多處未檢查 `p.CurMap != null`
- **位置**：`AC20.cs:24–30, 102, 771–773, 839, 863`
- **具體問題**：
  1. **L24–30**：`_lastClick`、`_lastBuyWindow`、`_lastSellWindow`、`_lastNpcClick` 皆為普通 `Dictionary`，多執行緒併發讀寫會破壞雜湊表結構，且玩家離線永不釋放記憶體。
  2. **L102 (`Recv8`)、L771 (`Recv6`)、L839 (`Recv9`)**：直接存取 `p.CurMap.Teleport` / `p.CurMap.Type` / `p.CurMap.MapID`，未檢查 `p.CurMap != null`（L771 若 `p.CurMap.Type != RegularMap` 且 `p.PrevMap == null` 亦會 NRE）。
  3. **L102 (`Recv8`)**：`Teleport(..., (byte)num)` 將 `ushort num` 強轉成 `byte`，大於 255 的傳送門編號會截斷失敗。
  4. **L863 (`Recv9`)**：`evEvent.subs[2].items[0]` 未檢查 `evEvent.subs[2].items.Count > 0`。
- **C# 5 修復方向**：4 個字典全部改為 `ConcurrentDictionary<,>` 並於登出清理；`Recv6`/`Recv8`/`Recv9` 開頭加入 `if (p.CurMap == null) return;` 與集合數量防呆。

### 3. `[P1]` 事件引擎只跑 `subs[0]` 且充斥硬編碼特判，任務系統完全無法持久化
- **位置**：`AC20.cs:70–101, 148–236, 246–450, 463–713, 788–817, 868–946`
- **具體問題**：
  1. **硬編碼覆寫原版事件**：L70（船艙門）、L86（12001 出屋）、L148（羅賓遜直傳 11016）、L165（船長直傳 10003）、L187（蘿卡 `30365`）、L212（布蕾雅 `50030`）、L551（僅船長允許 `questwarp`）、L630/L868（寫死威靈商人 `click == 23 / 24`）全部繞過 `EveEventLoader` 与任務狀態。
  2. **缺乏條件分支與狀態讀寫**：L463 永遠只取 `event3.subs[0]`，沒有依 `words[]` / `dwords[]` 檢查任務進度（`charquest`）、已解鎖旗標（`charunlocks`）或背包任務道具；也沒有處理 `dp == 1` 的非傳送功能（給予／扣除道具、給 EXP／金幣、接取／完成任務、觸發加入寵物）。
  3. **效能與重複日誌（L246–450）**：`npcId == 14162` 的完整傾印程式碼在同一個方法內**複製貼上了 3 次**，且每次點擊 NPC 都會同步執行數次 `File.AppendAllText("_ac20_evdump.log", ...)` 與 `_ac20_debug.log`。
  4. **`ShopCatalogID` 寫死（L15–22, 790–797）**：商店只認 `d1 == 1, 2, 4`，其他商店類型（如旅店回血 `d1 == 3`、合成／特殊商店）直接回 `20, 8`。

---

## 二、 `AC30.cs`

### 1. `[P0]` 倉庫存取 3 大「吃裝與複製刷物」漏洞
- **位置**：`AC30.cs:110–264`
- **問題片段**：
  ```csharp
  // 漏洞 A：DepositToSlot (L181-198)
  InvItem invItem = p.Inv.RemoveItem(bagSlot, b); // L181：先從背包刪除！
  if (p.Storage[storSlot].ItemID == 0)
      p.Storage[storSlot].CopyFrom(invItem);
  else if (p.Storage[storSlot].ItemID == invItem.ItemID)
  {
      int num = Math.Min(b, 50 - p.Storage[storSlot].Ammt);
      p.Storage[storSlot].Ammt += (byte)num;
      if (num < b)
          p.Inv.AddItem(invItem, 0); // L196：invItem.Ammt 仍是 b！把已存進去的 num 個也複製回背包！
  }
  // 若 p.Storage[storSlot] 放的是「不同物品」，上面兩個條件都不進 -> 道具永久蒸發！
  ```
  ```csharp
  // 漏洞 B：WithdrawToSlot (L213-216)
  if (p.Inv[bagSlot].ItemID == 0 || p.Inv[bagSlot].ItemID == invItem.ItemID)
  {
      p.Inv.AddItem(invItem, bagSlot); // L215：若 bagSlot 空間不足或非堆疊已佔用，沒退回倉庫直接吃掉！
      return;
  }
  ```
  ```csharp
  // 漏洞 C：AddToStorage (L260-262)
  if (ammt > 0)
      p.Inv.AddItem(item, 0); // L262：item.Ammt 仍是原總數而非剩餘 ammt -> 複製已存入的道具！
  ```
- **額外缺陷**：
  1. **不檢查 `item.Stackable`**：`MoveInStorage`（L152）、`DepositToSlot`（L190）、`AddToStorage`（L230）把**不可堆疊的裝備**也直接累加 `Ammt` 到最多 `50`（再從倉庫領出或存檔時裝備數量錯亂）。
  2. **跨容器操作無鎖與 `Parent` 忽略**：直接讀寫 `p.Storage[b].Ammt` / `CopyFrom` 未在 `Storage` 加鎖；對 2x2 / 1x2 裝備未驗證 `Parent == 0`，可能點擊附屬格導致異常。
- **C# 5 修復方向**：
  - 所有「存入／領出／交換」必須**先檢查目標格狀態與可放入數量**，或確保失敗／剩餘時將 `item.Ammt` 精準設為剩餘值 `left` 再退回原容器。
  - 堆疊前檢查 `item.Stackable`（非堆疊物品上限為 `1`）。
  - `DepositToSlot` / `WithdrawToSlot` 目標格已有不同物品時應實作交換或拒絕操作，絕不能先刪後丟。

### 2. `[P2]` `SendStorageOpen` 封包參數不對稱；`ProcessPkt` 忽略 `p.Storage` 空值與子指令鎖定
- **位置**：`AC30.cs:21–108, 277–291`
- **問題片段**：
  ```csharp
  p.Send(Tools.FromFormat("bbbbbb", 35, 12, 152, 152, 1, 0, 0)); // L285：6 個 'b'，卻傳了 7 個參數！
  ```
- **說明**：L285 最後一個 `0` 被 `FromFormat` 靜默丟棄（應補成 `"bbbbbbb"` 或改用 `SendPacket`）；此外 L25 `r.Buffer.ToArray()` 每次都複製陣列，建議改用 `r.Unpack8()` 與長度檢查。

---

## 三、 `AC34.cs`

### 1. `[P2]` 缺少登入狀態與帳號檢查、寫錯日誌檔與無效參數吞錯
- **位置**：`AC34.cs:19–68`
- **具體問題**：
  1. 未檢查 `r.UserAcc != null`（僅在 L54 `try-catch` 取 `IM`，若未登入仍會對客戶端送出整個 `AC 35, 4` + 商城目錄）。
  2. `AC 34` 卻把除錯日誌寫進 `_ac75_debug.log`（L31），且每次開商城就重傳完整 `CatalogPacket()`。
  3. L43 `p.Unpack8()` 讀出的參數被直接丟棄，未記錄或驗證用途。

---

## 四、 `AC35.cs`

### 1. `[P1]` 刪角未檢查 Slot 範圍、DB 帳號未解除綁定、密碼檢查與狀態清空不完整
- **位置**：`AC35.cs:41–91`
- **問題片段**：
  ```csharp
  byte b = e.Unpack8(); // L43：未檢查 b == 1 || b == 2！
  ...
  if (p.UserAcc.Cipher == text2) // L49：若雙方皆為空字串可直接跳過驗證，且未先確認 num != 0！
  {
      uint num = ((b == 1) ? p.UserAcc.Character1ID : p.UserAcc.Character2ID);
      cGlobal.gCharacterDataBase.DeleteCharacter(num);
      cGlobal.gUserDataBase.Update_Player_ID(p.UserAcc.DataBaseID, 0u, b); // L55：DB 層目前是空殼！
      if (cGlobal.gCharacterDataBase.GetCharacterData(p.UserAcc.Character1ID) == null && ...)
      {
          p.UserAcc.Cipher = ""; // L58：只清記憶體沒呼叫 UpdateUser 寫回 DB，且 UserAcc.Character1ID/2ID 記憶體也沒清成 0！
      }
  ```
- **成因與影響**：
  1. `UserDataBase.Update_Player_ID` 是空殼（見 01 報告），刪角後 `user` 表依然綁著被刪的 `charID`；同時 `p.UserAcc.Character1ID` / `Character2ID` 在記憶體中也沒歸零！
  2. L58 清空 `p.UserAcc.Cipher` 沒呼叫 `UpdateUser` 寫回 DB；且若該角色恰好在線或名字被 `LockName` 鎖著，刪除時沒呼叫 `unLockName`。
  3. L60–63 送 `Tools.FromFormat("bbbb", 24, 5, 53, 0)`（4 bytes），與 `WorldServer.cs:159–162` 使用的 `"bbbw"`（5 bytes）格式不一致，請對照 `aLogin.exe` 統一 `AC 24, 5` 長度。
  4. L48 明文把刪除密碼 `pw` 與 `Cipher` 寫進 `_ac35_debug.log`。

---

## 五、 `AC63.cs`

### 1. `[P0]` `Recv4` 登入對空角色槽位呼叫 `.ToArray()` 必炸 `NullReferenceException`
- **位置**：`AC63.cs:195–207`
- **問題片段**：
  ```csharp
  sendPacket.PackArray(cGlobal.gCharacterDataBase.GetCharacterData(p.UserAcc.Character1ID).ToArray()); // L203
  sendPacket.PackArray(cGlobal.gCharacterDataBase.GetCharacterData(p.UserAcc.Character2ID).ToArray()); // L204
  ```
- **成因與影響**：當帳號的角色 1 或角色 2 尚未創角（`Character1ID == 0` 或 `Character2ID == 0`），`GetCharacterData` 回傳 `null`；緊接著呼叫 `.ToArray()`（或擴充方法內部未判空）會直接拋出 `NullReferenceException`，導致**任何有空欄位的新帳號完全無法登入選角畫面**（除非 `CharacterDataBase` 或擴充方法另有靜態保護，否則必崩）。
- **C# 5 修復方向**：先取得 `Character c1 = ...; Character c2 = ...;`，若為 `null` 則填入對應的「空槽位封包位元組」而非直接鏈式呼叫 `.ToArray()`。

### 2. `[P0]` `Recv0`（登出回選角）未觸發存檔，且設 `Slot = 0` 引發跨角覆寫風險
- **位置**：`AC63.cs:36–86`
- **問題片段**：
  ```csharp
  p.Slot = 0;                 // L62：導致 Player.CharID 變成 UserAcc.Character2ID！
  p.UserAcc.UserName = "";    // L63
  p.UserAcc.DataBaseID = 0u;  // L64
  p.Send(Tools.FromFormat("bb", 63, 3)); // L67：完全沒呼叫 OnCharacterLeave 存檔！
  ```
- **成因與影響**：玩家在遊戲內點「登出回選角」時，經驗、金幣、裝備、背包、倉庫、座標**全部沒有存檔**；也沒有退出 `p.CurMap` 與結束 `BattleManager` 戰鬥。且 `p.Slot = 0` 會讓後續斷線觸發的 `OnCharacterLeave` 拿角色 2 的 ID 去存檔（已在 `01` 報告連動指出）。
- **C# 5 修復方向**：在 L62 清空前先執行：
  1. `Server.BattleManager.ForceClear(p.CharID);`
  2. 若 `p.CurMap != null`，移出地圖玩家列表並廣播離開；
  3. `cGlobal.gCharacterDataBase.OnCharacterLeave(p);` 完成完整存檔；
  4. 再清空狀態與發送 `AC 63, 3`。

### 3. `[P1]` `Recv4`：`UserID` vs `DataBaseID` 混用、XOR 越界順序錯誤、密碼 Parsing 未保護
- **位置**：`AC63.cs:138–190, 218–246`
- **具體問題**：
  1. **L140–145 與 L159 檢查順序顛倒**：`char[] array = new char[20];` 之後直接 `Array.Copy(r.Buffer, r.GetPtr(), array, 0, b);`，過了 18 行才在 L159 檢查 `b < 2 || b > 15`。若封包傳來 `b > 20`，`Array.Copy` 先拋 `ArgumentException` 崩潰。
  2. **L168 vs L170 (`DataBaseID` vs `UserID`)**：L168 設定 `p.UserAcc.DataBaseID = userID`，但 L170 檢查 `IsOnline(p.UserAcc.UserID)` 與 L198/L116 封包送 `p.UserAcc.UserID`（兩者若未在 `User` 類別同步，`UserID` 會是 `0`）。
  3. **L178 (`int.Parse(userData[2])`)**：未用 `int.TryParse`，若 DB 欄位異常會崩潰。
  4. **L220–244 (`case 3..6`)**：錯誤回傳後多送一個空的 `new SendPacket(17652)`（`F4 44 00 00`）。
  5. **L254–288**：9 個全空的 `Send_*` 死碼。

---

## 六、 `EveEventLoader.cs`

### 1. `[P1]` 靜默吞掉單張地圖解析例外、缺檔與邊界未檢查
- **位置**：`EveEventLoader.cs:32–94, 96–267`
- **問題片段**：
  ```csharp
  byte[] d = File.ReadAllBytes(filename); // L37：未檢查 File.Exists
  ...
  catch { } // L80-82：單張地圖任一欄位偏移錯誤，直接靜默吞掉，可能留下半殘的 EvMap！
  ```
- **具體問題**：
  1. **L80–82**：某張地圖事件解析失敗時完全沒寫 log，難以排查是否為特定地圖格式微調（例如 `LoadNpcs` L138 `p += num5 * 92` 與新版 `SceneData.Dat` 結構差異）。
  2. **L115**：`evNpc.ev.Add(d[p + j]);` 假設事件編號只佔 `1 byte`（0..255），若 `SceneData.Dat` 有超過 255 個事件或雙位元組事件索引需確認。
  3. **L168–174 (`LoadGroundItems`)**：直接存入 `List<EvGroundItem>`，未建立 `Dictionary<ushort, EvGroundItem>` 以 `clickId` O(1) 查詢；`Load` 也未過濾重複或無效 `itemID == 0`。

---

## 七、 `EveWarpLoader.cs`

### 1. `[P1]` 未檢查偏移量為 `0`（無傳點區塊），會把地圖檔頭當成傳點數量亂讀！
- **位置**：`EveWarpLoader.cs:70–95`
- **問題片段**：
  ```csharp
  int num6 = (int)(item.dataptr + item.datalen - 44);
  int num7 = (int)U32(d, num6 + 24);
  int num8 = (int)item.dataptr + num7; // L74：沒檢查 num7 == 0！
  ushort num9 = U16(d, num8);          // L75：num7==0 時把地圖資料開頭當成傳點總數！
  ```
- **成因與影響**：對比 `EveEventLoader.cs:70, 75` 都有檢查 `if (num5 != 0)`、`if (num6 != 0)`，但 `EveWarpLoader` 漏了 `if (num7 == 0) continue;`。當一張地圖沒有傳點資料（`num7 == 0`）時，會把地圖區塊開頭的 2 bytes 當作 `num9` 迴圈數亂讀 35-byte 結構，產生垃圾 `WarpData` 直到越界拋例外被 `catch {}` 吞掉。
- **C# 5 修復方向**：加上 `if (num7 != 0 && num8 + 2 <= d.Length)` 檢查，並於 `catch (Exception ex)` 記錄失敗的 `mapID` 與錯誤訊息。

---

## 建議修復順序（04 區塊落地清單）

1. **立即止血（P0 登入、登出、防崩潰與防刷／防吃）**：
   - `AC63.cs`：`Recv4` 角色選單加入 `null` 安全檢查（解決新帳號進不去的問題）；`Recv0` 登出回選角補上退出戰鬥、離開地圖與 `OnCharacterLeave` 完整存檔。
   - `AC20.cs`：`npc == null` 進入地面物品分支後補上 `return;` 防止必炸 NRE；補上 `p.CurMap != null` 防呆。
   - `AC30.cs`：重寫 `DepositToSlot`、`WithdrawToSlot`、`AddToStorage` 與 `MoveInStorage`，禁止「先刪後判」與未重設 `Ammt` 的退回複製，並加上 `item.Stackable` 判斷。
2. **資料正確性與結構修補（P1）**：
   - `AC35.cs`：驗證 `Slot` 範圍、同步清除記憶體 `Character1ID`/`Character2ID` 與 `unLockName`，並配合 `UserDataBase` 實作寫庫。
   - `EveWarpLoader.cs` & `EveEventLoader.cs`：補上 `num7 == 0` 防呆、檢查 `File.Exists` 與解析錯誤 log 輸出。
   - `AC20.cs`：將 4 個靜態 `Dictionary` 改為 `ConcurrentDictionary`；清除重複 3 次的 `14162` 傾印碼與高頻同步寫檔；修正 `AC30.SendStorageOpen` 的 `FromFormat` 參數數量。
3. **任務事件引擎重構（P1/P2，接續 Phase 3）**：
   - 逐步移除 `AC20.cs` 對船長／羅賓遜／蘿卡／威靈商人的硬編碼特判，改由 `EveEventLoader` 讀取多分支 `subs` 條件並對接 `charquest` / `charunlocks` 資料表持久化任務進度與獎勵。
