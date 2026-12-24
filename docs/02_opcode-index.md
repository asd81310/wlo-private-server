# 02. Opcode Index（封包路由速查表）

> 查表原則：遇到封包問題先在此定位 **Client 位址** 與 **Server Handler**，不要全專案盲搜或重跑 Ghidra 找分派表。  
> Client 總表來源：`aLogin.exe` RECV (`0x006d1a75` → `0x006d1b3d`) / SEND (`0x006b6261` → `0x006b6329`)。

---

## 1. Server 已實作的 Action Codes（高頻核心）

| AC | Hex | 方向 | 關鍵 Subcodes / 功能 | Client RECV (`S→C`) | Client SEND (`C→S`) | Server Handler |
| :-: | :-: | :-: | :--- | :---: | :---: | :--- |
| **0** | `0x00` | C↔S | 連線握手 / 心跳 | `0x006d1cb9` | `0x006b648d` | `Network.ActionCodes/AC0.cs` |
| **1** | `0x01` | S→C | 玩家離線移出地圖（`sub 1`: `"bbd", 1, 1, charId` → `0x006d273d`）、版本/系統通知 | `0x006d26c3` | `0x006b64a3` | `GameMap.cs` (`RemovePlayer`)、`AC0.cs` |
| **2** | `0x02` | C↔S | 聊天訊息、GM 指令（`:battle` `:skill` `:delcode` `:warp` `:reborn` 等） | `0x006d2ca9` | `0x006b669e` | `Network.ActionCodes/AC02.cs` |
| **3** | `0x03` | S→C | 玩家外觀進入視野（`ToAC3Packet`） | `0x006d39bc` | `0x006b6b46` | `Player.cs` / `GameMap.cs` |
| **5** | `0x05` | C↔S | 角色外觀/裝備(`0`)、技能列表(`3`: `Send_5_3`)、S→C `sub 4`(`0x006d477d`, 過圖/進帳篷後解鎖場景移動 `[0x008b45bc]+0x133d0=1`)、**S→C `sub 5` 角色變身／解除變身(`"bbDW", 5, 5, charId, npcId` → `0x006d4853` → `FUN_0082d9f8`, `npcId!=0` 變身、`0` 還原)**、顯示(`8`)、快捷(`13`)；C→S `sub 17`: 回重生點(`0x006b70de`, `1`=新手海灘 `11016`、`2`=記錄點/克蘭村 `12000`、`3`=遊樂場 `11094`) | `0x006d4635` | `0x006b6bbb` | `ActionCodes/AC05.cs`、`Player.cs`、`GameMap.cs` |
| **6** | `0x06` | C↔S | 地圖移動（`sub 1`: 走路座標廣播） | `0x006d4ad5` | `0x006b7186` | `Network.ActionCodes/AC06.cs` |
| **7** | `0x07` | S→C | 玩家座標同步（`charId, mapId, x, y`） | `0x006d4e64` | `0x006b7394` | `GameMap.cs` |
| **8** | `0x08` | C↔S | 屬性配點/同步（`sub 1`: 玩家屬性/經驗/技能，`statId=62` 潛能、`statId=110` 技能等級、`statId=111` 技能熟練度 EXP；`sub 2`: 寵物屬性/技能 `SendPetStat`） | `0x006d50c6` | `0x006b7441` | `ActionCodes/AC08.cs`、`Player.cs` |
| **9** | `0x09` | C↔S | 角色建立(`1`)、角色刪除與暗碼驗證(`2`) | `0x006d547c` | `0x006b755b` | `Network.ActionCodes/AC09.cs` |
| **10** | `0x0a` | S→C | 玩家狀態/頭銜/顯示控制（`sub 3`） | `0x006d554f` | `0x006b79b9` | `GameMap.cs` |
| **11** | `0x0b` | C↔S | 進入戰鬥(`250`: `Send_11_250` 32B/fighter，須將收件者本人排第一位以取得 `slot 1`)、離戰(`0`)、移出戰格(`1`: `11,1,gx,gy`)、戰中增援/召寵(`5`: `battleType`+31B/fighter) | `0x006d5a66` | `0x006b7dfc` | `ActionCodes/AC11.cs`、`BattleManager.cs` |
| **12** | `0x0c` | C↔S | 地圖傳送門（`sub 1`: 踩傳點 `Warp_In`/`Warp_Out`） | `0x006d5cd8` | `0x006b854e` | `ActionCodes/AC12.cs`、`GameMap.cs` |
| **13** | `0x0d` | C↔S | 組隊系統（`1`邀請、`3`同意、`4`踢人/離隊、`5`隊長轉移、`10`拒邀） | `0x006d60d8` | `0x006b85c3` | `ActionCodes/AC13.cs`、`PartyManager.cs` |
| **14** | `0x0e` | C↔S | 好友系統（`1`列表、`2`新增、`3`刪除、`4`狀態通知、`5`私訊） | `0x006d6561` | `0x006b8da0` | `ActionCodes/AC14.cs` |
| **15** | `0x0f` | C↔S | 寵物出戰/休息/改名/放生/騎乘（`2`放生、`11/12`騎寵上下）與載具上下（C→S：`9`乘坐、`10/14`下船；S→C：`10`上載具、`11`下載具） | `0x006d6d90` | `0x006b943a` | `ActionCodes/AC15.cs`、`Player.cs` |
| **19** | `0x13` | C↔S | 寵物出戰(`1`) / 休息(`2`) 同步 | `0x006d76f9` | `0x006bb8be` | `ActionCodes/AC19.cs` |
| **20** | `0x14` | C↔S | **NPC 互動與任務對話**（C→S：`1`點擊NPC、`4`點擊門/吊繩/梯子、`6`對話下一頁、`8`踩門/觸發、`9`選單選擇；S→C：`1..6`對話/選單、`7`事件/傳送鎖定並觸發下一幀回送 `AC 20,6`、`8`結束解鎖） | `0x006d788a` | `0x006bba84` | `ActionCodes/AC20.cs`、`QuestEventEngine.cs` |
| **22** | `0x16` | S→C | **地圖 NPC/物件狀態控制**（詳見下方第 2 節：`1`鎖定影格 `0x11f`、`2`NPC移動、`4`批次狀態、`6`設 `0x1eec`、`10`隱藏、`11`顯示） | `0x006d91a0` | `0x006bbf96` | `QuestEventEngine.cs`、`GenericMap.cs` |
| **23** | `0x17` | C↔S | **背包/裝備/合成/撿取/過圖標記/兌換卡自選**（`2`撿物、`4`地上物、`9/15`扣物/更新、`13/14`合成、`17/18/22/23/24`寵物裝備、`32/76/102/112/122/132/138`過圖控制、`54/87/115`消耗/裝備、`108`↔`133` Type-40 兌換卡自選介面） | `0x006d960e` | `0x006bc093` | `ActionCodes/AC23.cs`、`Inventory.cs`、`GameMap.cs`、`MallBoxHelper.cs` |
| **24** | `0x18` | S→C | **任務記事本（`Mark.dat`）**（`1`進度+、`2`進度-、`4`清除、`5`完成bit、`6`登入批次進行中、`7`登入批次已完成bit） | `0x006dc8c7` | `0x006c350e` | `MissionHelper.cs`、`MarkDatLoader.cs` |
| **25** | `0x19` | C↔S | 玩家交易（`1`申請、`2`同意、`3`放物、`4`放金幣、`10`確認、`11`取消、`23`完成） | `0x006dce03` | `0x006c3987` | `ActionCodes/AC25.cs`、`TradeManager.cs` |
| **27** | `0x1b` | C↔S | 商店買賣（`1`買、`2`賣） | `0x006dd6c7` | `0x006c44a6` | `ActionCodes/AC27.cs` |
| **29** | `0x1d` | C↔S | **錢莊／金幣銀行與倉庫開窗**（C→S：`1`存款、`2`提款、`3/4/5`餘額同步與解鎖；S→C：`1`存款回執、`2`提款回執、`3`提示、`4`餘額同步、`5`開錢莊、`6`開道具倉庫、`7/8`解鎖） | `0x006dd99b` | `0x006c45e6` | `ActionCodes/AC29.cs`、`AC30.cs` |
| **30** | `0x1e` | C↔S | 倉庫存取（`1..5` 開啟/存入/取出/移動） | `0x006ddb93` | `0x006c47bc` | `ActionCodes/AC30.cs` |
| **31** | `0x1f` | C↔S | **寵物倉庫／寄放（10 格）**（C→S：`1`寄放、`2`領回、`3`交換、`4`刪除／清空；S→C：`3`寄放、`4`清空、`5`領回、`6`整批、`7`開窗、`8/9/12`解鎖刷新、`11`寫入、`15`交換；完整持久化 `charpetstorage`） | `0x006ddd11` | `0x006c4ba1` | `ActionCodes/AC31.cs` |
| **32** | `0x20` | C↔S | 表情動作（`2`表情、`3`姿勢/坐下） | `0x006de117` | `0x006c4edb` | `ActionCodes/AC32.cs` |
| **34** | `0x22` | C↔S | **商城／點數餘額與目錄同步請求**（C→S `sub 1`：開啟商城／遊樂場機台前查詢，伺服端回覆 `AC 35,4` ＋ `AC 75,1/3/9`；另含 `sub 2`；**非載具上下車**，載具上下車為 `AC 15`） | `0x006de3d8` | `0x006c53a6` | `ActionCodes/AC34.cs`、`AC75.cs` |
| **35** | `0x23` | C↔S | 創角/選角/登入流程控制（`2`登入完成確認） | `0x006de498` | `0x006c54c1` | `Network.ActionCodes/AC35.cs` |
| **40** | `0x28` | C↔S | **快捷鍵列 F1～F8（道具／技能綁定與登入還原）**（C→S `40, 1, kind(1), id(2 LE), page(1), slot(1)`：`kind=1`道具/`2`技能；S→C `40, 1, [kind(1), id(2 LE), page(1), slot(1)]*N` → `RE_00673f5c`） | `0x006e0494` | `0x006c6f52` | `ActionCodes/AC40.cs`、`WorldServer.cs` |
| **50** | `0x32` | C↔S | **戰鬥指令與演出**（C→S：玩家/寵物出招；S→C：`1`單人或合擊多區塊行動封包 `BuildComboActionPacket`、`6`回合切換） | `0x006e0b68` | `0x006c7b8d` | `ActionCodes/AC50.cs`、`BattleManager.cs` |
| **53** | `0x35` | S→C | **戰鬥異常狀態特效同步**（`sub 1`：`53, 1, gridX(1), gridY(1), slotType(1), skillId(2 LE)` → `FUN_00787250`；`skillId!=0` 掛上冰塊／石化／睡眠／混亂／中毒／麻痺／封魔特效、`0` 移除） | `FUN_00787250` | - | `BattleManager.cs` (`BroadcastBattleStatusVisual`) |
| **57** | `0x39` | C↔S | **遊樂場小遊戲開關**（S→C `1`開啟小遊戲視窗 `57,1,type,param(2),flag`、`2`關閉；C→S `1,0` / `2`關閉小遊戲並發送 `20,8`） | `0x006e0ebe` | `0x006c8316` | `ActionCodes/AC57.cs`、`QuestEventEngine.cs` |
| **62** | `0x3e` | C↔S | 帳篷家具擺設/移動/收納/地磚壁紙拖曳(`10, 11`)/電梯樓梯風景門(`14`)/置物櫃/寵物家具/車庫與展示台/點唱機 BGM/互動小物(`57, 60, 64..66`)（`sub 1..12, 14, 15, 19, 20, 41..44, 47..49, 51, 52, 55, 57, 60, 61, 64..66`；S→C `50, 54, 55, 57, 59`） | `0x006e1323` | `0x006c982b` | `ActionCodes/AC62.cs`、`Tent.cs` |
| **63** | `0x3f` | C↔S | 帳號登入驗證、伺服器列表、選角進遊戲（`sub 0..4`） | `0x006e1337` | `0x006cc882` | `Network.ActionCodes/AC63.cs`、`UserDataBase.cs` |
| **64** | `0x40` | C↔S | 工作台製作（`Compound2.dat` 依 1-based record index 製造：`sub 1..4` / `S→C 1..5, 11`） | `0x006e140b` | `0x006cce7b` | `ActionCodes/AC64.cs`、`Compound2DatLoader.cs` |
| **65** | `0x41` | C↔S | 帳篷/小屋進出、收起、外觀與擴充（C→S：`1`進入、`2`收起 `65,2,invSlot`、`3`開啟、`4`關閉、`5`離開、`11`同步、`12`外觀變更 `styleId,bagSlot,mode` 或舊版擴充、`14`上鎖；S→C：`4`通知收起、`12` 帳篷擴充 `"bbbb", 65, 12, sizeLevel(1..3), floor(0|1)`） | `0x006e141f` | `0x006cd1e4` | `ActionCodes/AC65.cs`、`Tent.cs` |
| **71** | `0x47` | C↔S | **遊樂場機台抽獎（13 台全實裝）**（`6`轉蛋1代、`7`夾娃娃、`8`彩鑽拉霸、`9`拳擊、`10`爆鑽拉霸、`11`經驗藥水小瑪莉、`12`彩鑽小瑪莉、`14`爆鑽裝備小瑪莉、`16`翻翻樂、`19`藥水拉霸、`20`戳戳樂、`21`轉轉樂、`22`轉蛋2代；Client 預設忽略：`13,15,17,18`；支援 `payMode=0/1`點數與 `2`代幣 `34007/34008/34157`） | `0x006e1ad8` | `0x006cdc35` | `ActionCodes/AC71.cs` |
| **74** | `0x4a` | C→S | **衛星定位器／定位儀**（`34006`/`34195`/`34373`，`FUN_007e9390` → UI `0x0052fed4`；`sub 1/2` 附目標玩家名、`sub 3` 參數、`sub 4` 確認／關閉；查線上目標並回報地圖座標，全分支送 `AC 23,15` 解鎖且不誤扣道具） | - | `0x006ce724` | `ActionCodes/AC74.cs` |
| **75** | `0x4b` | C↔S | **點數商城**（C→S：`1/5`購買、`2/4`目錄與餘額、`3`餘額；S→C：`1`目錄 10B/筆、`3/9`餘額、`4`購買回執、`7`開放狀態） | `0x006e2215` | `0x006ce8e2` | `ActionCodes/AC75.cs` |
| **76** | `0x4c` | C↔S | **帳篷智慧女僕／執事**（C→S/S→C：`1`開物品銀行、`2`開寵物倉庫、`3`更換服裝、`250`關閉解鎖） | `0x006e2338` | `0x006ceb51` | `ActionCodes/AC76.cs` |
| **80** | `0x50` | C↔S | **便利商店點數貨架與等級升級服務**（`OpenShop d1=13/21/23`；S→C `1`開貨架、`2/7/8`失敗解鎖、`3`購成、`4`開升級確認、`5/6`升級扣點；C→S `1`購買、`2`人物升級、`3`寵物升級） | `0x006e2406` | `0x006cefcf` | `ActionCodes/AC80.cs`、`AC20.cs` |
| **86** | `0x56` | C↔S | **失物招領員**（`OpenShop d1=24`；S→C `86,3,2`「目前沒有失蹤物品可領取」+ `20,8`；C→S `1/2`安全解鎖） | `0x006e2c64` | `0x006d0499` | `ActionCodes/AC86.cs`、`AC20.cs` |
| **89** | `0x59` | C↔S | **登入/活動通知封包**（C→S `0, param(4)` 登入固定送 `59 00 5f 00 00 00`、另有 `sub 1`；S→C 僅處理 `1, 1, val(4)` 聊天訊息+頭頂氣泡，無輸入鎖，單機靜默消費） | `0x006e305b` | `0x006d069c` | `ActionCodes/AC89.cs` |
| **91** | `0x5b` | C↔S | **福袋內容右鍵預覽**（C→S `1, bagItemId(2), cachedVer(1)`；S→C `2, bagItemId(2), version(1), [itemId(2), qty(1)]*N` → `RE_0058474c`） | `0x006e3153` | `0x006d088e` | `ActionCodes/AC91.cs`、`MallBoxHelper.cs` |
| **92** | `0x5c` | C↔S | **客戶端布林旗標同步**（C→S 固定 2B `[92, flag(0\|1)]` 對應 `Player+0x2164`，登入送 `5c 01` 無等待鎖；S→C 轉交 `[0x008b45bc]->0x008406e4` 未反編譯，單機靜默消費） | `0x006e3167` | `0x006d095e` | `ActionCodes/AC92.cs` |
| **104** | `0x68` | C↔S | **活動領獎清單／網頁儲值跳轉**（C→S `104, 1` 查詢獎勵、`104, 2` 開啟外部儲值頁；S→C `104, 1, 1, flag(1), count(1), [itemId(2 LE), qty(1)]*N` → `RE_0054a3c8`；`104, 2` 呼叫 `ShellExecuteA("http://rhodestory.com/pay...")`；單機安全消費） | `0x006e317b` | `0x006d09b5` | `ActionCodes/AC104.cs` |
| **183** | `0xb7` | C↔S | **跨服／PVP 自動搓合配對**（C→S `1/2, charId(4)` 報名/取消、`7/8/9` 刷新查詢、`11/12/17` 配對操作；S→C `183, 29 (0x1d)` 顯示「伺服器忙碌中, 請稍候再試」並清除客戶端配對鎖 `0x00547794/774/784`） | `0x006e3211` | `0x006d0b27` | `ActionCodes/AC183.cs` |
| **184** | `0xb8` | C→S | **能力提升丸**（`34445..34450`，`FUN_007e9d34` → UI `0x00548a58`；`sub 1` 固定 3B `[184, 1, bagSlot(1..50)]`，轉交 `MallBoxHelper.TryUseFunctionalItem` 處理上限 200、`AC 8,1` 同步與單次 `AC 23,15` 解鎖） | - | `0x006d0d48` | `ActionCodes/AC184.cs`、`MallBoxHelper.cs` |
| **195** | `0xc3` | S→C | 登入驗證初始封包 | - | - | `Network.ActionCodes/AC195.cs` |

---

## 2. 已逆向驗證的關鍵 Subcode Wire Format

### `AC = 15` 寵物欄（固定 4 格 Sparse Slot）與載具系統（Client SEND `0x006b943a` / RECV `0x006d6d90`）
> **寵物欄稀疏槽位模型（已逆向驗證與伺服端 1:1 同構）**：客戶端 `player+0x21e8[1..4]` 為固定 4 格稀疏陣列。`RECV AC 15, 2`（`FUN_008158f4`）僅清空目標 `slot`（`+0xb0 = 0`）且**不**左移後方槽位；`RECV AC 15, 1`（`RE_00815228`）由 `1..4` 尋找第一個空位（`+0xb0 == 0`）寫入。伺服端 `Player.RemovePet` 對應僅清空 `_pets[slot - 1]` 而不左移其他槽位與 `ActivePetSlot`/`MountedPetSlot`（已全面移除舊版 `AC31.ResyncCompactedPartyPets`）；僅於登入 `Player.LoadPets` / `SendAllPetsOnLogin` 發送登入 `AC 15, 1` 前一次性將 DB 稀疏槽位依原 `slot` 升冪壓縮對齊至 `1..N` 並回寫 `charpets`。

| 方向 | Sub | Client 位址 / 函式 | Wire Format | 行為 |
| :-: | :-: | :--- | :--- | :--- |
| C→S | `9` | `0x006b98e9` | `15, 9, invSlot(1), itemId(2)` | 從背包點擊使用/乘坐載具（如木筏 `48016`） |
| C→S | `14` | `0x006b9d01` | `15, 14, invSlot(1), itemId(2)` | 下載具 / 收回載具 |
| S→C | `10` | `0x006d6e93` → `FUN_0083bf94` → `FUN_0083cb9c` | `"bbbDW", 15, 10, invSlot, charId, itemId` | **實際上載具**：建立 `player+0x2084`、設騎乘狀態 `+0x207d=2`、標記背包格 `+0x1c=2` |
| S→C | `11` | `0x006d6ea7` → `FUN_0083be7c` | `"bbbD", 15, 11, invSlot, charId` | **實際下載具**：解除 `+0x2084` 與 `+0x207d=0`，清背包格 `+0x1c=0`（`invSlot` 須為 `1..50`） |
| S→C | `14` | `0x006d6ee3` → `FUN_0083eb54` | `"bbbDDW", 15, 14, invSlot, charId, fuelTicks, damage` | **更新載具燃料/耐久**：寫入 `inv[slot]+0x20=fuelTicks`（`0x0083ece8` 上限 `round(Item.dat[Rank]*1.3)*1800`，例如木筏 `48016` Rank=5 上限 `10800`）、`+0x24=damage` |
| S→C | `15` | `0x006d6ef7` → `FUN_0083b504` | `"bbDW", 15, 15, charId, itemId` | 僅播放膠囊召喚特效，不會進入載具騎乘狀態 |
| S→C | `19` | `0x006d6f47` → `FUN_00705e38` | `15, 19, count(1), id1(1)...` | 操作 `[0x008b539c]` 載入解鎖資源／旗標表（`id < 0x59` 寫 `obj+6+id=1`，`id < 0x1e` 由 `DAT_008a8c6c` 載入資源；`id >= 0x59` 寫 `obj+0x50c=id-0x58`）；**非寵物倉庫或寵物轉生視窗** |
| S→C | `20` | `0x006d6f5b` → `FUN_00705548` | `"bbbb", 15, 20, val1, val2` | 寫入 `[0x008b539c]+4 = val1`，非戰鬥（`Player+0x1f16==0`）時呼叫 `FUN_0070595c(obj, val1, val2)`；**非寵物倉庫或寵物轉生視窗** |
| S→C | `25` | `0x006d71d3` → `FUN_007fdd8c`（`[0x008b4714]`） | `"bbDWW", 15, 25, charId(4), petNpcId(2), val(2)` | **同地圖他機玩家寵物外觀／變身同步**：以 `FUN_00802038([0x008b45bc], charId)` 查得他機玩家並掃描寵物欄 `1..4`（`+0x21e8 + slot*4`），比對 `pet+4 == petNpcId` 後呼叫 `FUN_00817e74(pet, val)`（與 `AC 5` 外觀／變身函式相同）；**非寵物轉生視窗** |
| S→C | `26` | `0x006d71e4` → `FUN_007fe8f0`（`[0x008b4714]`） | `"bbDb", 15, 26, charId(4), val(1)`（`FUN_00504f14` type `3, 0`） | **出戰寵物單字節狀態同步**：本機（`[0x008b56a0]`）或同地圖他機玩家皆取 `Player+0x2230`（出戰寵槽位）呼叫 `FUN_0083271c(player, activeSlot, val)`；**非寵物轉生視窗** |
| S→C | `27` | `0x006d71f5` → `FUN_007fe9ec`（`[0x008b4714]`） | `"bbDbb", 15, 27, charId(4), petSlot(1), val(1)`（`FUN_00504f14` type `3, 0, 0`） | **寵物狀態同步（含戰鬥單位鏡像）**：本機以 `petSlot`、他機以 `+0x2230` 呼叫 `FUN_00832734(player, slot, val)`；若處於戰鬥中（`+0x1f16 != 0 && != 4`），再由 `FUN_007955d8([0x008b5244], petNpcId, charId)` 查戰格並呼叫 `FUN_00846d1c(fighter, val)`；**非寵物轉生視窗** |
| S→C | `28` | `0x006d7206` → `FUN_007febd4`（`[0x008b4714]`） | `"bbDbb", 15, 28, charId(4), petSlot(1), state(1)`（`FUN_00504f14` type `3, 0, 0`） | **本機寵物狀態旗標 `+0x1f9b` 更新**：僅處理 `charId == selfCharId`，寫入 `pet[petSlot]+0x1f9b = state`（對應 `AC 31` 寵物倉庫偏移 `+0x2a74`）；若由 `2 → 1` 則以 `pet+9` 名稱套用 `0x007fed9c` 顯示 2000ms 提示，寫入後若 `== 2` 呼叫 `func_0x0068988c([0x008b4908], petSlot)`；**非寵物轉生視窗** |

### `AC = 19` 寵物出戰／同圖同步（Client SEND `0x006bb8be` / RECV `0x006d76f9`）
- **S→C `sub = 7`**（`0x006d7876` → `FUN_007fdcd0`）：`"bbD", 19, 7, charId` — 透過 `FUN_00802038(mapMgr, charId)` 查找同地圖玩家，呼叫 `FUN_00818b30(otherPlayer, 0)`，若對方 `otherPlayer+0x21ec` 寵物存在（`NpcID != 0`）再呼叫 `FUN_008158f4(otherPlayer, 1, ...)` 刷新跟隨／外觀狀態；**非寵物轉生視窗**。

### `AC = 25` 交易系統（Client SEND `0x006c3987` / RECV `0x006dce03`）
| 方向 | Sub | Client 位址 / 函式 | Wire Format | 行為 |
| :-: | :-: | :--- | :--- | :--- |
| C→S | `1` | `0x006c3a01` | `25, 1, targetCharId(4)` | 發起交易（伺服端立即對雙方建立 session 並回送雙向 `S→C 25, 1`） |
| C→S | `2` | `0x006c3a9a` / `0x00759189` | `25, 2, gold(4), [invSlot(1)]...` | 鎖定交易金額與物品（「確定」按鈕，每格道具僅送 1 byte `invSlot`，整格堆疊交易） |
| C→S | `3` | `0x006c3b59` | `25, 3, flag(1)` | `1`=確認交易（「交易」按鈕）、`2`=取消交易（「取消」按鈕） |
| S→C | `1` | `0x006dcea1` → `FUN_007ba790` | `"bbD", 25, 1, partnerCharId` | 開啟交易視窗（顯示對方名稱，雙方皆須收到） |
| S→C | `2` | `0x006dceb5` → `FUN_007ba848` | `"bbb", 25, 2, statusCode` | 關閉交易視窗並顯示結果（`3`=取消交易、`4`=雙方交易完成、`6`=金錢不足、`7`=物品過多、`8`=戰鬥中） |
| S→C | `3` | `0x006dcec9` → `FUN_007bacc4` | `25, 3, gold(4), [30B item block]...` | 同步對方鎖定內容（每筆道具 30B：`itemId(2), qty(1), damage(1), 26B zeros`；`FUN_007bacc4` 以 `(len-5)/29` 計數但每輪呼叫 `FUN_00504f14` 讀 30B） |
| S→C | `20` | `0x006dd052` → `RE_007447dc` | `25, 20, ...`（6B 固定） | **寵物狀態通知（非交易預覽封包）** — `TradeManager.SetOfferGold` 嚴禁誤發 |
| S→C | `23` | `0x006dd08e` → `RE_00744a70` | `25, 23, ...`（9B 固定） | **贈物聊天通知（非交易預覽封包）** — `TradeManager.SetOfferItem` 嚴禁誤發 |

### `AC = 23` 丟棄、地上撿取與煉金／鑲嵌／鍛造（Client SEND `0x006bc093` / RECV `0x006d960e`）
- **C→S `sub = 3`**（`0x006bc497`）：`23, 3, slot(1), qty(1), flag(1)` — 拖出背包丟棄物品（多格道具需先透過 `Inv[slot].Parent` 還原主格）。
- **C→S `sub = 14`**（煉金／鑲嵌／鍛造／外觀縫合）：`23, 14, count(1), slot1(1), slot2(1)...`（無雙重 count）；優先處理裝備＋寶石（`Type=52/54`）鑲嵌、裝備＋鍛造卷（`34238/34239/34246/34247`）強化、`34152 拆卸鉗子`／`34155 拆卸小鉗子` 拆寶石、以及 3 格外觀縫合（`34167 針線包` 同部位裝備、`34170 武器鑄模` 同類型武器）；一般鍊金支援 2~5 件一般材料（所有不重複 3 物／2 物組合匹配 `Compound.dat`）、最多 1 本鍊金百科觸媒（`34009~34012`）、鍊金技能（`15997/15998/15999`）物等上限與熟練度經驗（`AC 8, 1`）、以及可鍊金產出池過濾（`Item.dat` `+112 == 0` 且 `+123 & 0x0008 == 0`）與失敗降階。
- **C→S `sub = 15`**（使用物品／商城與活動禮盒 `type=17/26/41`／20 種人寵轉生丹／功能道具）：`23, 15, slot(1), qty(1), target(1), extra(1)` — 由 `Inventory.onItemUsed` 優先路由至 `MallBoxHelper.TryOpenBox`（固定禮盒、動態禮盒／福袋三層解析、兌換卷／兌換卡與 `TryUseFunctionalItem`，涵蓋 20 種人寵轉生丹、洗點／回點卷 `34089/34122/34137/34139`、夥伴強化點心 `type=20` `27000..27022/27025`、通用果凍與夥伴專屬飯糰 `34014/34070/34096..34098/34126/34202..34227/34361/34362/34364`、高階百分比與固定經驗膠囊／泥金菩薩像 `34061..34065/34419/34443/34437/34503/34605/34453/34087/34191`、全系列補血／補魔劑 `34281..34286/34330..34331/34335..34340`、和平拉麵 `34073`、逃生按鈕 `34164`、記憶晶片 `37257` + 衛星定位器 `34006`，以及戰用投擲物 `33052..33055` 非戰提示防呆）；回覆 `23, 9` 扣物 + `23, 6` 給獎（或 `AC 8,1`/`SendPetAdd`/`SendPetAllStats`/`AC 20,8`）+ `23, 15` 解鎖音效（`0x006d9a92` 播放 `sound\wav0152.wav`）。
- **C→S `sub = 53` / `54`（釣魚系統，`0x006bdab3` / `0x006bdb99`，`client_re/ac_handlers/AC23_fishing_51_56_and_remote_77_82.txt`）**：
  - `23, 53, param1(1), param2(1)`（讀取 `Player+0x20b6` 與 `+0x20b7`）— 開始釣魚／拋竿；`23, 54`（2B）— 取消／停止釣魚（對應 `0x00841FDE..0x00842214` 釣魚檢查與狀態管理）。
- **C→S `sub = 78` / `79` 與 S→C `sub = 79`（自動遙控器系統，`0x006be742` / `0x006be7c5` / `0x006da8b3`，`client_re/ac_handlers/AC62_storage_7_8_9_and_remote_005b.txt`）**：
  - C→S `23, 78` + `[0x008b495c]+0x1a0`（設定字串 payload）— 啟動／上傳遙控器設定；C→S `23, 79`（2B）— 停止／關閉遙控器。
  - S→C `23, 79`（2B，`0x006da8b3` → `FUN_005b1f44`）— 強制客戶端停止遙控器、清空 `Player+0x5630..0x564a` 並關閉遙控器視窗（`34166 延時鐘`／`34168 時光斗篷`／`34180 經驗碼錶` 透過 `23, 15` 搭配遙控器計時狀態）。
- **C→S `sub = 71` (`0x47`, `SEND 0x006be2cb`, `FUN_007da694`)**：`23, 71, furnSlot(2 LE), seatIdx(1)` — 在帳篷內點擊床／浴缸／沙發／躺椅／溫泉／睡袋等休息家具；伺服端驗證身處 `Tent` 且非戰鬥／交易中後轉交 `AC62.HandleFurnitureInteraction` 恢復主角與出戰寵 HP/SP 至滿值並解鎖（無效則送 `AC 23, 15`）。
- **C→S `sub = 99` (`0x63`)**：`23, 99, furnSlot(2 LE)` — 小屋鋼琴就座，安全消費並回送 `AC 23, 15` + `AC 20, 8` 防卡死。
- **C→S `sub = 74` / `75` / `120` / `128`**（開啟商城福袋／活動禮盒／組合包／糖果袋／寵物蛋／琉璃石袋 `type=17/25/26/41`）：
  - `sub = 75` (`0x4B`, `SEND 0x006be54a`) / `sub = 128` (`0x80`, `SEND 0x006c2286`)：`23, 75|128, slot(1), extra(1)`（舊版硬編碼禮盒 `34080..34268` + `34028` 走 `75`；`Type=41` 及新版福袋走 `128`）。
  - `sub = 120` (`0x78`, `SEND 0x006c185d`)：`23, 120, slot(1)`（僅 1B `slot`）— `FUN_00751ab4` → `FUN_007e81cc` 對**全部 200 款 `Type=26` 福袋／組合包**（含商城 `35100..35110` 8 款組合包）固定發送此子碼！
  - `sub = 74` (`0x4A`, `SEND 0x006be4a2`)：`23, 74, slot(1)`（僅 1B `slot`）— `34078 糖果袋` 專用發包。
  - 以上皆轉交 `MallBoxHelper.TryOpenBox(..., allowFallback: false)`，依序走 `_fixedBoxes`/`_randomBags`/`TryResolveDynamicBoxRewards`，回覆 `23, 9` + `23, 6` + `23, 15`。
- **C→S `sub = 76` (`0x4C`, `SEND 0x006be630`, `34058 遙控器` / `34128 電子遙控器` `spec=105`)**：`23, 76, bagSlot(1)` — `FUN_00751ab4` → `FUN_007e60f4` 雙擊遙控器時發送；伺服端驗證道具為 `34058`/`34128`（`spec=105`），未啟動時回應遙控器開啟／提示並送 `AC 23, 15` 解鎖（搭配 `AC 23, 78/79` 啟停遙控器）。
- **C→S `sub = 82` (`0x52`, `SEND 0x006beac5`, `FUN_007cbef8` `param_4 != 0` 快捷／交替使用道具)**：`23, 82, bagSlot(1), qty(1), target(1), extra(1)` — 與 `AC 23, 15` 結構一致，轉交一般使用／功能道具流程並確保發送 `AC 23, 15` 解鎖。
- **C→S `sub = 89` (`0x59`, `神行卷軸 34163` / `竹蜻蜓 34169` 城鎮傳送)**：`23, 89, destId(1), slot(1), mode(1)`（`destId` 在前、`slot` 在後；`mode=1` 神行卷軸 `34163`、`mode=2` 竹蜻蜓 `34169`）。`destId` `1..40` 對應 `aLogin.exe` `0x8a7c18` 傳送選單表（`1=中國漁村, 2=加爾喀達, ..., 13=南島, 14=北島, ..., 39=長安, 40=凝視之森`），落地座標採自 `eve.Emg` `58001`／傳送門實證座標。
- **C→S `sub = 83` (`0x53`, `SEND 0x006bec1b`, caller `0x0074d240`) 與 `sub = 85` (`0x55`, `SEND 0x006bee58`, caller `0x00755211`, UI `0x00755218..0x007556f8`)（遺忘捲軸／遺忘之卷／遺忘寵卷／回點寵卷／重置寵卷洗點介面）**：
  - `sub = 83`（6B）：`23, 83, bagSlot(1), modeOrQty(1), targetSlot(1), minusStat(1)` — 單減點介面（主角 `34089/34122` 扣指定屬性 1 點轉為 `SkillPoints`；寵物捲扣指定屬性後依道具語意分配）。
  - `sub = 85`（7B）：`23, 85, bagSlot(1), modeOrQty(1), targetSlot(1), minusStat(1), plusStat(1)` — 指定減一項、加一項介面（`targetSlot`: `1..4` 為寵物槽、`0` 或 `5` 為主角；`minusStat`/`plusStat`: `1=STR, 2=CON, 3=INT, 4=WIS, 5=AGI`，`minusStat==0` 回退自動選點）。
  - 伺服端由 `AC23.RecvStatResetScroll` 轉交單一入口 `MallBoxHelper.TryUseStatResetScroll`（與 `AC 23, 15/82` 共用 `TryUseStatResetScrollCore`），驗證 `1 + GetPotentialCumulativePoints(Potential)` 下限與寵物 `Lv.20` 門檻、重算 HP/SP 上限並截斷當前值、重算寵物裝備與騎乘馬鞍加成、同步 `Send8_1(false)` / `SendPetAllStats` + `SavePetsNow()`，且所有成功／拒絕路徑統一回送 `AC 23, 15` 解鎖。
- **C→S `sub = 89`**（`神行卷軸 34163` 傳送）：`23, 89, slot(1), destId(1), extra(1)` — `AC23.RecvTeleportScroll` 轉交 `MallBoxHelper.TryUseTeleportScroll` 依 `aLogin.exe` `0x008a192c` 目的地索引 `1..19` 扣次並傳送至對應村莊。
- **C→S `sub = 109` (`0x6D`, `SEND 0x006c0f2f`, `34169 竹蜻蜓` / `34332 神奇竹蜻蜓`)**：`23, 109, payload(...)` — `FUN_007cbef8` → `FUN_007e9778` → `FUN_005f7b60(..., 2)` 確認後於 `0x005f8d30` 送出（附帶輸入框目標玩家名稱或目的地字串）；伺服端依線上角色名稱（或好友／目的地）消耗 1 次傳送並送 `AC 23, 15`（查無線上目標／不可傳送時提示不扣次並送 `AC 23, 15`）。
- **C→S `sub = 111` (`0x6F`, `SEND 0x006c1075`, caller `0x00845886`)**：`23, 111, paramByte(1)`（3B，如 `param=2`，旁有「擺攤中,取消操作」、「搭乘交通工具中,取消操作」、「所在場景無法使用該功能」）— `AC23.RecvSub111` 安全讀取 `paramByte`、寫入 `_ac23_debug.log`、依戰鬥／交易／載具／單機場景送出友善取消提示並回送 `AC 23, 15` 解鎖。
- **C→S `sub = 91` (`0x5B`, `SEND 0x006bf6d9`, `34017 狗骨頭`)**：`23, 91`（0B payload，由 `FUN_005eabdc`/`FUN_005ead88` 送出）— 消耗背包 `34017` 觸發效果／聊天提示並送 `AC 23, 15`。
- **C→S `sub = 94` / `92` / `93` (`0x5E / 0x5C / 0x5D`, `SEND 0x006bf849 / 0x006bf743 / 0x006bf7c6`, `34022 帳篷調色盤` / `34160 造型黏土` / `34455 海賊忠犬屋`)**：
  - `sub = 94`：`23, 94, bagSlot(1), mode(1)`（`mode=1` `34022`、`mode=2` `34160`、`mode=3` `34455`）— `FUN_007cbef8` → `FUN_005ed1a0` 雙擊道具送出；可與 `AC 23, 92/93`（`23, 92|93, slotIdx(1), param(1), itemId(2 LE)`，`FUN_005eda98` 確認送出）配合更新帳篷外觀／配色、消耗道具並回送 `AC 23, 15` 解鎖。
- **C→S `sub = 105` (`0x69`, `SEND 0x006c0ad4`, 裝備介面確認送出)**：`23, 105, mode(1), slots...`
  - `mode = 1`（`0x006c0aed` → `FUN_005d04d4` `34167 針線包` / `34170 武器鑄模`）：接續 3 格 slot（外觀裝、數值裝、工具格），對接既有 `TryHandleSpecialCompoundTriple` 外觀縫合邏輯並送 `AC 23, 15`。
  - `mode = 2`（`0x006c0ba3` → `FUN_005d3124` `34198 還原寶盒`，`0x005d35c0..0x005d3612`）：`23, 105, 2, slotA(1), slotB(1)`（其一為 `34198`、另一為待還原裝備格；伺服端自動識別兩格位置）— 消耗 `34198` 將目標裝備清除 `Forge`/`SocketID`/`BombID`/`SewID`/`Damage` 還原初始狀態，同步 `23, 9` + `SendSlotRefresh` + `23, 15`。
  - `mode = 3`（`0x006c0c59` → `FUN_005d3c38` `34631`）：`23, 105, 3, slotA(1), slotB(1)` — 驗證並安全處理／送 `AC 23, 15` 解鎖。
- **C→S `sub = 112` (`0x70`, `SEND 0x006c1112`, `34194/34200 包裝盒` / `34515/34516 包裝箱`)** 與 **`AC 62, 34` (`0x22`)**：
  - `23, 112, mode(1), slotA(1), slotB(1)`（`mode=1` `0x005d2b36` 打包、`mode=2` `0x005d2b97` 取消／拆包；`34059/34194/34515` 亦於雙擊發送 `AC 62, 34`）— 需實作安全解鎖 `AC 23, 15` 與道具包裝／拆包或明確提示防卡死。
- **C→S `sub = 134` (`0x86`, `SEND 0x006c2ddd`, `34399 燃料儲存罐`)**：`23, 134, mode(1), slot(1)[, ...]`（`mode=1` `FUN_005e3fb8` 存入燃料、`mode=3` `FUN_005e3ce0` 取出燃料）— 需處理燃料操作並回送 `AC 23, 15` 防卡死。
- **C→S `sub = 84` (`0x54`, `SEND 0x006bed74`, `34104 修復扳手` / `34105 萬用接著劑` 修復介面)**：`23, 84, itemId(2 LE), targetSlot(1), toolSlot(1)` — 客戶端 `byte[47]=0x82` 雙擊開修復窗（`FUN_005a5360`）拖入損壞道具按確認送出；`AC23.RecvRepairItemUi` → `MallBoxHelper.TryRepairItemByUi` 消耗 1 個工具並將目標 `Damage` 歸零（載具同步 `AC 15,14`、一般道具 `SendSlotRefresh`）後回送 `AC 23,15`。
- **C→S `sub = 86` (`0x56`, `SEND 0x006befef`, `34152 拆卸鉗子` / `34155 拆卸小鉗子` 拆卸介面)**：`23, 86, eqSlot(1), plierSlot(1), mode(1)`（`mode=1`: `34152`、`mode=2`: `34155`） — 客戶端雙擊開拆卸窗（`FUN_005e6d9c`）按確認送出；`AC23.RecvUnsocketGemUi` 驗證 `34155` 僅能拆 `Rank <= 25`（+50 以內）寶石，拆除後發放寶石並回送 **S→C `AC 23, 143`（`0x8F`, `FUN_005e7748` + `FUN_007c8600`：`"bbbbbDb", 23, 143, 1, 1, eqSlot, damage, 0`）** 原地清除客戶端 `SocketID` 並跳提示。
- **C→S `sub = 96`**（使用寵物／道具兌換卷 `type=21` 與活動／懷舊兌換卡 `type=40`）：`23, 96, slot(1)` — `AC23.RecvUseExchangeTicket` 轉交 `MallBoxHelper.TryUseExchangeTicket`，支援 Branch A（`ExclusiveNpcID > 0` 召喚夥伴並由 `PetHelper.TryGetDefaultEquip` 自動配專武）、Branch B（8 種原廠未命中特例含 `34005` 飄幣兌換卷加 `10000` 金幣並同步 `AC 26, 4`，以及去尾 `兌換卷`/`兌換券` 查 `ItemDatLoader.FindByName`）與 Branch C（全部 `type=40` / `兌換卡` 名稱解析與分類獎池，亦相容 `23, 15` 入口）。
- **C→S `sub = 107` (`0x6B`, `SEND 0x006c0df5`, `34166 延時鐘`)**：`23, 107, itemIdxLowByte(1)` — 戰鬥中雙擊 `34166` 由 `FUN_007cbef8` 直接送出；`AC23.RecvBattleDelayClock` → `BattleManager.TryUseBattleDelayClock` 扣 1 顆 `34166` 並將當前回合 `RoundDeadline` 延長 20 秒。
- **C→S `sub = 114` (`0x72`, `SEND 0x006c1265`, 29 種變身飯糰 `byte[47]=0x42`)**：`23, 114, mode(1)=1, bagSlot(1)` — `FUN_00571e9c` → `FUN_00572190` 送出；`AC23.RecvTransformRiceball` 轉交 `MallBoxHelper.TryUseFunctionalItem`。
- **C→S `sub = 125` (`0x7D`, `SEND 0x006c2037` / `RE_006020f8`, `34270 空間膠囊` 收納交通工具)**：`23, 125, capsuleSlot(1), vehicleSlot(1)` — 客戶端雙擊 `34270` 開窗（`FUN_00601c7c`，不發封包）並拖入非膠囊載具（`FUN_00601d44` 檢 `Item.dat` `Type==39` 且 `offset 425 != 0`）後按確認發送；`AC23.RecvCapsuleVehicle` 轉交 `MallBoxHelper.TryCapsuleVehicle`，依 `TrafficDatLoader.GetCapsuleForVehicle`（彙整 `Item.dat` offset `425`、17 種經典載具膠囊 `48019..48042` 與 `TrafficSetting.txt`）將多格載具（如 `48007 機車`）濃縮為對應 1×1 載具膠囊（如 `48025 機車膠囊`）並保留耐久 `Damage`（S→C 走標準 `23,9`／`23,6`／`23,15`，`RECV AC23[125]` 為 no-op）。
- **C→S `sub = 126` / `130`**（潛能藥丸 `34269/34289/34350/34351`，其中 `34351 潛能還原丸` 介面確認送 `sub = 130`）：`23, 126|130, slot(1), target(1)` — `AC23.RecvUsePotentialPill` 轉交 `MallBoxHelper.TryUsePotentialPill`，依 `aLogin.exe` `0x008a2834` 潛能累加表（`0,1,2,3,4,6,9,13,18,24,31,39,48`）直接加減主角或夥伴五維基礎屬性（`Str/Con/Int/Wis/Agi`），並回覆 `AC 8, 1`（或夥伴 `SendPetAllStats`）+ **`AC 23, 213`（`23, 213, 1, target, newPotential`）** + `AC 23, 15`。
- **C→S `sub = 135` (`0x87`, `SEND 0x006c2e93`, 21 種夥伴轉生丹 `byte[47]=0x98/0xad`)**：`23, 135, bagSlot(1), qty(1), petSlot(1), extra(1)` — `FUN_007cbef8` 鎖定格位 `0x1f` 後送出；`AC23.RecvCompanionRebirthPill` 轉交 `MallBoxHelper.TryUseFunctionalItem` 並一律回送 **S→C `AC 23, 211, 10`（`0xD3, 0x0A`, `FUN_00601734`）** 解除客戶端背包格位鎖。
- **C→S `sub = 136` (`0x88`, `SEND 0x006c2ff5`, `34477 馬鞍強化丸` `special_status=153 / 0x99`)**：`23, 136, bagSlot(1), petSlot(1)` — 玩家開啟寵物裝備分頁（`[0x008b4f10]+0x210 != 0`）並雙擊背包內 `34477` 時由 `0x00746836..0x0074692c` 送出（無格位鎖）；客戶端先以 `FUN_007e9abc` 驗證寵物 `equips[6]`（`pet+0x7c`）為可強化馬鞍（允許 `25208` 敏捷、`25535` 猛擊、`25536` 睿智、`25539` 防禦、`25625` 魔防、`25641` 體力；拒絕 `25214` 舒適與 `25540` 降敏）（客戶端內建檢查 `[saddle+0x1c] < 0x50 (80)`，道具說明與伺服端上限統一為 `200`）。伺服端扣 1 顆 `34477`（`23, 9`）、遞增 `pet.EquipForges[5]`（上限 `200`）、存檔 `SavePetsNow()`、回送 `SendPetEquipList(pet)`（`AC 23, 24` 即時更新客戶端 `saddle+0x1c` 強化值）、若騎乘中重算 `RecalcMountedSaddleBonuses(true)`、並送 `AC 23, 15` 播音解鎖。
- **C→S `sub = 137` (`0x89`, `SEND 0x006c30df`, `34556 輕便膠囊`)**：`23, 137, capsuleSlot(1), furnSlot(1)` — `AC23.RecvCapsuleFurniture` → `MallBoxHelper.TryCapsuleFurniture`（依 `Item.dat` offset `425` 收納或安全解鎖 `AC 23,15`）。
- **S→C `sub = 213`**（`0x006dc80e` → `FUN_005d8c04`）：`"bbbbb", 23, 213, 1, target(0=主角/1..4=寵物格), newPotential(0..12)` — 立即更新客戶端 `actor + 0x1f9a` 潛能等級、刷新潛能視窗（`FUN_005dad04`）並播放成功（`sound\SEB0300.wav`）或失敗（`sound\wav0152.wav`）音效。
- **S→C `sub = 2`**（`0x006d99a0` → `FUN_007ca9d4`）：`"bbWb", 23, 2, clickId(2), 1` — 隱藏／移除地圖上的地上撿取物 `clickId`（注意是 `clickId` 而非 `itemId`）。
- **S→C `sub = 3`**（`0x006d99b4` → `FUN_007ca6b0`）：`23, 3, clickId(2), x(2), y(2), itemId(4)` — 重生／顯示地圖上的地上撿取物。
- **S→C `sub = 5` / `6` / `11`（道具延伸欄位）**：
  - `23, 5`（31B/格，`FUN_007cac78`）：`+5..+6` 保留、`+7..+10`（`nVal[2..5]`）對應 `InvItem+0x20`（一般補血／補魔罐 `34281..34286`/`34330..34331`/`34335..34340` 已使用容量 `maxCharge - remainingCharge`）、`+13..+14`（`nVal[8..9]`）`SocketID(2)`、`+23`（`nVal[18]`）`Forge(1)`、`+24`（`nVal[19]`）`BombID(1)`、`+25..+26`（`nVal[20..21]`）`SewID(2)`、`+27`（`nVal[22]`）`SaddleEnhance(1, +0x1c)`。
  - `23, 6`（29B，`FUN_007ca060`）：`+4 Damage(1)`、`+7..+10`（`extra[4..7]`）`InvItem+0x20`（補血／補魔罐已使用容量）、`+13..+14`（`extra[10..11]`）`SocketID(2)`、`+23`（`extra[20]`）`Forge(1)`、`+24`（`extra[21]`）`BombID(1)`、`+25..+26`（`extra[22..23]`）`SewID(2)`、`+27`（`extra[24]`）`SaddleEnhance(1, +0x1c)`。
  - `23, 24`（28B，`0x006d9bda` → `FUN_0082b908` → `FUN_0082a388`，寵物裝備同步）：`[6]=petSlot, [7..8]=itemId(+4), [9]=damage(+6), [12..13]=socketId(+0xc), [22]=equipForge(+0x18), [23]=bombId(+0x19), [24..25]=sewId(+0x1a), [26]=saddleEnhance(+0x1c, 0..80), [27]=0(+0x1d)`。
  - `23, 11`（**21B/件**，`FUN_007f659c` 實際呼叫 11 次 `FUN_00504f14`）：`ItemID(2), Damage(1), obj[0..1](2), SocketID(2), obj[4..11](8), Forge(1), BombID(1), SewID(2), SaddleEnhance(1, +0x1c), unk(1, +0x1d)`（`obj` 必須為 **18B**；舊版誤用 `17B` 會導致第 2 件以後每件位移 +1B，重登後 `+200`／寶石顯示遺失）。
- `C→S 23, 127`（`0x7f`，`FUN_00579fb4` → `0x006c21a0`）：`23, 127, eqSlot(1), crystalSlot(1)` — 混沌結晶（`61062` 失敗降 1 階保底 0 / `61079` 失敗不降階 / `61080` 100% 升階；0..4→1..5 階 70%、5..9→6..10 階 50%、10..15→11..16 階 30%）與極限魔導石（`61081` 失敗降 1 階保底 16 / `61082` 失敗不降階 / `61083` 100% 升階；16→17 首顆 100%、17..21→18..22 階 50%、22..26→23..27 階 35%、27..31→28..32 階 20%）；本服採雙層並存設計，階級 `1..16`（對應 `61063..61078`，`+6..+96`）與 `17..32`（對應 `61084..61099`，`+102..+192`）存於 `BombID`，與 `SocketID`（彩鑽／爆擊鑽）獨立並存。
- **S→C `sub = 208`（`0xD0`, `0x006dc6be` → `FUN_008458f8`，補血／補魔罐與填充瓶容量同步）**：
  - `"bbbbd", 23, 208, 1, bagSlot(1..50), deltaUsed(4 LE)`：累加已使用容量至 `BagUI[slot]+0xe0` 與 `InvItem[slot]+0x20` 並播 `wav0152`、清 `Player+0x5638=0`。
  - `"bbbbd", 23, 208, 3, bagSlot(1..50), totalUsed(4 LE)`：直接設定一般補血／補魔罐已使用容量 `maxCharge - remainingCharge`（客戶端 `FUN_0066b818` 顯示 `(maxCharge - totalUsed)/maxCharge`）。
  - `"bbbbd", 23, 208, 2, type(1=HP有聲|2=SP有聲|3=HP靜音|4=SP靜音), remaining(4 LE)`：直接設定 `34298 補血填充瓶`（`Player+0x5758`）與 `34299 補魔填充瓶`（`Player+0x575c`）剩餘容量（客戶端顯示 `remaining/2000000`）。
- **S→C `sub = 9`**（`0x006d9a2e` → `FUN_007c82f0`）：`"bbbb", 23, 9, slot, qty` — 自客戶端背包扣除指定格數量。
- **S→C `sub = 13`**（`0x006d9a7e` → `FUN_0060d9c8`）：`23, 13, itemId(2), qty(1), invSlot(1)`（拒絕／無匹配／滿包時只送 `23, 13`，必要時搭配 `23, 15` 解鎖；鍊金降階失敗仍產出合法低階成品並送完整 `23, 13` 與聊天提示）。
- **S→C `sub = 26`**（`0x006d9e94` → `FUN_007cb17c`）：`"bbWb", 23, 26, itemId, 1` — 顯示丟棄提示訊息（末位為 `1` 才顯示）。

### `RECV AC = 20`（`0x006d788a`，事件鎖定握手與過場／演出）
- **`RECV AC 20, 7`（`0x006d7aec`，事件／劇情鎖定握手）**：
  - **Wire Format**：`"bb", 20, 7`。
  - **行為**：客戶端設 `+0x710b = 1`（鎖定玩家操作與移動）、`+0x7109 = 0`、`+0x7108 = 1`（觸發下一幀自動回送一次 `C→S AC 20, 6`）。由於 `RECV AC 20, 1`（`FUN_006f9558`）僅設 `+0x70e8 = 1` 而不會設定 `+0x710b = 1`，伺服端在首次送出互動型 `AC 20, 1`（對話／選單／過場動畫／NPC 路徑點移動）及戰後劇情前，須先送 `AC 20, 7` 並等待客戶端回送 `C→S AC 20, 6` 後再送 `AC 20, 1`（純傳送 `dp=1 d1=3` 由 `GenericMap.Teleport` 自行送出，不重複發送）。
- **`RECV AC 20, 8`（`0x006d7b4e`，事件結束解鎖）**：
  - **Wire Format**：`"bb", 20, 8`。
  - **行為**：客戶端設 `+0x710b = 0`、`+0x7108 = 0`、`+0x7109 = 0`、`+0x70e8 = 0`，結束事件並解除玩家操作鎖定。
- **`RECV AC 20, 1` — NPC 路徑點移動／開船退場隱藏（`0x006d788a` → `FUN_006f9558`，`MODE = 4, TARGET = 3`，對應 `eve.Emg` `dp=2, d2=9`）**：
  - **Wire Format（22 bytes 含 4B 封包頭，payload 18B）**：`AC=20`, `sub=1`, `b1(1)`, `evId(2 LE)`, `subsubIndex(1)`, `MODE=4(1)`, `TARGET=3(1)`, `clickId(2 LE = ss.d1)`, `SUB(1 = (byte)ss.d3)`, `PARAM(4 LE = (uint)((ss.d4 >> 8) & 0xFF))`, `pad(2 = 0)`, `ev.ubyte1(1)`。
  - **行為（`FUN_006f9558 case 4` + `FUN_006fb888`）**：`SUB=1` 走至路徑點 `PARAM`、`SUB=2` 瞬移至路徑點、`SUB=3` 走至路徑點後自動呼叫 `FUN_0080a0a8(npc, 0x03e7fc18)` 永久隱藏消失。動畫播完（或 NPC／路徑點不存在時於下一幀）由 `FUN_006fb888` 自動回送 `C→S AC 20, 6`；伺服端發送後須設 `WaitingDialog=true` 暫停並等待 `AC 20, 6` 推進下一筆動作。

- **`RECV AC 20, 1` — NPC 轉向／面對目標（`0x006d788a` → `FUN_006f9558 case 0xb`，`MODE = 11`，對應 `eve.Emg` `dp=2, d2=10`）**：
  - **Wire Format（22 bytes 含 4B 封包頭，payload 18B）**：`AC=20`, `sub=1`, `b1(1)`, `evId(2 LE)`, `subsubIndex(1)`, `MODE=11(1)`, `clickId(1 = (byte)ss.d1)`, `pad(2 = 0)`, `SUB(1 = (byte)ss.d3)`, `PARAM(4 LE = ss.dw2)`, `pad(2 = 0)`, `ev.ubyte1(1)`。
  - **行為（`FUN_006f9558 case 0xb`）**：`SUB=1` 面向玩家、`SUB=2` 面向另一 NPC（`PARAM=targetClickId`，**客戶端未對目標 NPC 做 null-check，伺服端須先驗證目標存在**）、`SUB=3` 面向方向（`PARAM=1..8`）。設 `+0x7108=1` 下一幀自動回送 `C→S AC 20, 6`；伺服端須走 `EnsureEventLockBeforeInteractive` 並設 `WaitingDialog=true`（不可於 `ApplyPreEvents` 下發）。

### `RECV AC = 22`（`0x006d91a0` 跳表 `0x006d91b7`，地圖物件/NPC 控制）
| Sub | Client 位址 / 函式 | Wire Format（`Tools.FromFormat`） | 行為 |
| :-: | :--- | :--- | :--- |
| `1` | `0x006d91eb` → `FUN_007fbc60` | `"bbWb", 22, 1, clickId, state` | 設定 `npc[clickId]+0x11f = state`（`0`=完整、`1`=碎裂/開啟）；若由 `0 -> 1` 且 `Npc.dat+0x60 != 0` 會播放碎裂音效 |
| `2` | `0x006d91ff` → `FUN_00809f6c` | `"bbWWWb", 22, 2, clickId, x, y, dir` | 移動地圖上 NPC/怪物至 `(x, y)` |
| `4` | `0x006d939a` → `FUN_00781344` | 14B/筆：`clickId(2), state(1), pad(1), x(2), y(2), vis(1), timer(4), dir(1)` | 批次初始化地圖 NPC 狀態（`FUN_00872bcc` 為真時套用 `+0x11f`） |
| `5` | `0x006d93ae` → `FUN_008150c8` | `"bbWWW", 22, 5, clickId, x, y` | 瞬移 NPC 座標 |
| `6` | `0x006d9462` | `"bbWb", 22, 6, clickId, val` | 直接寫入 `npc[clickId]+0x1eec = val`（`1`顯示、`2`隱藏） |
| `7` | `0x006d94bd` → `FUN_00834d54` | `"bbWb", 22, 7, clickId, emoteByte` | NPC 表情氣泡（`FUN_00821ee0(npc, emoteByte+100)`，含 null-check，對應 `eve.Emg` `dp=2, d2=8`；fire-and-forget） |
| `8` | `0x006d94d1` → `FUN_00834dec` | `"bbWb", 22, 8, clickId, actionByte` | NPC 單參數動作／姿勢（`FUN_00822770(npc, actionByte, 0xFF, 0xFF)`，含 null-check，對應 `eve.Emg` `dp=2, d2=4`；fire-and-forget） |
| `9` | `0x006d94e5` → `FUN_00837a60` | `"bbWbb", 22, 9, clickId, actionByte, paramByte` | NPC 帶參數動作／姿勢（`FUN_00822770(npc, actionByte, paramByte, 0xFF)`，含 null-check，對應 `eve.Emg` `dp=2, d2=7`，如 `action=26, param=1` 倒地；fire-and-forget） |
| `10` | `0x006d94f9` → `FUN_0080a0a8` | `"bbWW", 22, 10, clickId, sec` | 隱藏物件 `sec` 秒（`sec = 0xFFFF` 時 `0xFFFF*1000 = 0x03E7FC18` → 永久隱藏 `+0x1eec=2`） |
| `11` | `0x006d957d` → `FUN_0080a0f8` | `"bbWW", 22, 11, clickId, sec` | 顯示物件 `sec` 秒（`sec = 0xFFFF` → 永久顯示 `+0x1eec=1`） |

### `RECV AC = 50, sub = 1`（戰鬥行動 / 合擊，Client `0x007864b4` / `0x00786572..0x00786758`）
- 外層：`[50, 1]` 後接 **1 至多個** `ComboActionBlock`（每個區塊開頭帶 `ushort blockLen`，支援同一回合多人／人寵合擊）。
- 每個區塊：`ushort blockLen`, `byte srcX`, `byte srcY`, `ushort skillId`, `byte unknown`, `byte targetCount`, 接 `targetCount` 筆目標結果（每筆含 `dstX, dstY, hit, atkType, effectCount` 與 `(effectType, value, sign/flag)`）。
- 內建武器普攻與動作 `skillId`（`Skill.dat` 已驗證，`BattleManager.ResolveWeaponBasicAttackSkill` / `ResolvePetBasicAttackSkill` 依 `WearAt == 3` 裝備 `Item.Type` 解析）：
  - `10001` 空手／爪（`Type=6`）、`10002` 刀／劍（`Type=1,2`）、`10003` 斧／槌（`Type=8,9`）、`10004` 魔杖／扇（`Type=5,10`）、`10005` 矛（`Type=3`）、`10006` 弓（`Type=4`）、`10007` 火槍（`Type=11`）、`10026` 火箭筒（名稱含「火箭筒」）。
  - `10008` 捕捉成功、`10009` 捕捉失敗、`10024` 一般道具使用；`10010..10012 / 10015..10020 / 10023 / 10027` 列為合法普攻動作 ID（怪物無主動技時維持實測安全之 `10001`）。
- 已逆向驗證之 `atkType`（`0x0078D4C0` / `0x0078D524` / `0x0078E801`）：`0`=一般攻擊命中（擊中影格扣血，適用近戰／遠程普攻、主動傷害技、合擊）、`1`=防禦（`60021`/`60029`/`17001`/`17003`）、`2`=援護（`60031`）、`4`=非近戰立即生效（道具、治療、復活、解狀態、純狀態、Buff／護盾、狀態跳回與毒傷）、`17`=逃跑（`18001`/`60041`）。
- 常用 `effectType` 效果碼（對應 `BattleManager.EffectCode*`）：
  - `25`：HP 變化（`sign=1` 扣血、`sign=0` 治療／復活回血，已逆向驗證）
  - `26`：SP 變化（`sign=1` 消耗、`sign=0` 回復，已逆向驗證）
  - `201`：冰凍（Freeze，`value` 為剩餘回合數；跳過回合，Server 約定碼）
  - `202`：石化（Stone，`value` 為剩餘回合數；跳過回合，Server 約定碼）
  - `203`：混亂（Confuse，`value` 為剩餘回合數；隨機目標依裝備武器普攻，空手 `10001`，Server 約定碼）
  - `204`：催眠（Sleep，`value` 為剩餘回合數；跳過回合，受 HP 傷害驚醒，Server 約定碼）
  - `205`：毒（Poison，`value` 為剩餘回合數；每回合開始扣血並搭配 `effectType=25` 下發，Server 約定碼）
  - `206`：麻痺（Paralyze，`value` 為剩餘回合數；跳過回合，Server 約定碼）
  - `207`：封魔（Seal，`value` 為剩餘回合數；禁止法術／耗魔技能並回退裝備武器普攻，空手 `10001`，Server 約定碼）
- **C→S `AC 50, sub = 2`（戰鬥中使用道具，`BattleManager.ExecuteParticipantItemTurn`）**：除既有補血／補魔道具（`skillId=10024, atkType=4`）外，支援 `34164` 逃生按鈕（一般野戰必逃 `skillId=18001, hit=1, atkType=17`；任務戰阻擋不扣物 `hit=0`）、`33052` 制式手榴彈（敵方固定傷害最高 9999，`skillId=10024, hit=1, atkType=0, DmgType=25, Sign=1`）、`33055` 強力保齡球（敵方固定傷害最高 3000）、`33053` 韓國辣年糕（敵方傷害 500 並附加混亂 `203` 2 回合；對己方回血 500）、`33054` 好孩子棒棒糖（敵方附加催眠 `204` 2 回合，`atkType=4`），擊殺末怪時自動觸發勝利結算。

### `RECV AC = 50, sub = 6`（戰鬥範圍攻擊圖樣同步，Client `RE_0078b4f8` → `FUN_00772424`）
- **Wire Format（5 bytes）**：`Pack8(50)`, `Pack8(6)`, `Pack8(srcX)`, `Pack8(srcY)`, `Pack8(pattern)`。
- **行為**：寫入施放者 `actor + 0x2784 = pattern`（`0..7`），客戶端播放 `AC 50, 1` 動畫時由 `FUN_00772424` 依 `pattern` 標記目標格 `+0x222e = 1`，再由 `FUN_0077a284` 呼叫 `FUN_0078d3ac` 套用受擊／扣血／死亡動畫：
  - `0` 單體、`1` 前後兩人、`2` 同排相鄰三格、`3` 十字（4 格）、`4` 整排（4 格）、`5` 前 1 後 3（僅 `src` 目標 `px ∈ {2,3}`）、`6` 2×3 區塊（6 格）、`7` 全場敵方（8 格）。
- 伺服端於所有 `AC 50, 1` 發送入口（單體／多體／合擊）前呼叫 `BattleManager.ResolveClientAoePattern` 下發對應 `AC 50, 6`，修正多體技只播單體動畫、怪物看起來未死卻提前結束戰鬥的問題。

### `RECV AC = 53, sub = 1`（戰鬥異常狀態視覺特效同步，Client `FUN_00787250`）
- **Wire Format（7 bytes）**：`Pack8(53)`, `Pack8(1)`, `Pack8(gridX)`, `Pack8(gridY)`, `Pack8(slotType)`, `Pack16(skillId)`（LE）。
- **`slotType` 槽位對應**（客戶端範圍 `1..8`：`1`→`+0x2550`、`2`→`+0x254c`、`3`→`+0x2554`、`4`→`+0x255c`、`8`→`+0x2558`；伺服端 `BattleManager.GetStatusVisualSlotType` 配置避免不同異常互蓋）：
  - `slotType = 1`：硬控／行動封鎖類（`Freeze`、`Stone`、`Sleep`、`Paralyze`、`Seal`）
  - `slotType = 2`：混亂類（`Confuse`）
  - `slotType = 3`：持續傷害類（`Poison`）
- **行為**：
  - `skillId != 0`：客戶端查 `Skill.dat[skillId]` 並呼叫 `FUN_007974e4(fighter, skillId, 0)` 掛上對應狀態特效（如冰塊、石化、睡眠、混亂、中毒）。若來源為道具或無對應技能時，伺服端使用 `GetDefaultStatusVisualSkillId` 預設技能 ID（`Freeze→11051`、`Stone→15035`、`Confuse→11003`、`Sleep→12041`、`Poison→11002`、`Paralyze→11026`、`Seal→15032`）。
  - `skillId == 0`：客戶端呼叫 `FUN_0079755c(fighter, oldSkillId, 0)` 移除該 `slotType` 之狀態特效（伺服端於回合狀態到期、受傷害驚醒催眠、解狀態技能／道具／女神淨化、或目標陣亡時廣播；若同一 `slotType` 仍有其他未到期狀態，改刷殘留狀態之 `skillId` 而不誤清）。

### `AC = 62` 帳篷家具系統（Client SEND `0x006c982b` / RECV `0x006e1323` → `0x007d1a50`）
- **C→S `62, 1`**：擺放地上家具 `invSlot(1), X(4), Y(4), Z(4), rot(1)`。
- **C→S `62, 2`**：收納家具 `slotIndex(2)`。
- **C→S `62, 3`**：移動／旋轉家具 `slotIndex(2), X(4), Y(4), Z(4), rot(1)`。
- **C→S `62, 4`**：將背包工具掛上工作台／父家具 `invSlot(1), parentSlot(2)`。
- **C→S `62, 5`**：資源回收桶回收物品 `invSlot(1), qty(1), furnSlot(2)`。
- **C→S `62, 6`**：從父家具拆下子工具 `childSlot(2), parentSlot(2)`。
- **C→S `62, 7 / 8 / 9`（獨立儲藏櫃／冰箱存取，`[0x008b50a4]`，`client_re/ac_handlers/AC62_storage_7_8_9_and_remote_005b.txt`）**：
  - `62, 7, invSlot(1), cabSlot(1), qty(1), furnSlot(2)`（`FUN_0075e6f8`）：自背包（`Player+0x27e8`）存入指定家具儲藏櫃格位。
  - `62, 8, fromCabSlot(1), toCabSlot(1), qty(1), furnSlot(2)`（`FUN_0075e510`）：家具儲藏櫃（`Player+0x51a4`）內部格位移動／交換。
  - `62, 9, cabSlot(1), invSlot(1), qty(1), furnSlot(2)`（`FUN_0075e60c`）：自家具儲藏櫃取出至背包。
- **S→C `62, 7 / 10 / 11 / 12 / 13 / 50`（獨立儲藏室 `39030` 同步，`RECV_AC62_007d1a50`）**：
  - `62, 7`：整批載入儲藏室內容 `N * 31B item block`（同 `AC 23, 5` 格式）+ 結尾 `furnSlot(2)`（寫入 `[0x008b50a4]+0x1d0`）。
  - `62, 10`（`0x0075e064`）：單筆新增物品至儲藏室（自動尋格，`30B + flag(1)`）。
  - `62, 11`（`0x007d1a50` case `0xb` → `FUN_0075e0b8`）：單筆寫入指定儲藏室格位（`32B`: `itemId(2), qty(1), dmg(1), zero(8), cabSlot(1), socketId(2), zero(8), forge(1), bombId(1), sewId(2), zero(4), flag(1)`；注意與 `62, 7` 之 `31B` 格式不同，`cabSlot` 位於 `+12` 而非 `+0`）。
  - `62, 12`（`RE_0075e440`）：`62, 12, itemId(2), qty(1)` 依物品 ID 扣除儲藏室物品。
  - `62, 13`（`RE_0075e468`）：`62, 13, cabSlot(1), qty(1)` 依格位扣除儲藏室物品。
  - `62, 50 (0x32)`（`0x007d4cf9`）：開啟儲藏室視窗 `[0x008b50a4]->Show()`（`C→S 62, 12` 對 `39030` 緊接 `62, 7` 後發送）。
- **C↔S `62, 41 (0x29)` / `62, 42 (0x2A)`（小櫥櫃 `39018` 5 格／大櫥櫃 `39019` 10 格，`[0x008b505c]`，`FUN_007e68f0`）**：
  - C→S `62, 41`（`FUN_005bea14`）：`furnSlot(2 LE), invSlot(1), subSlot(1)` — 整疊存入櫥櫃。
  - S→C `62, 41`（`RECV_AC62_007d1a50` case `0x29`）：`furnSlot(2 LE), subSlot(1), globalIdx(1, 1..50), rawItem(50B)`（`+1:itemId(2), +3:qty, +4:dmg, +26:socket(2), +36:forge, +37:bomb, +38:sew(2)`），同步寫入 `Tent+0xc60+globalIdx*0x35` 與 `Furn+0x106+subSlot`；進帳篷時由 `Tent.SendCabinetContents` 補送所有已存格位。
  - C→S `62, 42`（`RE_005be700`）：`furnSlot(2 LE), subSlot(1)` — 自櫥櫃取出至背包。
  - S→C `62, 42`（`RECV_AC62_007d1a50` case `0x2A`）：`"bbWbb", 62, 42, furnSlot, subSlot, globalIdx` — 清除櫥櫃格位並同步 UI。
- **C→S `62, 52 (0x34)` ↔ S→C `62, 57 (0x39)`（5 種專用置物櫃，`[0x008b5398]` / `[0x008b4ab0]`，`RE_005ce644` / `RE_005dbef4`）**：
  - 對應類型：`sub2=1/2` 藥水收納櫃 `39157`（10 格，`Player+0x2f54`）、`sub2=3/4` 材料櫃 `39132`（10 格，`Player+0x2f75`）、`sub2=5/6` 醫藥箱 `39188`（10 格，`Player+0x2f96`）、`sub2=7/8` 書櫃 `39054`（25 格，`Player+0x2fb7`）、`sub2=9/10` 第 5 類專用櫃（10 格，`Player+0x3005`）；以 `chartentstorage` 虛擬 `furnSlot = 201..205` 持久化。
  - C→S 存入（`sub2 = 1, 3, 5, 7, 9`）：`62, 52, sub2(1), furnSlot(1), cabSlot(1), invSlot(1)` → S→C `"bbbbWb", 62, 57, sub2, cabSlot, itemId(2 LE), qty(1)`。
  - C→S 取出（`sub2 = 2, 4, 6, 8, 10`）：`62, 52, sub2(1), furnSlot(1), cabSlot(1)` → S→C `"bbbb", 62, 57, sub2, cabSlot`。
  - 進帳篷時由 `Tent.SendCabinetContents` 僅對屋主補送所有非空專用櫃格位（`S→C 62, 57`），避免覆寫訪客本機陣列。
- **C↔S `62, 43 (0x2B)` / `62, 44 (0x2C)`（小屋寵物放置家具 12 種，`FUN_007e680c` / `RECV_AC62_007d1a50` case `0x2B`/`0x2C`）**：
  - 支援家具與容量：1 格（`39009`, `39271`, `39315`, `39351`）、2 格（`39012`, `39255`）、4 格（`39124`, `39279`, `39467`, `39498`, `39601`, `39749`）；全帳篷共用全域槽位上限 `globalIdx = 1..6`，持久化於 `charstate` 鍵 `"tent_pets"`；家具內仍有夥伴時 `AC 62, 2` 禁止收納。
  - C→S 存入 `62, 43`：`furnSlot(2 LE), petSlot(1, 1..4)`（自動收回出戰／下馬）→ S→C `62, 43, furnSlot(2 LE), subSlot(1), globalIdx(1..6), petRecord(329B = 0x149)`（`+0x00` NpcID、`+0x02` 11B Big5 ShortString 名稱、`+0x0d/+0x0f` HP/SP、`+0x11..+0x19` STR/CON/INT/AGI/WIS、`+0x1b` Level、`+0x1c` TotalExp、`+0x20` SkillPoints、`+0x22` Amity、`+0x23` Reborn、`+0x29` 3×5B 技能、`+0x5a` 6×34B 裝備、`+0x126=1`、`+0x12a` Potential、`+0x12d` Job、`+0x12e` Element）。
  - C→S 取出 `62, 44`：`furnSlot(2 LE), subSlot(1)` → 須**先發送 `AC 15, 1`（`SendPetAdd`，讓客戶端 `RE_00815228` 設定 `pet+0xb0=1`、`+0x21bc` 與 `player+0x1efe++`）**，再發 S→C `"bbWbbb", 62, 44, furnSlot(2 LE), subSlot(1), globalIdx(1), dstPetSlot(1)`（`RECV 62, 44` 本身僅複製欄位不設 `+0xb0=1`），並補送 `SendPetAllStats`、`SendPetEquipList`、`SendPetSkills`；進帳篷時 `Tent.SendCabinetContents` 僅對屋主補送 `S→C 62, 43`。
- **C↔S `62, 47/48/49/51/55` ↔ S→C `62, 47/48/51/54/55`（車庫 `39069` 與展示平台 `39001`，`FUN_0052e1a4` / `FUN_0052e3c4` / `0x0052e500` / `0x005e7ec0`）**：
  - 開啟車庫 UI：C→S `62, 51, furnSlot(2 LE)` → S→C `"bbb", 62, 51, 2`（解鎖全部 4 格車位）。
  - 存入／取出載具：C→S `62, 47, furnSlot(2 LE), invSlot(1), subSlot(1)`（`subSlot=0` 自動尋格 `1..4`；透過 `ResolveVehicleId` 阻擋騎乘中載具，沿用 `chartentstorage` 持久化）→ S→C `62, 47, furnSlot(2 LE), subSlot(1), globalIdx(1..4), rawItem(50B)`；C→S `62, 48, furnSlot(2 LE), subSlot(1)` → S→C `"bbWbb", 62, 48, furnSlot, subSlot, globalIdx`（並自動清除連動之展示平台並廣播 `62, 55`）。
  - 開啟展示平台 UI：C→S `62, 55, displayFurnSlot(2 LE)` → 先確保車庫同步再回 S→C `"bbb", 62, 54, 1`。
  - 設定／清除展示載具：C→S `62, 49` 相容 6B（`displayFurnSlot(2 LE), garageSlot(4 LE)`）與 10B 取消展示（`garageSlot(2 LE), 0(4), 0(4)`），持久化於 `charstate` 鍵 `"tent_display"`，廣播至帳篷全員 S→C `"bbddWW", 62, 55, ownerCharId(4), garageSlot(4), displayFurnSlot(2), vehicleItemId(2)`；進帳篷時屋主補送 `62, 47`，全員（含訪客）補送 `62, 55`。
- **C→S `62, 61 (0x3D)` ↔ S→C `62, 59, 1 (0x3B)`（小屋點唱機 BGM，`0x006cc4df` / `RE_007d15b8`）**：
  - C→S `62, 61, trackIdx(4 LE), bgmName(ASCII bytes)`（驗證屋主身份、`bgmName` 長度 `1..64` 且僅含英數/`_`/`-`/`.`；`trackIdx == 0` 視為清除），持久化於 `charstate` 鍵 `"tent_bgm"`。
  - S→C（廣播至帳篷全員）：`62, 59, 1, trackIdx(4 LE), bgmName(ASCII bytes)`；進帳篷時 `Tent.SendMapInfo` 若有設定 BGM 則自動補送給屋主與訪客。
- **S→C `62, 4`（整批家具載入）**：`"bbD"`（`ownerCharId`）接 `N * 59B`（`slotIndex(2)` + `57B TentFurnitureRecord`：`itemId(2), X(4), Y(4), Z(4), rot(1), parentSlot(2), 30B zeros, floor(1), 9B zeros`；對應 `+0x0f` 為 `parentSlot`、`+0x13..+0x26` 為 10 個子工具槽位）；一樓小帳篷有效格座標為 `X ∈ [29..44], Y ∈ [38..50], Z=1, floor=0`（`FUN_007c02ec` / `FUN_007c0f7c` / `FUN_007c1110`）。
- **S→C `62, 1` / `62, 2` / `62, 3`**：單筆新增（`slotIndex(2)` + `57B`）／移除（`slotIndex(2)`）／移動（`slotIndex(2), X(4), Y(4), Z(4), rot(1)`）。
- **S→C `62, 5`**：掛載子工具至父家具 `childSlot(2), childItemId(2), parentSlot(2)`（`FUN_007bdbb4` + `FUN_007c0aa8` + `FUN_0060fb40`）。
- **C→S `62, 10` / `62, 11`（帳篷內從背包拖曳地磚／地板與壁紙套用，`FUN_007cb880` / `FUN_007e65bc` / `FUN_007e6690`）**：
  - `62, 10, bagSlot(1)`：驗證屋主與 `ItemID ∈ [39000..39999]` 地磚／地板（如 `39062`），消耗 1 個並呼叫 `tent.SetFloorColor(itemId)` 廣播 `S→C 62, 14, itemId(2 LE)`（`RE_007d7dfc`）。
  - `62, 11, bagSlot(1)`：驗證屋主與 `ItemID ∈ [39000..39999]` 壁紙（如 `39064`），消耗 1 個並呼叫 `tent.SetWallColor(itemId)` 廣播 `S→C 62, 15, itemId(2 LE)`（`RE_007d7e9c`）。
- **C→S `62, 14`（點擊電梯／樓梯／風景門，`FUN_007da694`）**：`62, 14, furnSlot(2 LE)` — 當參數為家具槽位 `1..130` 時，電梯 `39014`／樓梯 `39031/39482/39631/39762` 於已擴建狀態會呼叫 `Tent.SwitchFloor` 送出 `AC 12`（byte 12 = `tentFloor` 寫入 `Player+0x22a0`、bytes 13..16 = `(sizeLevel, floorIdx)` pairs）並重送 `SendMapInfo` 切換 1F↔2F；櫻花門／海灘門／甜蜜門僅作互動提示與 `AC 20, 8` 解鎖，**絕不覆寫 `FloorColor`**；僅 `>= 39000` 保留向下相容設定地板樣式。
- **C→S `62, 57 / 60 / 64 / 65 / 66`（小屋互動小物）**：`57` 鋼琴音符、`60` 提款機（`39114`）、`64` 新年爆竹（`39149`）、`65` 咕咕鐘（`39152`）、`66` 相框（`39153/39154`），皆安全消費並回送提示與 `AC 20, 8` 解鎖。
- **S→C `62, 14` / `62, 15`**：地板／牆壁樣式（`ushort`）。**順序鐵則**：`RECV AC 62, 4`（`FUN_007d7334`）會將客戶端 `FloorColor (+0x1a66)` 與 `WallColor (+0x1a68)` 清零，因此 `Tent.SendMapInfo` 必須在 `AC 62, 4` **之後**才送出 `62, 14` / `62, 15`。
- **S→C `65, 12`（帳篷空間擴充，`RE_007d924c` + `FUN_007c02ec`）**：`"bbbb", 65, 12, sizeLevel(1..3), floor(0|1)`（`sizeLevel=1` 初始小帳篷 `Y:38..50`、`2` 中型 `Y:32..50`、`3` 豪華擴充 `Y:27..50`；`floor=0` 一樓、`1` 二樓）；由 `34133`／`34148` 空間契約開啟，於 `SetEnlarged` 與 `SendMapInfo`（在 `BuildFurnitureListPacket()` 之前）同時送出 1F 與 2F 兩組封包。
- 註：`S→C 65, 7`（`0x007DA438`）為帳篷開放參觀／禁止進入狀態，並非家具列表。

### `AC = 24` 任務記事本同步（Client RECV `0x006dc8c7`）
- **S→C `24, 1` / `24, 2` / `24, 4`（進行中任務，`BitIndex == 0`）**：`"bbWb", 24, 1, markId, delta`（進度+）／`"bbWb", 24, 2, markId, delta`（進度-）／`"bbW", 24, 4, markId`（清除），寫入 `player+0x2393`（最多 200 筆，`3B/slot`: `markId(2), progress(1)`）。
- **S→C `24, 5`（已完成任務 bit，`BitIndex > 0`）**：`"bbWb", 24, 5, bitIndex, val(0|1)`（注意參數為 `Mark.dat` 之 `BitIndex`，非 `MarkID`），寫入 `player+0x25ef + byteIdx`（`byteIdx = (bitIndex + 7) / 8`, `bitMask = 1 << ((bitIndex - 1) % 8)`）。
- **S→C `24, 6`（登入批次進行中）**：`24, 6, N * (slot(1), markId(2), val(1))`（`slot = 1..200`）。
- **S→C `24, 7`（登入批次已完成 bit）**：`24, 7, N * (byteIdx(1), bitMaskByte(1))`（`byteIdx = 1..255`）。

### `AC = 64` 工作台製作（Client SEND `0x006cce7b` / RECV `0x006e140b` → `FUN_007d5c08`）
- **C→S `64, 1`**（`FUN_0052f28c` / `FUN_0060fb40`）：`furnSlot(2), recipeIdx(2)`（`Compound2.dat` 1-based record index）, `batchQty(1), waterSlot(1), waterQty(2), oilSlot(1), oilQty(2), invMatCount(1), [invSlot(1), qty(1)]..., tentFurnMatCount(1), [furnSlot(2)]..., unk(2), workerPetSlot(1), workerPetNpcId(4)`。
- **C→S `64, 2 / 3 / 4`**：恢復 / 暫停(`queueSlot(1)`) / 取消(`queueSlot(1)`) 製作。
- **S→C `64, 1`**：`64, 1, queueSlot(1), outputItemId(2), remainingMs(4), batchQty(1)`（寫入製造佇列）。
- **S→C `64, 2 / 3 / 4 / 5 / 11`**：`64, 2, queueSlot(1)` 開始製作、`64, 3, queueSlot(1)` 暫停、`64, 4, queueSlot(1)` 完成並提示製作完成、`64, 5, queueSlot(1)` 取消、`64, 11` 解鎖工作台操作（`Player+0x212d = 0`）。

### `AC = 11` 組隊進入／離開戰鬥與地圖 NPC PK（Client RECV `0x006d5a66` / SEND `0x006b7dfc`）
- **C→S `11, 2`**（`0x006b7fa7`）：`11, 2, kind(1), targetId(4 LE), clickId(2 LE)` — `kind=3` 為地圖點擊 NPC PK（允許於城鎮安全圖如 `12000` 克蘭村對非道具類 NPC 單挑，僅禁止帳篷 `MapType.Tent`/`63507` 與交易／戰鬥中；固定進入與該 1 隻目標 NPC 的戰鬥，不隨機複製多隻）。
- `S→C 11, 250` 必須為每位參戰者單獨組包並將**該收件者本人排在第一位**：Client `FUN_007853e0` 僅在 `slot[1]` 空閒時將本機玩家放入 `slot 1`（`fighter+0x48 == 1`），而 `FUN_0078fc30`（`RECV 11, 1`）僅在 `fighter+0x48 == 1 && fighter.CharID == selfCharID` 時才觸發 `FUN_00784310` 退出戰鬥場景。
- 戰鬥格子座標為嚴格 **1-based**（每側 8 格）：敵方 `X ∈ {1, 2}`、我方 `X ∈ {3, 4}`、`Y ∈ {1..4}`；`Y = 0` 不存在於客戶端座標表，會被畫在畫面左上角 `(0, 0)` 角色頭像後面（`BattleManager.EnemyGridSlots` / `QuestAllyCandidateTiles`）。
- `FinishBattle` 先對所有參戰者個別送完 `11, 1`（寵物與玩家）及 `11, 0` 後，再對同地圖非參戰者廣播 `11, 0`。

### `AC = 75` 點數商城（Client SEND `0x006ce8e2` / RECV `0x006e2215`）
- **S→C `75, 1`（商品目錄，`FUN_00631378`）**：`75, 1, count(2)` 接 `count * 10B`：`ItemID(2), Count(1), Cost(2), Discount(1), Tag(1), Category(1), Order(2)`（`Order` 須 `>= 1`）。
- **S→C `75, 3` / `75, 9`**：點數餘額 `75, sub, points(4), 0(4), 0(2), 0(1)`。
- **C→S `75, 1` / `75, 5`（購買）**：`rows(1)` 接 `rows * 6B`：`ItemID(2), Category(1), Qty(1), Order(2)`；S→C `75, 4` 回執 `ItemID(2), Category(1), Qty(1), Order(2), success(1)`。
- **C→S `75, 3`（商城強化／鍛造，`0x006ce989`）**：`75, 3, slot(1)` — 若無 `slot` 位元組則為查詢點數餘額；有 `slot` 時對 `+N` 商城裝備消耗 `30101 強化卷` 升級（`75, 6, 6` 成功 / `5` 缺強化卷 / `7` 失敗），對一般裝備扣 10 IM 進行鍛造（`75, 6, 1, slot, forge, bomb` 成功 / `2` 鍛造失敗 / `4` 點數不足）。
- **C→S `75, 4`（商城「遊戲屋」開啟小遊戲機台）**：`75, 4, machineType(1)`（`6..22`，例如 `21`=轉轉樂、`7`=夾娃娃機、`8`=彩鑽拉霸、`10`=爆擊彩鑽、`16`=翻翻樂、`19`=藥水拉霸、`20`=戳戳樂、`22`=轉蛋 2 代）— Server 關閉前一個 singleton（如有，發 `57, 2`）後發送 `S→C 57, 1, machineType, 10000, 1` 開啟對應機台視窗；若無 payload 則相容回送目錄與餘額。

### `AC = 57` & `AC = 71` 任務小遊戲與遊樂場機台（`eve.Emg` `dp=9`，`client_re/ac_handlers/AC71.txt` / `AC57_open_007b07b0.txt`）
- **任務小遊戲（`eve.Emg` `dp=9, d1=1..5`，全 1,107 張地圖共 44 處：`d1=1`×2、`d1=3`×24 含克蘭村打兔子 `12000 ev=41/42`、`d1=4`×16、`d1=5`×2 含克蘭村 `12000 ev=17`）**：
  - **開啟 S→C `AC 57, 1`**（`FUN_007b07b0`）：`d1=1` 送 `"bbbWbb", 57, 1, 1, d2, (byte)d3, (byte)d4`（`FUN_00585008` 讀取第 6 位元組 `param_4` 對應 `59000 + param_4`）；`d1=2..5` 送 `"bbbWb", 57, 1, type, d2, (byte)d3`（`type=3` 打兔子/地鼠 `[0x008b47cc]` `FUN_00589720`、`type=4` 射擊/閃避 `[0x008b46a0]` `FUN_0056d2f8`、`type=5` 平衡/獨木橋 `[0x008b4450]` `FUN_0052a33c`）。發送後 `QuestEventEngine` 須掛起 `EventSession`（`WaitingMiniGame = true`）等待結果，不可立即 `ClearSession`。
  - **回報結果 C→S `AC 57, 1, resultByte`**（`FUN_00585574` / `FUN_0058a338` / `FUN_0056d438` / `FUN_0052a4ac` / `FUN_0052b478` → `FUN_007b13bc` → `RE_006c835f`）：寫入 `[0x008b4650]+5 = resultByte`（`1` = 過關、`0` = 失敗／取消）並發送 `[57, 1, resultByte]`；伺服端先回 `S→C 57, 2` 關閉客戶端小遊戲單例，再交由 `QuestEventEngine.OnMiniGameResult(r, resultByte)` 續跑該事件的勝負分支（不可在續跑對話前偷送 `20, 8`）。
  - **`eve.Emg` 勝負分支條件**：同事件內具 `dp=9, d1=M`（`M ∈ 1..5`）時，`(w0 == M, w1 == 0, w2 == 0, w3 = op | (target << 8))` 為小遊戲結果條件（`M == 1` 須限縮於分支 `Head` 即 `Conditions[0]`，避免誤傷 `Conditions[1..]` 之背包空格檢查 `[1,0,0,5]`/`[1,0,0,2]`；`M ∈ 2..5` 可出現於 `Head` 或後續條件如 `60005 ev=37 SUB#16+17`、`11175 ev=3 SUB#13+15`）；一般點擊／未完成小遊戲前必須跳過這些結果分支，僅於 `OnMiniGameResult`（含其觸發之 `ChainBranch`）以 `CompareOp(result, op, target)`（`op == 0` 視為 `result == 0`）求值。
- **遊樂場機台（Map `11094` / 商城遊戲屋，`dp=9, d1=6..22`）**：Server 發 `S→C 57, 1, type(1), param(2), flag(1)`（`FUN_007b07b0`）；關閉時 Client 發 `C→S 57, 1, 0`（或 `57, 2`）→ Server 回 `S→C 57, 2` 與 `S→C 20, 8`。
- **通用防呆與餘額同步**：發放任何獎品前均驗證 `ItemDatLoader.Get(itemId)`（不存在則安全回退至 `32162` 披薩），並先檢查 `CanAddBatch` 滿包防呆、戰鬥中／交易中攔截；`payMode=0` 正規化為 `1`，`payMode=1` 扣點後同步發送 `AC 75, 3` 與 `AC 75, 9`，`payMode=2` 支援扣 `34007 遊樂代幣`／`34008 歡樂代幣`／`34157 遊樂場代幣` 並同步發送 `AC 23, 9`。
- **`AC 71` 完整跳表對照（RECV `0x006e1af2` / SEND `0x006cdc4d`，`idx = sub - 6` 即 `-0x6` 偏移，對應 `sub = 6..22`；無 `sub = 0..5`）**：

| `sub` | `idx` | `AC57` 視窗指標 / 機台 | Client RECV (`S→C`) | Client SEND (`C→S`) | Wire Format 與伺服端狀態 |
| :-: | :-: | :--- | :---: | :---: | :--- |
| **`6`** | `[0]` | `[0x008b4be0]` 轉蛋機 1 代（`Gacha1`） | `0x006e1b36` (`sub2=1,2`) | `0x006cdc91` | C→S `71, 6, payMode(1)`；S→C 成功 `71, 6, 1, prizeIdx(1..10), 0`（`RE_00563a24`，`byte[3]`→`form+0x43`）、失敗 `71, 6, 2`；獎池 `0x8a0c54`（`1..10`）✅ |
| **`7`** | `[1]` | `[0x008b53c4]` 夾娃娃機（`Claw`） | `0x006e1c02` (`sub2=1,2,3`) | `0x006cdddb` | C→S `71, 7, payMode(1)...`；S→C 成功 `71, 7, 1` + 得獎 `71, 7, 3, itemId(uint32 LE), qty(1)`（`RE_005330d0`）、失敗 `71, 7, 2` ✅ |
| **`8`** | `[2]` | `[0x008b4b18]` 彩鑽拉霸機 1（`Slot1`） | `0x006e1c63` (`sub2=1,2`) | `0x006cdf7e` | C→S `71, 8, payMode(1)`；S→C 成功 `71, 8, 1, prizeIdx(0..10), reel1..3(1..8), 0`（`RE_00567760`，`byte[6]`→`form+0x84`）、失敗 `71, 8, 2`；獎池 `0x8a0cac`（`0..10`）✅ |
| **`9`** | `[3]` | `[0x008b4504]` 拳擊機（`Boxing`） | `0x006e1def` (`sub2=1,2,3,4`) | `0x006cdeae` | C→S `71, 9, payMode(1)...`；S→C 成功 `71, 9, 1` + 得獎 `71, 9, 4, itemId(uint32 LE), qty(1)`（`0x006e1e54 -> 0x005349f0`）、失敗 `71, 9, 2` ✅ |
| **`10`** | `[4]` | `[0x008b4768]` 彩鑽拉霸機 2 (`RE_005689fc`) | `0x006e1ce7` (`sub2=1,2`) | `0x006ce061` | C→S `71, 10, payMode(1)`；S→C 成功 `71, 10, 1, prizeIdx(0..10), reel1..3(1..8), 0`、失敗 `71, 10, 2`；原廠獎池 `0x008a0d04`。注意：具結果分支之 `eve.Emg` 任務 `dp=9, d1=10`（`12450`/`12647`/`60011`）須導向 `case 13` (`TLuckey`) |
| **`11`** | `[5]` | `[0x008b4e7c]` 遊戲機 d（Map `11094` `d1=11`，`FUN_00537c40`） | `0x006e1e68` (`sub2=0..5`) | `0x006ce1ec` | C→S `71, 11`（2B）；S→C `sub2=2` 呼叫 `0x00539c3c` 失敗解鎖、`sub2=5` 顯示滿包提示 `0x6e6800`、`sub2=3/4` 呼叫 vtable `+0x24/+0x28` |
| **`12`** | `[6]` | `[0x008b4900]` 遊戲機 c（Map `11094` `d1=12`，`FUN_00537c40`） | `0x006e1f17` (`sub2=0..5`) | `0x006ce256` | C→S `71, 12, param(1)`；S→C 同 `sub=11`（`sub2=2` 解鎖、`sub2=5` 滿包提示、`sub2=3/4` vtable） |
| **`13`** | `[7]` | `[0x008b4af0]` `TLuckey`（接金幣，非 AC71 小遊戲，`FUN_0055aa60`） | `0x006e3362` (預設忽略) | `0x006d15cd` (預設忽略) | Client 未走 AC71；伺服端記錄 hex 並以 `20, 8` 解鎖。注意：`eve.Emg` 之 `dp=9, d1=13`（7 處密碼鎖寶箱如 `11186 ev=2`）在此客戶端應導向 `case 15` (`TSport_MemoryGame`) |
| **`14`** | `[8]` | `[0x008b52fc]` 同系列遊戲機 (`FUN_00537c40`) | `0x006e1fc6` (`sub2=0..5`) | `0x006ce2fe` | C→S `71, 14, param(1)`；S→C 同 `sub=11`（`sub2=2` 解鎖、`sub2=5` 滿包提示、`sub2=3/4` vtable）。注意：具結果分支之 `eve.Emg` 任務 `dp=9, d1=14`（`12120 ev=7` 抵禦蠻族入侵）須導向 `case 2` (`TSport_scotd`) |
| **`15`** | `[9]` | `[0x008b5534]` `TSport_MemoryGame`（數字記憶／密碼鎖，對應 `eve.Emg` `dp=9, d1=13`；`Map 11094` `d1=15` 須導向 `10`） | `0x006e3362` (預設忽略) | `0x006d15cd` (預設忽略) | 過關／失敗由 `FUN_0053babc` / `FUN_0053c78c` → `FUN_007b13bc` 回送 `C→S AC 57, 1, resultByte`；伺服端保留 `session.MiniGameType = 13` 續跑 `eve.Emg` 勝負分支 |
| **`16`** | `[10]` | `[0x008b4f9c]` **翻翻樂**（`FUN_00558660`，Map `11094` `click=9 ev=30` 舊 `eve.Emg` 為 `d1=12` 須導向 `16`） | `0x006e2075` (`sub2=1..4`) + `AC 57 sub=9` (`FUN_00559314`) | `0x006ce3a6` + `AC 57 sub=9` (`0x006c8862`) | 投幣 C→S `71, 16, payMode(1)` → S→C 失敗 `71, 16, 2`（`RE_00559ff4`）或成功開局 `57, 9, 6`；翻牌 C→S `57, 9, 3, cardIdx(1..8)` → S→C `57, 9, 3, cardIdx, iconId, flipCount(1..4)`；第 4 張結束送全盤 `57, 9, 4, icon1..icon8` + 得獎 `71, 16, 4, itemId(uint32 LE), qty(1)`（`RE_00559de4`）；C→S `57, 9, 1/2/4` 支援開始/重置/全開 ✅ |
| **`17`** | `[11]` | `[0x008b4ddc]` 非 AC71 小遊戲 (`FUN_00550e8c`) | `0x006e3362` (預設忽略) | `0x006d15cd` (預設忽略) | Client 未走 AC71；伺服端記錄 hex 並以 `20, 8` 解鎖 |
| **`18`** | `[12]` | `[0x008b53ec]` 非 AC71 小遊戲 (`FUN_005544f4`) | `0x006e3362` (預設忽略) | `0x006d15cd` (預設忽略) | Client 未走 AC71；伺服端記錄 hex 並以 `20, 8` 解鎖 |
| **`19`** | `[13]` | `[0x008b5410]` 拉霸機 19 (`RE_0056ab44`) | `0x006e1d6b` (`sub2=1,2`) | `0x006ce109` | C→S `71, 19, param(1), payMode(1)`；S→C 成功 `71, 19, 1, prizeIdx(0..10), reel1..3(1..8), 0`、失敗 `71, 19, 2`；原廠獎池 `0x008a0cd8`（`0=30063, 1=62011, 2=62010, 3=62007, 4=62006, 5=62005, 6=62004, 7=62003, 8=62002, 9=62001, 10=62000`） |
| **`20`** | `[14]` | `[0x008b4434]` **戳戳樂**（`FUN_00556fdc`） | `0x006e20ee` (`sub2=1..4`) | `0x006ce44b` | C→S `71, 20, payMode(1)` → S→C 失敗 `71, 20, 2`（`RE_00557778`），成功發獎 `71, 20, 3, itemId(uint32 LE), qty(1)`（`RE_00557840` 標記格位已戳開並顯示道具名稱與數量）✅ |
| **`21`** | `[15]` | `[0x008b4cf8]` 20 格大轉盤 (`RE_0053e304` / `RE_0053e52c`) | `0x006e2167` (`sub2=2,3`) | `0x006ce51b` | C→S `71, 21, payMode(1)`；S→C 失敗 `71, 21, 2`（`RE_0053e52c`）、成功 `71, 21, 3, prizeIdx(1..20), qty(1)`（`RE_0053e304`） |
| **`22`** | `[16]` | `[0x008b4be0]` 轉蛋機 2 代（`Gacha2`） | `0x006e1b9c` (`sub2=1,2`) | `0x006cdd36` | C→S `71, 22, payMode(1)`；S→C 成功 `71, 22, 1, prizeIdx(1..10), 0`（`RE_00563a24`，`byte[3]`→`form+0x43`）、失敗 `71, 22, 2`；獎池 `0x8a0c80`（`1..10`）✅ |
> **商城遊戲屋 `payMode=0` 備註**：從商城遊戲屋（`AC 75, 4`）直接開啟機台會跳過實體遊樂場的付費視窗 `[0x008b447c]`，導致 client 送出 `payMode=0`（如 `71, 10, 0`）；`AC71.cs` 須將 `payMode=0` 正規化為 `payMode=1`（扣點數）。

### `AC = 23` Type-40 兌換卡自選介面（`sub=133` ↔ `sub=108`，如 `51142 琉璃石兌換卡`）
- **雙擊卡片開窗（C→S `23, 133, 1, bagSlot(1), cardItemId(2 LE), cachedVer(1)`，`FUN_005e1f8c`）**：
  - S→C `23, 108, 2, cardCount(2)=1, cardItemId(2), version(1)=1, choiceCount(1), [rewardItemId(2), rewardQty(1)]*N`（`FUN_005e2894` 寫入 `Data\Gec.Dat` 選單）
  - S→C `23, 108, 4, bagSlot(1)`（開啟官方自選視窗）

### `AC = 23` 潛能介面還原確認（`sub=130 (0x82)`，`aLogin.exe 0x005da660 / 0x005daa93`）
- **寵物潛能還原確認（C→S `23, 130, bagSlot(1), target(1)`）**：
  - 客戶端潛能介面點選 `34351 潛能還原丸` 並按確定後送出 `AC 23, 130`（非激發丸用的 `sub=126`）；`AC23.cs` 與 `case 126:` 共用 `RecvUsePotentialPill`。
  - 主角可直接在背包雙擊 `34351`（走 `AC 23, 15, slot, 1, 0`）還原潛能，S→C `AC 23, 213 (1, target, newPotential)`（`FUN_005d8c04`）原生支援 `target=0`（主角）與 `1..4`（夥伴）。
- **確認兌換（C→S `23, 133, 2, bagSlot(1), useQty(1), choiceIdx(1), rewardItemId(2 LE)`，`0x005e26e1`）**：
  - 扣 `useQty` 張兌換卡、發放 `rewardItemId × (rewardQty × useQty)`，回送 S→C `23, 108, 3, cardItemId(2), useQty(1), rewardItemId(2), rewardQtyPerCard(1)`（顯示兌換完成訊息）。

### `AC = 89` & `AC = 92` 登入固定封包（`client_re/ac_handlers/AC89.txt` / `AC92.txt`）
- **`AC = 89`（`0x59`，SEND `0x006d069c` / RECV `0x006e305b`）**：
  - **C→S**：分派 `sub = 0`（`0x006d06ae`，登入固定送 `59 00 5f 00 00 00`，即 `89, 0, uint32(95)`）與 `sub = 1`（`0x006d074a`）。
  - **S→C**：僅處理 `89, 1, 1, value(4)`（`byte[0]==1 && byte[1]==1` 接 4B `FUN_00504b78`），將 `Player.Name + const(0x6e6adc) + IntToStr(value)` 寫入聊天視窗（`FUN_00876fc0`）並顯示頭頂氣泡（`FUN_00816364`，`0x6e6af4`），無任何解鎖旗標；單機伺服端安全消費不回送，避免登入誤彈訊息。
- **`AC = 92`（`0x5c`，SEND `0x006d095e` / RECV `0x006e3167`）**：
  - **C→S**：不判 `sub`，直接將 `Player+0x2164 != 0` 透過 `FUN_00504934` 編成 1B 布林值，固定送出 2B `[92, flag(0|1)]`（登入為 `5c 01`），未設定等待鎖。
  - **S→C**：直接呼叫 `[0x008b45bc]->FUN_008406e4(payload)`（尚未反編譯匯出），單機伺服端安全消費 `flag ∈ {0, 1}` 且不回送未驗證封包。

### `AC = 29` 錢莊／金幣銀行與倉庫開窗（Client SEND `0x006c45e6` / RECV `0x006dd99b`，`client_re/ac_handlers/AC29*.txt`）
| 方向 | Sub | Client 位址 / 函式 | Wire Format | 行為與驗證狀態 |
| :-: | :-: | :--- | :--- | :--- |
| C→S | `1` / `2` | `0x006c4601` | `29, 1|2, amount(4)` | 自 `[0x008b5104]+0x110` 打包 4B `amount`；`sub=1` 存款、`sub=2` 提款（已實作） |
| C→S | `3` / `4` | `0x006c469d` | `29, 3|4, val(4)` | 自 `[0x008b4ba8]+0x100` 打包 4B 數值（獨立 UI 物件待進一步反編譯；現安全回送 `29, 4` 餘額同步＋`29, 7/8` 解鎖） |
| C→S | `5` | `0x006c4739` | `29, 5, str...` | 自 `[0x008b471c]+0xfc` 附加字串（獨立 UI 物件待進一步反編譯；現安全回送 `29, 4` 餘額同步＋`29, 7/8` 解鎖） |
| S→C | `1` | `0x006dd9d6` → `RE_00822e9c` | `"bbD", 29, 1, amount` | **存款回執**：若 `amount <= 9999999 - Player+0x3aa4`，將 `Player+0x3aa4 += amount` 並呼叫 `FUN_0069b308([0x008b5104])` 刷新 UI（`AC29.SendBankDepositAck`） |
| S→C | `2` | `0x006dda6f` → `RE_00822ec8` | `"bbD", 29, 2, amount` | **提款回執**：若 `amount <= Player+0x3aa4`，將 `Player+0x3aa4 -= amount` 並呼叫 `FUN_0069b308([0x008b5104])` 刷新 UI（`AC29.SendBankWithdrawAck`） |
| S→C | `3` | `0x006ddb08` | `"bb", 29, 3` | 顯示 2000ms 系統提示 `0x6e5ad0` |
| S→C | `4` | `0x006ddb37` → `RE_00823100` | `"bbD", 29, 4, bankGold` | **餘額同步**：直接寫入 `Player+0x3aa4 = bankGold` 並呼叫 `FUN_0069b308([0x008b5104])` 刷新 UI（`AC29.SendBankBalance`） |
| S→C | `5` | `0x006ddb4b` | `"bb", 29, 5` | 呼叫 `[0x008b5104]->vtable+0x20` — **開啟錢莊／金幣銀行視窗**（已實作 `AC29.SendBankOpen`，由 `AC20.OpenShop d1=6` 接線） |
| S→C | `6` | `0x006ddb5c` | `"bb", 29, 6` | 呼叫 `[0x008b4e98]->vtable+0x20` — **開啟道具倉庫視窗**（已由 `AC30.SendStorageOpen` 使用） |
| S→C | `7` / `8` | `0x006ddb6d` / `0x006ddb80` | `"bb", 29, 7` / `"bb", 29, 8` | 清除 `[0x008b5104]+0x11c = 0` / `+0x11d = 0` 解鎖錢莊 UI 等待旗標（`AC29.SendBankUnlock`） |

### `AC = 31` 寵物倉庫／寵物寄放（10 格 `1..10`，Client SEND `0x006c4ba1` / RECV `0x006ddd11`，`client_re/ac_handlers/AC31.txt`）
| 方向 | Sub | Client 位址 / 函式 | Wire Format | 行為與驗證狀態 |
| :-: | :-: | :--- | :--- | :--- |
| S→C | `1` | `0x006ddd68` → `FUN_0085695c` | `31, 1, code(0\|1\|2)` | 重設 `[0x008b5634]+0x130` 並依 `code` 轉向提示分支（`0x006ddd91/ad/d5`） |
| S→C | `2` | `0x006dddff` | `"bbD", 31, 2, val` | 寫入 `[0x008b45cc]+0x148 = val` |
| S→C | `3` | `0x006ddf7e` → `FUN_007a75c8` | `"bbbb", 31, 3, storageSlot, petSlot` | 將隨身寵物 `petSlot (1..4)` 複製至 `Player+0x2a28 + storageSlot*0x4f`（`1..10`）並刷新 `[0x008b4584]` UI（`AC31.SendPetDepositAck`） |
| S→C | `4` | `0x006ddf9b` → `FUN_007a7c54` | `"bbb", 31, 4, storageSlot` | 清空寵物倉庫格 `storageSlot`（`NpcID = 0`）並刷新 UI（`AC31.SendPetClearSlot`） |
| S→C | `5` | `0x006ddfb2` → `FUN_007a78dc` | `"bbbb", 31, 5, storageSlot, petSlot` | 將寵物倉庫 `storageSlot` 複製至隨身寵物 `petSlot (1..4)`、重載外觀並刷新 UI（`AC31.SendPetWithdrawAck`）；**注意 `FUN_007a78dc` 不會設定 `pet+0xb0=1`、`+0x21bc` 或遞增 `player+0x1efe`（PetCount），領回前必須先發送 `S→C 15, 1`（`SendPetAdd`）建立存活旗標，否則客戶端 `FUN_00815e54` 視為空位導致領出後寵物消失**；領回與交換（`31, 15`）後並須補送 `SendPetAllStats` + `SendPetEquipList` + `SendPetSkills`（最後由 `31, 8/9/12` 清除 `[0x008b54a8]+4` 鎖並刷新 UI） |
| S→C | `6` | `0x006ddfcf` → `FUN_007a7cbc` | `31, 6, [entry...]` | 整批載入寵物倉庫列表：每筆 `slot(1), npcId(2), u32(+0x2a46), u8(+0x2a45), u32(+0x2a35), 6*u16, 3*u8, u16, nameLen(1)+name, 3*5B skills, 6*u16 equips, 3*u8, u16` |
| S→C | `7` | `0x006ddfe3` | `"bb", 31, 7` | 呼叫 `[0x008b4584]->vtable+0x20` — **開啟寵物倉庫／寄放視窗**（`AC31.SendPetStorageOpen`，由 `AC20.OpenShop d1=5` 接線） |
| S→C | `8` / `9` | `0x006ddff4` / `0x006de012` | `"bb", 31, 8` / `"bb", 31, 9` | 清除 `[0x008b5220]+0x129/0x12a = 0` 與 `[0x008b54a8]+0x4 = 0` UI 鎖（`AC31.SendPetStorageUnlock`） |
| S→C | `10` | `0x006de025` | `"bb", 31, 10` | 開啟附屬密碼／鎖定輸入對話框（`[0x008b5634]+0x144/+0x145=1`） |
| S→C | `11` | `0x006de05c` → `FUN_007a81f4` | `"bbbb", 31, 11, storageSlot, petSlot` | 自 `[0x008b54a8] + storageSlot*0x4f + 5` 寫入隨身寵物 `petSlot` 並刷新 UI |
| S→C | `12` | `0x006de08c` → `FUN_00614204` | `"bb", 31, 12` | 清除 `[0x008b54a8]+0x4 = 0`、`[0x008b4584]+0x174 = 0` 並呼叫 `FUN_00614204` 刷新寵物倉庫列表 |
| S→C | `13` / `14` | `0x006de0b6` / `0x006de0d8` | `"bb", 31, 13` / `"bb", 31, 14` | 顯示 2000ms 系統提示 `0x6e5bbc` / `0x6e5be8` |
| S→C | `15` | `0x006de0fa` → `FUN_007a83ac` | `"bbbb", 31, 15, petSlot, storageSlot` | 交換隨身寵物 `petSlot (1..4)` 與倉庫 `storageSlot (1..10)`（注意參數順序與 `sub 3/5` 相反，`AC31.SendPetSwapAck`） |
| C→S | `1..4` | `0x006c4ba1` (`AC31_send_006c4bc1.txt`：`1`=`0x006c4bc1`、`2`=`0x006c4c2b`、`3`=`0x006c4cd3`、`4`=`0x006c4d7b`) | `1`: `31, 1, petSlot, storSlot`（寄放）；`2`: `31, 2, storSlot, petSlot`（領回）；`3`: `31, 3, petSlot, storSlot`（交換）；`4`: `31, 4, storSlot`（清空／刪除） | **已完整實作**並持久化至 `charpetstorage`（含 `equips`／`skills`／`potential`／`reborn`／`job`），戰鬥／交易中安全解鎖 `31, 8/9/12` ✅ |

### `AC = 44` 夥伴／寵物轉生（`OpenShop d1 = 27`，Client SEND `0x006c72e7` / RECV `0x006e0625`，`client_re/ac_handlers/AC44.txt`）
| 方向 | Sub | Client 位址 / 函式 | Wire Format | 行為與驗證狀態 |
| :-: | :-: | :--- | :--- | :--- |
| S→C | `2` | `0x006e07ec` | `"bb", 44, 2` | 呼叫 `[0x008b54fc]->vtable+0x20` — **開啟夥伴／寵物轉生視窗**（對應 `12766 ev=1 sub=3` `OpenShop d1 = 27`） |
| C→S | `1` | `0x006c72e7` | `"bbb", 44, 1, petSlot(1)` | 讀取 `[0x008b54fc]+0x159`（選擇之寵物槽位 `1..4`）送出夥伴轉生請求 |
| S→C | `1` | `0x006e063b` | `"bbb", 44, 1, resultCode(1)` | 顯示 2000ms 系統提示：`0`=轉生成功、`1`=沒有所需的轉生信物、`2`=玩家身上沒有可以轉生的寵物、`3`=欲轉生的寵物等級小於30級、`4`=玩家不可重複擁有轉生後的寵物在客棧、`5`=玩家不可重複擁有轉生後的寵物在身上、`6`=所選的為不可成長的寵物、`7`=欲轉生的寵物友好度小於60、`8`=欲轉生的寵物裝備欄沒有清空、`255(0xFF)`=例外錯誤 |

### `AC = 79` 人物轉職／入職與轉職魔鏡（`OpenShop d1 = 10`，Client SEND `0x006cedef` / RECV `0x006e23cd`，`client_re/ac_handlers/AC79.txt`）
| 方向 | Sub | Client 位址 / 函式 | Wire Format | 行為與驗證狀態 |
| :-: | :-: | :--- | :--- | :--- |
| S→C | `1` | `0x006e23df` → `FUN_00835c94` | `"bb", 79, 1` | 依本機玩家 `STR(stat 28)` vs `INT(stat 27)` 開啟轉職視窗：`STR > INT` 開 `[0x008b4a8c]` 物理系（mode=1：殺手/武士/騎士）、`INT > STR` 開 `[0x008b4a8c]` 法術系（mode=2：智者/牧師/先知）、`STR == INT` 開 `[0x008b4884]` 自選物法（對應 `12625 ev=3/4` `OpenShop d1 = 10`） |
| S→C | `2` | `0x006e23f2` → `FUN_0059ec40` | `"bbb", 79, 2, code(1)` | `code == 1` 時顯示 3000ms 提示 `"物品欄不足無法完成加入職業"`（`0x0059ecb0`） |
| C→S | `1` | `0x006cee03` | `"bbb", 79, 1, jobId(1)` | 讀取 `[0x008b4a8c]+0x190`（`RebornJob`：`1=Killer, 2=Warrior, 3=Knight, 4=Wit, 5=Priest, 6=Seer`）送出初次轉職／入職請求 |
| C→S | `2` | `0x006ceeab` | `"bbbbb", 79, 2, jobId(1), mirrorSlot(1), extra(1)` | 讀取 `+0x190` / `+0x1a1` / `+0x1a0`，使用背包中「轉職魔鏡」切換已轉生職業 |

### `AC = 71` 剩餘 3 台小瑪莉機台逆向規格（`sub = 11 / 12 / 14`，Client RECV `0x006e1e68` / `0x006e1f17` / `0x006e1fc6`）
- **客戶端類別與獎池表**（各為 11 筆 `uint32`：`[0]` 安慰獎、`[1..10]` 主獎，全數經 `Item.dat` 驗證）：
  - **`sub = 11`（`TSportMario`，單例 `0x008b4e7c`，表位址 `0x008a0d04`）**：`[0]=32095 河豚火鍋`；`[1..10]=34123(8倍), 34116(6倍), 34115(5.5倍), 34114(5倍), 34112(4倍), 34111(3.5倍), 34110(3倍), 34109(2.5倍), 34108(2倍), 34107(1.5倍經驗藥水)`。
  - **`sub = 12`（`TSportMarioSec`，單例 `0x008b4900`，表位址 `0x008a0cac`）**：`[0]=30063 彩票`；`[1..10]=61044 擎光, 61039 冥王, 61037 海藍, 61035 草綠, 61033 金色, 61032 珍珠, 61031 紫靈, 61030 發光, 61028 紫, 61026 紅彩鑽`。
  - **`sub = 14`（`TSportMarioThird`，單例 `0x008b52fc`，表位址 `0x008a0d30`）**：`[0]=30063 彩票`；`[1..10]=62009 26%爆擊鑽, 34152 拆卸鉗子, 21159 黃金戰甲, 24125 金質翼靴, 23132 金質魔手甲, 34020 神秘套裝盒, 34015 琉璃石袋, 34016 百科叢書, 32162 披薩, 33019 痊癒藥水`。
- **滾輪對照表 `FUN_0053aa6c`**（參數 `reelIdx` 為 `1..8`，分三軸查 `0x008a4c1d` / `0x008a4c26` / `0x008a4c2f`）：
  - Reel 1：`[1..8] = {4, 8, 10, 14, 2, 12, 0, 6}`；Reel 2：`[1..8] = {0, 14, 12, 8, 10, 6, 4, 2}`；Reel 3：`[1..8] = {10, 8, 6, 4, 0, 2, 14, 12}`。
- **Wire Format**：
  - C→S：`71, sub(11|12|14), payMode(1)`（`0/1`=點數、`2`=代幣）。
  - S→C `sub2 = 1`：`"bbb", 71, sub, 1`（開始確認）。
  - S→C `sub2 = 2`：`"bbb", 71, sub, 2`（失敗解鎖並顯示 `0x00539cb8`「點數不足，請補充！」）。
  - S→C `sub2 = 3`（`vtable+0x24` `RE_0053a440`/`0x0053a60c`/`0x0053a790`）：`"bbbbbbbb", 71, sub, 3, prizeIdx(0..10), reel1(1..8), reel2(1..8), reel3(1..8), qty(1)`（一般開獎）。
  - S→C `sub2 = 4`（`vtable+0x28` `RE_00539ccc`/`0x00539f48`/`0x0053a1c4`）：`"bbbbbbbbb", 71, sub, 4, prizeIdx(0..10), reel1(1..8), reel2(1..8), reel3(1..8), jackpotFlag(0|1), qty(1)`（大獎／賓果開獎）。
  - S→C `sub2 = 5`：`"bbb", 71, sub, 5`（顯示 `0x006e6800`「物品欄空間不足」）。

### `AC = 76` 帳篷智慧女僕／執事（Client SEND `0x006ceb51` / RECV `0x006e2338` → `RE_00693010`）
| 方向 | Sub | Client 位址 / 函式 | Wire Format | 行為 |
| :-: | :-: | :--- | :--- | :--- |
| C→S | `1` | `0x00692b00` → `0x006ceb51` | `76, 1, furnSlot(1)` | 物品銀行存取：伺服端呼叫 `AC30.SendStorageSnapshot` 後回覆 `S→C 76, 1` |
| C→S | `2` | `0x00692b00` → `0x006ceb51` | `76, 2, furnSlot(1)` | 寵物寄放領取：伺服端呼叫 `AC31.SendPetStorageSync` 後回覆 `S→C 76, 2` |
| C→S | `3` | `0x00693370` → `0x00693854` | `76, 3, furnSlot(1), menuIdx(1), bagSlot(1)` | 更換服裝：驗證背包服裝道具並扣除 1 個後更新家具 `ItemID`，回覆 `S→C 76, 3, furnSlot(1), newItemId(2 LE)` |
| C→S | `250` | `0x005ada9f` / `0x00613805` | `76, 250, furnSlot(1)` | 關閉物品／寵物倉庫後解鎖女僕對話鎖（`[0x008b530c]+0x138 = 0`） |
| S→C | `1` / `2` | `RE_00693010` | `"bb", 76, 1|2` | 開啟物品銀行（`[0x008b4e98]->vtable+0x20`）／寵物倉庫（`[0x008b4584]->vtable+0x20`） |
| S→C | `3` | `RE_00693010` | `"bbbW", 76, 3, furnSlot(1), newItemId(2 LE)` | 原地更新女僕／執事外觀、播 `Sound\Wav0152.wav` 並透過 `FUN_006920fc` 解鎖 |
| S→C | `250` | `RE_00693010` | `"bb", 76, 250` | 關閉對話並透過 `FUN_006920fc` 清除 `[0x008b530c]+0x130 / +0x138` 鎖 |

### `AC = 80` 便利商店點數貨架與等級升級服務（`OpenShop d1 = 13 / 21 / 23`，Client SEND `0x006cefcf` / RECV `0x006e2406`）
| 方向 | Sub | Client 位址 / 函式 | Wire Format | 行為與驗證狀態 |
| :-: | :-: | :--- | :--- | :--- |
| S→C | `1` | `0x006e2441` → `RE_005a3ba4` | `80, 1, count(1), [itemId(2), price(4), param(1)]*count` | 開啟 `[0x008b48e8]->vtable+0x20` 點數商店視窗並載入每筆 7B 商品清單（對應 `map 10080 便利商店 ev=6 貨架2`：`d1=13` 的 `34023 禮品盒` 30、`34025 寵物蛋` 60、`34029 夢守丸` 10） |
| S→C | `2` | `0x006e2455` | `"bb", 80, 2` | 顯示 `0x006e6848`「擁有點數不足，無法交易」並清除鎖旗標 `+0x144 = 0` |
| S→C | `3` | `0x006e2485` → `RE_005a39b4` | `"bbWDb", 80, 3, itemId(2), price(4), qty(1)` | 播放 `wav0152.wav`，公告「購買 `<物品>` `<qty>個` 成功，扣除點數:`<price>`」並更新「剩餘點數」 |
| S→C | `4` | `0x006e2499` → `RE_005a38f8` | `"bbWDb", 80, 4, targetVal(2), cost(4), param(1)` | 寫入 `[0x008b48e8]+0x13d..0x144` 開啟人物／寵物升級服務確認（對應 `12062 ev=6` `d1=21` 人物 Lv10..99、`d1=23` 寵物 Lv10..49） |
| S→C | `5` | `0x006e24ad` → `RE_005a36ec` | `"bb", 80, 5` | 播放 `wav0152.wav` 並依 `+0x13f/+0x143` 顯示升級扣點完成通知 |
| S→C | `6` | `0x006e24be` → `RE_005a37fc` | `"bbD", 80, 6, cost(4)` | 設定 `+0x144 = 1` 並顯示「成功扣除點數:`<cost>`」 |
| S→C | `7` / `8` | `0x006e24d2` / `0x006e2502` | `"bb", 80, 7` / `"bb", 80, 8` | 顯示「擁有點數不足」／「伺服器忙碌中」並解鎖 `+0x144 = 0` |
| C→S | `1` / `2` / `3` | `0x006cefeb` / `0x006cf06e` / `0x006cf0d8` | `80, 1, [qty(1), itemIdx(1)]*N` (`0x005a3525`) / `80, 2` / `80, 3` | `sub=1` 購買便利商店貨架商品；`sub=2` 確認人物升級（須回 `20, 8` 解鎖對話狀態）；`sub=3` 確認寵物升級 |

### `AC = 86` 失物招領員（`OpenShop d1 = 24`，`12062 ev=7`，Client SEND `0x006d0499` / RECV `0x006e2c64`）
| 方向 | Sub | Client 位址 / 函式 | Wire Format | 行為與驗證狀態 |
| :-: | :-: | :--- | :--- | :--- |
| S→C | `1` | `0x006e2c79` | `86, 1, ...` | 轉交 `[0x008b4430]->vtable+0x94` 開啟失物清單視窗 |
| S→C | `2` | `0x006e2c90` → `FUN_005fa0a8` | `"bbW", 86, 2, itemId(2)` | 公告「提領失物 `<物品>` 成功，扣除點數: 20」 |
| S→C | `3` | `0x006e2ca4` → `RE_005fa1a0` | `"bbb", 86, 3, code(1)` | `code=1` 顯示 `0x005fa1f4`「身上空間不足，無法提領失物」；`code=2` 顯示 `0x005fa218`「目前沒有失蹤物品可領取」（單機無失物可直接回送 `86, 3, 2` + `20, 8`） |
| C→S | `1` / `2` | `0x006d04a9` / `0x006d0513` | `86, 1` / `86, 2, [this+0x9e20]` | 查詢／提領失物 |

### `AC = 88` 挖寶館／WAP 酷幣商城（Client SEND `0x006d0619` / RECV `0x006e2f43`）
- 確認為官方手機 WAP 酷幣活動商城（`0x005fe91c`「挖寶館商品清單更新」、`0x005ff41c`「目前無酷幣，功能無法開啟」、`0x006e6ab8`「無法獲得酷幣，詳見挖寶館手機WAP網頁」），非單機必要系統。

### `AC = 40` 快捷鍵列 F1～F8（Client SEND `0x006c6f52` / RECV `0x006e0494` → `RE_00673f5c`）
| 方向 | Sub | Client 位址 / 函式 | Wire Format | 行為 |
| :-: | :-: | :--- | :--- | :--- |
| C→S | `1` | `0x00674090` → `0x006c6f52` | `40, 1, kind(1), id(2 LE), page(1), slot(1)` | 拖曳道具（`kind=1`）或技能（`kind=2`）至快捷鍵 `(page, slot)` 時發送（`slot` 1..8，`page` 1-based）；`id == 0` 視為清除 |
| S→C | `1` | `0x006e0494` → `RE_00673f5c` | `40, 1, [kind(1), id(2 LE), page(1), slot(1)] * N` | Client 以 `(len - 1) / 5` 逐筆呼叫 `FUN_00674a34`（道具）或 `FUN_00674768`（技能）還原快捷欄；**必須在登入發送背包、裝備、技能與寵物之後再送**，否則 `FUN_00674768` 會因尚未載入技能而略過 |

### `AC = 104` 活動領獎／網頁儲值與 `AC = 183` 跨服搓合配對
- **`AC 104`**：`C→S 104, 1`（查詢活動領獎清單，2B）、`C→S 104, 2`（開啟儲值網頁，2B）；`S→C 104, 1, 1, flag(1), count(1), [itemId(2 LE), qty(1)]*N`（`RE_0054a3c8`）；`S→C 104, 2` 會直接 `ShellExecuteA("http://rhodestory.com/pay...")`。單機安全消費（不開外部網頁）。
- **`AC 183`**：`C→S 183, 1/2, charId(4 LE)`（報名／取消跨服搓合）、`7/8/9`（查詢／狀態）；`S→C 183, 29`（`0x1d`，`RE_00548048`）會顯示「伺服器忙碌中, 請稍候再試」並呼叫 `0x00547794/774/784` 清除客戶端配對鎖；對 `sub 7/8/9` 靜默消費、`sub 1/2/11/12/17` 回送 `183, 29` 解鎖即可。

---

## 3. Client 完整 AC 分派位址（未實作參考用）

> 僅列出 `aLogin.exe` 非預設落點之 AC（十進位 `AC: RECV / SEND`），要逆向新系統直接跳對應位址即可：

- `1`: `0x006d26c3` / `0x006b64a3` | `4`: `0x006d4472` / `-` | `16`: `0x006d7237` / `0x006b9f28` | `18`: `-` / `0x006bb7f5`
- `21`: `0x006d90d7` / `0x006bbd4c` | `24`: `0x006dc8c7` / `0x006c350e` | `26`: `0x006dd14e` / `0x006c40f7` | `28`: `-` / `0x006c43a5`
- `29`: `0x006dd99b` / `0x006c45e6` | `31`: `0x006ddd11` / `0x006c4ba1` | `33`: `0x006de1b0` / `0x006c519f` | `36`: `0x006df6e4` / `0x006c5d89`
- `37`: `0x006df840` / `0x006c5ed5` | `38`: `0x006df91b` / `-` | `39`: `0x006df93d` / `0x006c5f60` | `40`: `0x006e0494` / `0x006c6f52`
- `41`: `0x006e04b6` / `0x006c6fe0` | `43`: `0x006e04d8` / `0x006c7103` | `44`: `0x006e0625` / `0x006c72e7` | `45`: `0x006e07fd` / `0x006c739a`
- `51`: `0x006e0c13` / `0x006c80fd` | `52`: `0x006e0c4a` / `-` | `53`: `0x006e0c77` / `-` | `54`: `0x006e0e1b` / `0x006c8268`
- `55`: `0x006e0e2c` / `0x006c828d` | `56`: `0x006e0eb2` / `-` | `58`: `0x006e0fe9` / `0x006c93f8`
- `59`: `0x006e100b` / `0x006c9495` | `60`: `0x006e105c` / `0x006c952a` | `61`: `0x006e10c4` / `0x006c969a`
- `66`: `0x006e15c0` / `0x006cd674` | `67`: `0x006e16b2` / `0x006cd718` | `68`: `0x006e1851` / `0x006cd7a6` | `69`: `0x006e1941` / `0x006cdb2e`
- `70`: `0x006e1998` / `0x006cdbcb` | `72`: `0x006e21b0` / `0x006ce5c3` | `74`: `0x006e21c4` / `0x006ce724`
- `76`: `0x006e2338` / `0x006ceb51` | `77`: `0x006e234c` / `0x006cec12` | `78`: `0x006e239d` / `0x006cec87` | `79`: `0x006e23cd` / `0x006cedef`
- `80`: `0x006e2406` / `0x006cefcf` | `81`: `0x006e2532` / `0x006cf142` | `82`: `0x006e262e` / `0x006cf1b7` | `83`: `0x006e28eb` / `-`
- `84`: `0x006e2a3d` / `0x006cfc7e` | `85`: `0x006e2acd` / `0x006cfd6f` | `86`: `0x006e2c64` / `0x006d0499` | `87`: `0x006e2cb8` / `0x006d0596`
- `88`: `0x006e2f43` / `0x006d0619` | `89`: `0x006e305b` / `0x006d069c` | `90`: `0x006e313f` / `0x006d07cd` | `91`: `0x006e3153` / `0x006d088e`
- `92`: `0x006e3167` / `0x006d095e` | `104`: `0x006e317b` / `0x006d09b5` | `105`: `0x006e31b5` / `0x006d0a99` | `107`: `0x006e31ef` / `-`
- `183`: `0x006e3211` / `0x006d0b27` | `184`: `0x006e3225` / `0x006d0d48` | `186`: `0x006e3239` / `0x006d0df8` | `191`: `-` / `0x006d1175` | `199`: `0x006e324d` / `0x006d1209`
