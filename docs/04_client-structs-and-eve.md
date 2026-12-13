# 04. Client Structs & Data / `eve.Emg` 語義速查表

> 所有位址與偏移皆已於 `aLogin.exe`（Ghidra 專案 `D:\Game\WLO\ghidra_out\project\wlo`）實證確認。  
> 發現新偏移或新 `eve.Emg` 語義時，直接補進本表，避免重複反編譯。

---

## 1. `aLogin.exe` 核心全域指標與函式

| 符號 / 位址 | 用途 |
| :--- | :--- |
| `PTR_DAT_008b56a0` | 指向本地玩家物件 `Player*` |
| `PTR_DAT_008b5524` | 當前地圖 NPC/物件指標陣列 `Npc*[clickId]`（索引 `clickId * 4`） |
| `PTR_DAT_008b46d4` | `Npc.dat` 記憶體表基底（每筆 stride `0x8a` = 138 bytes） |
| `PTR_DAT_008b528c` | `Item.dat` 記憶體表基底（每筆 stride `0x1c3`） |
| `PTR_DAT_008b45bc` | 遊戲場景 / 滑鼠選取目標控制器（`+0x76` 點擊旗標、`+0x7b` 目標 clickId、`+0x7f` 類型 `3`=NPC、`+0x133d0` 場景移動/輸入解鎖旗標，由 `RECV AC 5, 4` @ `0x006d477d` 設為 `1`） |
| `PTR_DAT_008b531c` | 任務/事件狀態機控制器（`+0x70e8` 互動鎖、`+0x7108/+0x7109` 對話等待、`+0x7113..0x711c` 動作暫存） |
| `FUN_00871fa4` (`0x00871fa4`) | 依 `NpcID` 查詢 `Npc.dat` 索引 |
| `FUN_00872bcc` (`0x00872bcc`) | 判斷是否為伺服端控制雙態物件：**`Npc.Type == 6 || 9 || 10`** |
| `FUN_008027c4` (`0x008027c4`) | NPC 物件建構子（預設 `+0x11f = 0xff`、`+0x1eec = 1`、`+0x124 = 0xff`） |
| `FUN_00803cac` (`0x00803cac`) | 精靈動畫影格推進器：`+0x11f == 0xff` 時循環播放全部影格；否則鎖定在指定影格 `0`/`1` |
| `FUN_007fbc60` (`0x007fbc60`) | `RECV AC 22, 1`：設定 `npc+0x11f = state`，若 `0 -> 1` 且 `Npc.dat+0x60 != 0` 播音效 |
| `FUN_0080a0a8` / `FUN_0080a0f8` | `RECV AC 22, 10/11`：隱藏/顯示 NPC（`ms == 0x03e7fc18` 即 `0xFFFF * 1000` 為永久） |
| `FUN_006f9558` (`0x006f9558`) | Client 端事件動作執行器（由 `RECV AC 20` 觸發） |
| `FUN_006f7674` (`0x006f7674`) | 切換地圖載入全部地圖 NPC 與傳送門 |
| `entry` (`0x00898eb3`, file `0x004982b3`) | 啟動時 `TForm3.ShowModal()`（遊戲使用合約書，點同意時 `FUN_0051bc78` 會切 16-bit 色深）；已改 patch 為 `E8 C0 2D C8 FF`（直接 `CALL 0x0051bc78` 執行 16-bit 初始化）+ `8x NOP`，略過視窗且保留色深初始化（備份 `aLogin.exe.bak_eula`） |
| `FUN_00695228` (`0x00695228`) | `RECV AC 13, 1`（組隊邀請彈窗）：先呼叫 `FUN_00802038(mapMgr, leaderCharId)` 查詢同地圖玩家索引，僅在 `!= 0` 時才呼叫 `FUN_00761010` 彈出確認框（因此雙方進圖必送雙向 `AC 3` 與 `AC 5, 8`） |
| 交易 Lv25／上線時間限制 patch（備份 `aLogin.exe.bak_trade25`） | 自身等級檢查 `83 F8 19 -> 83 F8 00`（file `0x29588d`/`0x295b4d`/`0x295e0d`，VA `0x0069648d`/`0x0069674d`/`0x00696a0d`）；自身上線時間旗標檢查 `75 20 -> EB 20`（file `0x2958bb`/`0x295b7b`/`0x295e3b`，VA `0x006964bb`/`0x0069677b`/`0x00696a3b`）；目標等級檢查 `83 F8 19 -> 83 F8 00`（file `0x3b99f1`/`0x3ba93c`/`0x3bb368`，VA `0x007ba5f1`/`0x007bb53c`/`0x007bbf68`） |
| 補血罐／接著劑堆疊 patch（備份 `aLogin.exe.bak_stackable`） | `FUN_007e5758` 略過 `rec[47]==0x82` 修復道具檢查（file `0x3e4c85` / VA `0x007e5885`：`75 0D -> EB 0D`）與 `FUN_007e88d4` 補血／補魔罐檢查（file `0x3e4d77` / VA `0x007e5977`：`74 0A -> EB 0A`），使其可堆疊至 50 |

---

## 2. `aLogin.exe` 常用 Struct Offset

### 角色 / NPC 實體（`Player*` / `Npc*`）
| Offset | 型別 | 意義 |
| :---: | :---: | :--- |
| `+0x04` | `uint` | `CharID`（玩家）或 `NpcID`（地圖 NPC） |
| `+0x20` / `+0x24` | `int` | 當前地圖座標 `X` / `Y` |
| `+0x48` | `int` | 物件索引（NPC 為 `clickId + 0x5dc`） |
| `+0x4e` | `byte` | `Npc.Type`（複寫自 `Npc.dat + 0x0f`） |
| `+0x84` / `+0x88` | `int` | 目標移動座標 `dstX` / `dstY` |
| `+0xb1` | `byte` | 實體類別（`1`=本機玩家、`2`=他機玩家、`3`=地圖 NPC、`4`=寵物） |
| `+0x11e` | `byte` | 當前播放影格編號 |
| `+0x11f` | `byte` | **鎖定影格狀態**：`0xff`=自動循環動畫、`0`=完整/關閉、`1`=碎裂/開啟 |
| `+0x121` | `byte` | 朝向 / 動作索引 |
| `+0x123` | `byte` | 站立靜止旗標（`0`=移動中、`1`=靜止） |
| `+0x1eec` | `byte` | **物件顯隱狀態**：`1`=永久顯示、`2`=永久隱藏、`3`=計時顯示、`4`=計時隱藏 |
| `+0x1ef0..+0x1ef8` | `double/int` | 顯隱計時起始時間與毫秒數 |
| `+0x1f16` | `byte` | 戰鬥狀態（`0`=非戰鬥） |
| `+0x1f9a` | `byte` | 潛能等級（`0..12`，登入由 `AC 5,3` 寫入、使用潛能丸由 `AC 23,213` → `FUN_005d8c04` 即時更新；UI `FUN_005d8fb4` 以 `0x008a2834` 累加表 `0,1,2,3,4,6,9,13,18,24,31,39,48` 拆算基礎五維與潛能加成） |
| `+0x235c` | `ushort` | 玩家當前 `MapID` |
| `+0x30bb + slot*5` | `byte` | 技能等級（依 `Skill.dat +97` `LearnedSlotIdx` 索引，由 `AC 8,1 statId=110` 寫入） |
| `+0x30bc + slot*5` | `uint32` | **技能累積熟練度 EXP**（不歸零，由 `AC 8,1 statId=111` 寫入；UI 百分比依 `FUN_00762f3c` 計算，超標時鎖定 `99.00%`） |

### `Npc.dat` 紀錄（每筆 138 bytes = `0x8a`，解碼見 `NpcDatLoader.cs`）
- `+0x0f`（記憶體解碼後）：`Npc.Type`
  - `6`：可破容器／寶箱（`16000 寶箱`、`16001 木桶`、`16002/16003 木箱`、`16004 壓暗寶箱`、`16005 瓶子`、`16006 陶罐`）
  - `8`：動態擺設／機台（`18000/18001 遊戲機`、貨架等，**不在** `0x00872bcc` 鎖幀範圍）
  - `9`：可破／雙態場景物件（`19034/19035 寶箱`、`19037 木桶`、`19038 木箱`、`19039 椰子`、機關、石門等）
  - `10`：雙態地形機關（`19000 地窖入口`、`19148 石門`、`19168 繩梯` 等）
- `+0x60`：`ushort` 物件切換 `0 -> 1` 時播放的音效 ID

### `Item.dat` 紀錄（每筆 451 bytes = `0x1c3`，解碼見 `ItemDatLoader.cs`）
- `+46`（記憶體 `+0x32`）：`WearAt`（`1..6` 為裝備欄、`9` 為裝備相關、`10` 為載具/特殊）。
- `+47`（記憶體 `+0x33`）：特殊子類標記（`130`=`0x82` 為修復道具 `34104`/`34105`；`151`=`0x97` 為補血/補魔罐與填充瓶 `34298`/`34299`/`34335..34340`）。
- `+112`（`0x70`，byte）：未開放／預備物品標記（`!= 0` 表示未開放／預備物品，共 662 筆；對應 `ItemPriceInfo.IsUnreleased`）。
- `+123`（`0x7b`，ushort）：物品旗標 bitmask（對應 `ItemPriceInfo.ItemFlags`，保留原 `Level` 欄位不改名以維持相容）；其中 **bit 3（`0x0008`）** 為不可鍊金合出旗標（`ItemPriceInfo.IsNonCompoundable`）。同時滿足 `off[112] == 0 && (word[123] & 0x0008) == 0` 者為原廠合法可鍊金產出池（1,427 件，已自然排除點商裝、任務道具、活動禮盒與未開物）。
- `+413`（`0x19d`，解碼後 `ushort`）：`ExclusiveNpcID` — 人寵／夥伴專屬道具綁定之 `NpcID`（`0` 為通用裝備，非 `0` 為指定夥伴專用／初始裝備）。
- `+421`（記憶體 `+0x1a9`）：時效標記（`WearAt == 7` 且 `+421 != 0` 如 `37242..37245` 釣具不可堆疊）。
- **客戶端堆疊判斷 `FUN_007e5758` (`IsStackable`) 與上限 `FUN_007c5f88` (`MaxStack = 50`)**（對應 `PhxItemDat.ComputeClientStackable`）：
  - 以下條件任一成立即**不可堆疊**（回傳 `false`），其餘皆可堆疊（最多 50）：
    1. `ItemID == 0`
    2. `WearAt == 10 || (WearAt >= 1 && WearAt <= 6) || WearAt == 9`
    3. `Type == 39`
    4. `cellWidth != 1 || cellHeight != 1`
    5. `ItemID` 為 `39074`/`39097`/`39548`（沙漏）或 `34106`（超級手提包(未)）
    6. `WearAt == 7 && word[+421] != 0`
    7. ~~`byte[+47] == 130`（`34104 修復扳手`、`34105 萬用接著劑`）~~（已由 `aLogin.exe.bak_stackable` patch 為可堆疊）
    8. `ItemID` 為 `34152`/`34155`/`34022`/`34017`/`34160`/`34163`/`34164`/`34168`/`34180`
    9. ~~`byte[+47] == 151 && (StatusType0 == 25 || StatusType0 == 26 || ItemID == 34298 || ItemID == 34299)`（各類補血/補魔罐與填充瓶）~~（已由 `aLogin.exe.bak_stackable` patch 為可堆疊）

### `Mark.dat` 紀錄（每筆 553 bytes = `0x229`，解碼見 `MarkDatLoader.cs`）
- `+0`：`byte titleLen`；`+1..+254`（254B 反序 Big5）：任務標題。
- `+255`：`byte flagType`（`(raw ^ 0x90) - 7`）。
- `+256`：`ushort MarkID`（`(raw ^ 0x2774) - 7`，對應 `eve.Emg` `questFlagId`）。
- `+258`：`ushort BitIndex`（`(raw ^ 0x2774) - 7`，`0` 表示進行中任務，`> 0` 表示已完成 bit 索引，用於 `AC 24, 5 / 24, 7`）。
- `+261`：`byte descLen`；`+262..+515`（254B 反序 Big5）：任務說明（`#01..#99` 分段）。

### `SceneData.Dat` 紀錄（每筆 131 bytes，第 0 筆為表頭，共 1,158 張地圖）
- `+0..+1`：`ushort mapId = ((u16(rec, 0) ^ 0xEA6C) - 9) & 0xFFFF`（與 `eve.Emg` 1,095/1,107 張地圖吻合，涵蓋全部主城／室內／副本正式中文名稱，如 `11003 基督村`、`12000 克蘭村`、`12050 威靈村`、`12054 道具店`、`11094 遊樂場`）。
- `+2`：`byte nameLen`（上限 20）。
- `+3..+22`：20B 反序 Big5 字串（`rec[3:23][::-1][:nameLen]`）。
- 室內通用名稱（如 `道具店`、`武器店`、`民宅`）可再透過 `eve.Emg` `sec[6]` 出口傳送點 1-hop 反查所屬母城鎮，組成 `母城鎮・店名(MapID)`。

### `Skill.dat` 與 `Formula.dat` 技能熟練度公式（`0x00685e35` / `FUN_008443e8` / `FUN_00762f3c`）
- `Skill.dat`（每筆 148 bytes = `0x94`，byte 解碼 `(raw ^ 0xFD) - 4`）：
  - `+0x69`（105，記憶體 `+0x6d`）：`MaxLevel`（如 `11016 紅焰 = 5`、`11029 紅焰˙改 = 10`、`11025 真˙紅焰 = 15`、普攻 `= 0`）。
- `Formula.dat`（無 XOR，407 bytes，由 `PTR_DAT_008b54d0` 載入）：
  - `+0xf1`：`double = 3.1`、`+0x169`：`int32 = 5`。
  - `FUN_00762ef0(lv)` 升至 `lv` 所需單級 EXP = `lv <= 1 ? 0 : round(lv ^ 3.1) + 5`；`FUN_00762f3c(lv)` 累積總 EXP = `sum_{k=2..lv} FUN_00762ef0(k)`（Lv1=`0`、Lv2=`14`、Lv3=`49`、Lv4=`128`、Lv5=`280`、Lv10=`3777`）。

---

## 3. `eve.Emg` 腳本條件與動作語義（對應 `QuestEventEngine.cs`）

### 分支條件 `EvSub.words[0..5]`
- `op = w3 & 0xFF`（`1:<`, `2:>`, `3:<=`, `4:!=`, `5:==`, `6:>=`），`target = w3 >> 8`
- `condCount = w5 >> 8`（多條件 AND 連結後續無 `items` 的 `EvSub`）

| `w0` | `w1` | `w2` | 語義 |
| :---: | :---: | :---: | :--- |
| `0` | `*` | `*` | 無條件成立 |
| `1..999` | `30..45` | `0` | 對話選單選項分支（`w0`=選單群組ID，`w1`=選項 byte） |
| `1..999` | `1` / `2` | `0` | 戰鬥結果分支（當該事件含 `dp == 4` 時，`w1=1` 勝利、`w1=2` 戰敗） |
| `1..999` | `3` | `0` | **地圖物件狀態檢查**：比對 `GetPropState(mapId, w0)` 與 `target`（`w3=5` 表 `==0` 完整、`w3=261` 表 `==1` 已碎裂/開啟） |
| `>= 1000` | `2` | `*` | 任務旗標 `w0` 未設定（`!HasQuestFlag(w0)`） |
| `>= 1000` | `1` / `5` | `*` | 任務旗標 `w0` 數值依 `op` 比對 `target` |
| `1` | `0` / `1` / `2` / `4` | `itemId` | 玩家條件：`0`背包空格、`1`持有道具數、`2`等級、`4`載具 |
| `2` | `1` / `2` / `5` / `6` / `9` | `npcId` | 夥伴條件：`1`擁有、`2`未擁有、`5`空位、`6`好感度、`9`出戰/擁有夥伴 |

### 事件動作 `EvSubSub`（`dialogPtr` = `dp`）
| `dp` | `d1` | `d2` | `d3` / `d4` | Server 行為 |
| :-: | :-: | :-: | :--- | :--- |
| `1` | `1` | `qty` | `d3=itemId`, `delta=(short)d4>>8` | 給道具（`>0`）或收道具（`<0`）並寫入 `Unlock` |
| `1` | `2` | `dlgId` | `dlgId >= 100` | 玩家旁白對話（`AC 20`） |
| `1` | `3` | `portalId` | - | 任務傳送（查 `HasPortal` / `EveWarpLoader.GetWarp`） |
| `1` | `4` | `groupId` | - | `d2 > 0` 為玩家選擇選單（`AC 20, sub=1, actionType=6, targetKind=7, groupId=d2` → `FUN_006f9558 case 6`）；`d2 == 0` 時才作玩家與出戰寵物滿血滿魔 |
| `1` | `11` | `itemId` | - | 給予裝備道具 x1 |
| `2` | `clickId` | `1` | `d3 >= 100, d4 == 0` | NPC 對話（`AC 20`） |
| `2` | `clickId` | `2` / `3` | `d3=sec`, `d4hi<0` 表永久 `0xFFFF` | 隱藏(`2` → `AC 22, 10`) / 顯示(`3` → `AC 22, 11`) 地圖 NPC/物件 |
| `2` | `clickId` | `5` | `state = (d4 >> 8) & 0xFF` | 設定物件影格狀態並送 `AC 22, 1 (clickId, state)` |
| `2` | `clickId` | `6` | `d3=groupId` | 開啟對話選單或商店群組 |
| `3` | `1`/`2`/`5` | `npcId` | `d4hi=delta` | 夥伴入隊(`1`) / 離隊(`2`) / 好感度(`5`) |
| `4` | `*` | `*` | - | 觸發任務戰鬥（戰後回呼 `QuestEventEngine.OnBattleResult`） |
| `5` | `flagId` | `0`/`1`/`2` | `d2=2`清0、`d2=1`加 `d4>>8` | 讀寫任務旗標並持久化至 MariaDB `charquest` |
| `7` | `*` | `*` | - | 開啟 NPC 商店 |
| `8` | `1..4` | `0` | `styId = (d4>>8) \| (dw1<<8)` | 播放 `client\sty\<styId>.sty` 劇情演出（`AC 20, sub=1, actionType=5` → `FUN_006f9558 case 5`，播完由 `FUN_006fb888` 自動回送 `C→S AC 20, 6` 推進事件） |
| `10` | `1` | `*` | - | 開啟倉庫（`AC30.SendStorageOpen`） |
| `14` | `skillId` | `*` | - | 教授技能（`p.SetSkill`） |

### `eve.Emg` NPC 預設顯隱、漫遊參數與進圖前置事件（`sec[0]` / `sec[9]`）
- `sec[0]` NPC 紀錄的 `bType` 決定進圖預設顯隱：`5`=預設顯示、`4`=預設隱藏（Client `0x1eec=2`，需由伺服端送 `AC 22, 11` 顯示）。
- `sec[0]` 漫遊欄位：`moveType`（`npcId` 4B 後第 2 個 byte：`1`=靜止、`2`=定線巡邏、`4/5`=區域漫遊）與 `walkRangeX` / `walkRangeY`（`n4*12` + 2B 後之兩組 `uint32` 漫遊半徑）；`GenericMap.IsRoamingWildMob` 僅對 `bType == 5 && (moveType == 4 || moveType == 5) && (walkRangeX > 0 || walkRangeY > 0)` 且含 `dp == 4` 戰鬥事件之野外怪執行 `TickMobWandering`，避免靜止任務物件／劇情 NPC（如 `12007` 卷軸、小小變色龍、`12002` 強盜）亂跑。
- `sec[9]`（檔尾索引表 `+36`，`前置事件`）與 `sec[4]` 同結構（1,107 張地圖全數吻合），於 `GenericMap.SendMapInfo` 呼叫 `QuestEventEngine.ApplyPreEvents` 依玩家旗標/夥伴條件批次套用 `AC 22, 10/11` 顯隱與 `AC 22, 1` 物件影格狀態（如 `12007` 山洞三樓捲軸／變色龍／蘿卡、`12003` 占卜婆婆、`12002` 小蘭家強盜）。
- `sec[8]`（檔尾索引表 `+32`，**戰鬥群組表 `TAIL[8]`**，1,107/1,107 張地圖全數吻合）：開頭 `u16 groupCount`，每筆依序為 `u16 groupId`、`20B name`、`12B unk`、`4B flags`、`u8 mobCount` + `mobCount * (u16 npcId, u8 gridPos)`、`u8 allyCount` + `allyCount * (u16 npcId, u8 gridPos)`、`u8 trailing`。事件 `dp == 4` 的 `d2` 即對應此表 `groupId`（例如地圖 `12007` 群組 `2` 為 `17175 大變色龍`，而非觸發事件的 `Type=9` 道具 `19051 小小變色龍`）。

---

## 4. 背包／裝備道具實例欄位（AC 23, 5/6/11，已逆向 FUN_007cac78 / FUN_007ca060 / FUN_007f659c / FUN_0082a388）

- 客戶端道具實例：Forge（鍛造 +N）位於背包物件 +0x30（裝備欄 +0x18、UI 欄 +0xf8），BombID 緊接其後 +0x31，SewID(2B) 位於 +0x32。即 **Forge/BombID 緊鄰 SewID 之前**，不是緊接在 Damage 之後。
- 伺服端封包偏移：AC 23,6 extra[26]：Socket=[10..11]、Forge=[20]、BombID=[21]、SewID=[22..23]；AC 23,5 每筆 26B：Socket=[8..9]、Forge=[18]、BombID=[19]、SewID=[20..21]；AC 23,11 每件 id(2)+dmg(1)+17B：Socket=[2..3]、Forge=[12]、BombID=[13]、SewID=[14..15]。
- 舊版錯放於前段（extra[2] / 
Val[0] / obj[0]）會導致重新登入或換格刷新後客戶端不顯示 +N（伺服端能力值仍正常）。
