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
| 單項屬性上限 2000 patch（備份 `aLogin.exe.bak_statcap2000`） | 將 7 處 `PotentialBonusTable[lv] + 0x25a`（`602`，潛能 12 時為 `650`）之 `5A 02 00 00` 改為 `D0 07 00 00`（`2000`，潛能 12 時為 `2048`）：`FUN_00744eec`（玩家配點 `+`，file `0x344436` / VA `0x00745036`）、`RE_007556f8`（夥伴洗點/轉移上限，file `0x354d3c` / VA `0x0075593c`）、`FUN_007cbef8`（夥伴五維全滿道具檢查 5 處，file `0x3cc37c`/`0x3cc3c3`/`0x3cc40a`/`0x3cc451`/`0x3cc494`，VA `0x007ccf7c`/`0x007ccfc3`/`0x007cd00a`/`0x007cd051`/`0x007cd094`） |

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
- `+47`（記憶體 `+0x33`）：特殊子類標記（對應 `ItemPriceInfo.SpecialStatus`／`PhxItemDat.GetSpecialStatus`）：
  - 消耗／雜項：`130`=`0x82` 為修復道具 `34104`/`34105`；`151`=`0x97` 為補血/補魔罐與填充瓶 `34298`/`34299`/`34335..34340`。
  - 戰鬥裝備被動（由 `EquipmentPassiveHelper`、`Equip.cs`、`PetData.cs`、`BattleManager.cs` 解析套用）：
    - `136`：友達胸針（`25207`/`25599`/`25600`，夥伴友好度 `>= 100` 時 ATK 與 MATK 翻倍）。
    - `137`：標準爆擊武器（預設 2.0 倍，依說明解析百分比，無數字預設 20%；如 `12175 天使長槍`、`12176 精靈長槍`、`11101 天空之刃`）。
    - `145` / `162` / `186`：抗封印裝備（依說明解析抗封印 %，`145` 無數字預設 15%，全身 1..6 格累加最高 80%；如 `25769 飛仙彩帶`、`22616 天使的祝福`、`12095 雅典娜戰矛`）。
    - `161`：鍛造遞增爆擊武器（每鍛造 +2 加 1%，最高 50%，2.0 倍；如 `11166 惡魔之劍`）。
    - `165`：爆擊增傷服裝（每件爆擊倍率額外 +0.15；如 `21410 青鳥服裝`）。
    - `177` / `203`：高階鍛造遞增爆擊武器（原始 30%，每鍛造 +10 加 1%，最高 40%，2.0 倍；如 `10111 菊一文字`、`10112 青龍之嘯`、`13076 黑羽飛燕`）。
    - `182`：鍛造額外加 MaxHP 服裝（每鍛造 +1 額外 MaxHP +2，上限 +200；如 `21439 中式服裝`）。
    - `185`：高倍率爆擊武器（爆擊傷害大幅增加，倍率 3.0 倍；如 `10104 奪魂光鐮`、`10167 桃氣光鐮`、`10170 殺手鋒刃`、`11274 烈焰法劍`）。
    - `190`：減傷裝備（通用降低所受傷害，無數字預設 1%，累加最高 40%；說明標明「物理傷害減少」者僅適用物理攻擊，如 `21500 深紅晚宴服`）。
    - `191`：低血增傷裝備（`CurHP * 2 < FullHP` 時依說明增加傷害 %，無數字預設 3%，累加最高 30%；如 `10133 不滅˙炎霞`）。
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
- `op = w3 & 0xFF`（`1:<`, `2:>`, `3:<=`, `4:>=`, `5:==`, `6:!=`），`target = (w3 >> 8) & 0xFF`
- `condCount = w5 >> 8`（多條件 AND 連結後續無 `items` 的 `EvSub`）

| `w0` | `w1` | `w2` | 語義 |
| :---: | :---: | :---: | :--- |
| `0` | `*` | `*` | 無條件成立 |
| `1..999` | `30..45` | `0` | 對話選單選項分支（`w0`=選單群組ID，`w1`=選項 byte） |
| `1..999` | `1` / `2` | `0` | 戰鬥結果分支（當該事件含 `dp == 4` 時，`w1=1` 勝利、`w1=2` 戰敗） |
| `1..999` | `3` | `0` | **地圖物件狀態檢查（須優先於 `mapId >= 30000` 與 `w0=1/2`）**：比對 `GetPropState(mapId, w0)` 與 `target`（`w3=5` 表 `==0` 完整、`w3=261` 表 `==1` 已碎裂/開啟） |
| `>= 1000` | `1` / `2` | `0`（且 `w3==0`） | **野外 30 處採集點冷卻檢查**（`MarkID 11008..11043`，60 筆）：`w1==1` 冷卻中、`w1==2` 未冷卻（`IsGatherCooldownActive`） |
| `>= 1000` | `2` | `*` | 任務旗標 `w0` 未設定（`!HasQuestFlag(w0)`） |
| `>= 1000` | `1` / `5` | `*` | 任務旗標 `w0` 數值依 `op` 比對 `target` |
| `1..999`（`mapId >= 30000`） | `1` | `0` | **副本計數器檢查（`op != 0`）**：直接比對 `GetDungeonVar(charId, mapId, w0)` 與 `target`，未初始化視為 `0`（不回退 `true`），例：Map `30000` EV#1 `[3,1,0,3841]`（`< 15`）、`[3,1,0,3844]`（`>= 15`）、`[1,1,0,5]`（`== 0`）、`[1,1,0,261]`（`== 1`） |
| `1` | `0` / `1` / `2` / `4` / `5..10` | `itemId` / `0` | 玩家條件（非副本圖）：`0`背包空格、`1`持有道具數（`w2>=10000`）或等級、`2`24-bit 金幣、`4`載具、`5`穿戴裝備、`6`轉生、`7`金幣、`8`性別、`9`屬性、`10`職業 |
| `2` | `1` / `2` / `5` / `6` / `7` / `9` | `npcId` / `0` | 夥伴條件：`1`擁有、`2`未擁有、`5`空位、`6`出戰夥伴 NpcID（`w2==0`）或好感度、`7`指定夥伴好感度、`9`出戰/擁有夥伴 |

### 事件動作 `EvSubSub`（`dialogPtr` = `dp`，全 1,107 張地圖實證）
| `dp` | `d1` | `d2` | `d3` / `d4` / `dw1` | Server 行為 |
| :-: | :-: | :-: | :--- | :--- |
| `1` | `1` | `1` / `7` | `d3=ItemID`, `delta=(short)d4>>8` | **道具給予／扣除**（`d2=1` 3,941 筆、`d2=7` 318 筆皆為合法 `Item.dat` 道具）；僅 `d2==1 && delta==0` 退回 `1`，僅 `d2=1/7` 且 `delta>0` 納入滿包預檢 |
| `1` | `1` | `2` | `d3=0`, `DecodeSigned24(d4, dw1)` | **24-bit 有號金幣增減**（37 筆，`val = ((short)(dw1 & 0xFFFF) << 8) \| ((d4 >> 8) & 0xFF)`），增減後送 `SendGold()`（不計入滿包預檢） |
| `1` | `1` | `5` | `d3=1`, `DecodeSigned24(d4, dw1)` | **24-bit 任務經驗值 EXP**（149 筆，`+30..+20000`），呼叫 `GainExp` + `Send8_1` + 聊天提示與 dirty 標記（絕不發假道具 `ItemID=1`） |
| `1` | `1` | `6` | `d3=1..8`（資源類型）, `tier=(short)d4>>8` | **野外資源採集點發放**（62 筆，與 `dp=14` 成對）：依 `ResolveGatherPool` 依類別與階級隨機發放 `Item.dat` 原料，並連動 `15983/15984/15985` 生活技能加量與熟練度 |
| `1` | `8` | `1` | `d3=ItemID` | **神社／摸彩池抽獎**（如 `12250 EV#3`）：合併連續 `dp=1,d1=8,d2=1` 形成獎池並隨機發放 1 件（滿包防呆） |
| `1` | `2` | `dlgId` | `dlgId >= 100` | 玩家旁白對話（`AC 20`） |
| `1` | `3` | `portalId` | - | 任務傳送（查 `HasPortal` / `EveWarpLoader.GetWarp`） |
| `1` | `4` | `groupId` | - | `d2 > 0` 為玩家選擇選單（`AC 20, sub=1, actionType=6, targetKind=7, groupId=d2` → `FUN_006f9558 case 6`）；`d2 == 0` 時才作玩家與出戰寵物滿血滿魔 |
| `1` | `5` | `*` | - | 儲存記錄點（`SetRecordPoint` + DB 更新） |
| `1` | `6` | `*` | - | 過場移動／面向 NPC（65 筆；安全視覺 no-op + log，不修改金幣或寵物好感度） |
| `1` | `7` | `*` | - | 主角表情／動作 Emote（372 筆；安全視覺 no-op + log，不修改 HP/金幣/DungeonVar） |
| `1` | `10` / `11` | `itemId` | `qty=(short)d4>>8`（`<=0` 退回 `1`） | **給予任務裝備道具**（`d1=10` 9 筆：十二宮武器與副本裝備，與 `d1=11` 同納入滿包預檢並發放） |
| `2` | `clickId` | `1` | `d3 >= 100, d4 == 0` | NPC 對話（`AC 20`） |
| `2` | `clickId` | `2` / `3` | `d3=sec`, `d4hi<0` 表永久 `0xFFFF` | 隱藏(`2` → `AC 22, 10`) / 顯示(`3` → `AC 22, 11`) 地圖 NPC/物件 |
| `2` | `clickId` | `5` | `state = (d4 >> 8) & 0xFF` | 設定物件影格狀態並送 `AC 22, 1 (clickId, state)` |
| `2` | `clickId` | `6` | `d3=groupId` | 開啟對話選單或商店群組 |
| `2` | `clickId` | `9` | `d3=1/2/3`, `wp=(d4>>8)&0xFF` | **NPC 路徑點移動／開船退場**（1,484 筆）：下發 `AC 20, 1`（`MODE=4, TARGET=3, SUB=d3, PARAM=wp` → `FUN_006f9558 case 4`；`d3=1` 走路、`2` 瞬移、`3` 走完呼叫 `FUN_0080a0a8(npc, 0x03e7fc18)` 永久隱藏）並設 `WaitingDialog=true` 等待 `C→S AC 20, 6` 續跑 |
| `2` | `clickId` | `4` | `d3=actionByte` | **NPC 單參數動作／姿勢**（1,005 筆：`ev` 723 + `pe` 282）：由 `ApplyNpcVisualAction` 下發 `AC 22, 8`（`0x00834dec`，null-safe、fire-and-forget，`AdvanceSession` 與 `ApplyPreEvents` 共用） |
| `2` | `clickId` | `7` | `d3=actionByte`, `param=(d4>>8)&0xFF` | **NPC 帶參數動作／姿勢**（719 筆：`ev` 405 + `pe` 314；如 `d3=26, param=1` 為倒地躺下）：由 `ApplyNpcVisualAction` 下發 `AC 22, 9`（`0x00837a60`，null-safe、fire-and-forget，`AdvanceSession` 與 `ApplyPreEvents` 共用） |
| `2` | `clickId` | `8` | `d3=emoteByte` | **NPC 表情氣泡**（553 筆）：由 `ApplyNpcVisualAction` 下發 `AC 22, 7`（`0x00834d54`，null-safe、fire-and-forget，`AdvanceSession` 與 `ApplyPreEvents` 共用） |
| `2` | `clickId` | `10` | `d3=1/2/3`, `dw2=targetOrDir` | **NPC 轉向／面對目標**（1,147 筆：`ev` 1,024 + `pe` 123）：下發 `AC 20, 1`（`MODE=11`，`FUN_006f9558 case 0xb`；`d3=1` 面對玩家、`2` 面對 NPC 需先檢查目標存在防 crash、`3` 面對方向 `1..8`）；僅於 `AdvanceSession` 走鎖定握手與等待 `AC 20, 6`，`ApplyPreEvents` 不發送 |
| `2` | `clickId` | `11` | `d3=1`, `d4hi=1..23` | **未映射**（45 筆）：無對應 `RECV AC 22` / `FUN_006f9558` 安全入口，安全略過並記錄 `NpcCutsceneDp2D11Skip` |
| `3` | `1`/`3`/`2`/`4`/`5` | `npcId` | `d4hi=delta` | 夥伴入隊(`1`/`3`，如 `13118` 魚人 `30178`) / 離隊(`2`/`4`) / 好感度(`5`) |
| `4` | `*` | `groupId` | - | 觸發任務戰鬥（戰後回呼 `QuestEventEngine.OnBattleResult`） |
| `5` | `flagId` | `0`/`1`/`2`/`3` | `d2=2`清0、`d2=1`加 `d4>>8`、`d2=3`位元遮罩(`d3=1..30`, `d4>>8`設/清) | 讀寫任務旗標並持久化至 MariaDB `charquest`（`d2=3` 38 筆用於 `11154`/`11155` 機關旗標 `10040` 8-bit 組合 `255`） |
| `7` | `*` | `*` | - | 開啟 NPC 商店（含 `d1=13` 便利商店點數貨架） |
| `8` | `1..4` | `0` | `styId = (d4>>8) \| (dw1<<8)` | 播放 `client\sty\<styId>.sty` 劇情演出（`AC 20, sub=1, actionType=5` → `FUN_006f9558 case 5`，播完由 `FUN_006fb888` 自動回送 `C→S AC 20, 6` 推進事件） |
| `9` | `6..22` | `param` | `d3=flag` | 開啟遊樂場小遊戲機台（`AC 57, 1`） |
| `10` | `1` / `6` | `*` | - | `d1=1` 開啟倉庫（`AC30.SendStorageOpen`）；`d1=6`（90 筆）`30000+` 副本出口／結算（清 `DungeonVar`、送 `AC 20,8` 並傳回記錄點或 `12000`） |
| `11` | `skillId` | `1` | `d3=0, d4=256` | **任務習得技能（GiveSkill）**（40/40 = 100% `Skill.dat`，如 `15993` 釣魚、`15984` 伐木、`15997..15999` 鍊金等；呼叫 `p.SetSkill(d1, 1, true)` 並提示技能名） |
| `12` | `1`/`2`/`3` | `npcId` / `13` | - | 外觀變身／偽裝（37 筆：`d1=2,d2=NpcID` 呼叫 `Player.SetTransformNpc(npcId, true)` 送出 `AC 5, 5` 變身、`d1=3` 送 `npcId=0` 解除變身；`d1=1,d2=13` 隱藏角僅記 log） |
| `13` | `*` | `*` | - | 預載／過場觸發器（857 筆；安全 no-op + log，不修改寵物好感度/血量/經驗） |
| `14` | `markId` | `1` | `d4=mins<<8`（如 `180<<8`） | **資源採集冷卻計時器**（60/60 = 100% `Mark.dat` `11008..11043`；呼叫 `SetGatherCooldown` 取 `Math.Min(rawMins, MaxGatherCooldownMinutes)`，絕不呼叫 `SetSkill`） |
| `15` | `fxType` | `fxId` | `d3` | 過場音效／特效（48 筆；安全記錄至 `_lastSceneEffects` 與 log） |
| `16` | `*` | `*` | - | 攻城戰專屬控制碼（38 筆，`10065`/`10066`/`10068`；安全 no-op + log，不寫 `QuestFlag`/`DungeonVar`） |
| `17` | `varId` | `1`/`2`/`3` | `d2=1`遞增 `d4>>8`、`d2=2`歸零、`d2=3`設值 | **副本計數器變更**（935 筆，`d1=varId (1..13)`，切勿與 `d2` 顛倒） |
| `18` | `1` | `varId` | `d3=目標 NpcID/MarkID`, `d4>>8=目標數` | `30000+` 副本 `PRE` 預載目標宣告（214 筆；安全記錄 log no-op） |

### `eve.Emg` NPC 預設顯隱、漫遊參數與進圖前置事件（`sec[0]` / `sec[9]`）
- `sec[0]` NPC 紀錄的 `bType` 決定進圖預設顯隱：`5`=預設顯示、`4`=預設隱藏（Client `0x1eec=2`，需由伺服端送 `AC 22, 11` 顯示）。
- `sec[0]` 漫遊欄位：`moveType`（`npcId` 4B 後第 2 個 byte：`1`=靜止、`2`=定線巡邏、`4/5`=區域漫遊）與 `walkRangeX` / `walkRangeY`（`n4*12` + 2B 後之兩組 `uint32` 漫遊半徑）；`GenericMap.IsRoamingWildMob` 僅對 `bType == 5 && (moveType == 4 || moveType == 5) && (walkRangeX > 0 || walkRangeY > 0)` 且含 `dp == 4` 戰鬥事件之野外怪執行 `TickMobWandering`，避免靜止任務物件／劇情 NPC（如 `12007` 卷軸、小小變色龍、`12002` 強盜）亂跑。
- `sec[9]`（檔尾索引表 `+36`，`前置事件`）與 `sec[4]` 同結構（1,107 張地圖全數吻合），於 `GenericMap.SendMapInfo` 呼叫 `QuestEventEngine.ApplyPreEvents` 依玩家旗標/夥伴條件批次套用 `AC 22, 10/11` 顯隱與 `AC 22, 1` 物件影格狀態（如 `12007` 山洞三樓捲軸／變色龍／蘿卡、`12003` 占卜婆婆、`12002` 小蘭家強盜）。
- `sec[5]`（檔尾索引表 `+20`，**動作群組表 `TAIL[5]`**，1,107/1,107 張地圖 0 錯誤實證）：開頭 `u16 groupCount`，每筆依序為 `u16 groupId`、`20B name`（`u8 len` + 19B Big5）、`u8 mode`（`1`=2,106 組同步、`2`=4,943 組依序全執行、**`3`=282 組加權隨機抽 1 項**）、`u16 evId`（1-based）、`u16 subIdx`（1-based）、`u16 itemCount` 與 `itemCount * (u16 itemIdx, u8 weight)`（`itemIdx` 1-based 對應 `EvSubSub.subsubIndex`）。`EvSubSub` 透過 `groupId = (dw1 >> 24) & 0xFF` 關聯，由 `EveEventLoader.GetActionGroup(mapId, groupId)` 查詢；`QuestEventEngine.AdvanceSession` 對連續同群組 `mode=3` 項目依權重僅抽 1 項執行（如 `12050 ev=61` 威靈村守衛 `gid=33/35/37` 項圈獎勵），`mode=1/2` 或未定義群組維持依序全執行。
- `sec[8]`（檔尾索引表 `+32`，**戰鬥群組表 `TAIL[8]`**，1,107/1,107 張地圖全數吻合）：開頭 `u16 groupCount`，每筆依序為 `u16 groupId`、`20B name`、`12B unk`、`4B flags`、`u8 mobCount` + `mobCount * (u16 npcId, u8 gridPos)`、`u8 allyCount` + `allyCount * (u16 npcId, u8 gridPos)`、`u8 trailing`。事件 `dp == 4` 的 `d2` 即對應此表 `groupId`（例如地圖 `12007` 群組 `2` 為 `17175 大變色龍`，而非觸發事件的 `Type=9` 道具 `19051 小小變色龍`）。

### `eve.Emg` 條件運算子與高頻條件語義（全 1,107 張地圖實證）
- **`w3` 條件運算子（`op = w3 & 0xFF`，`target = (w3 >> 8) & 0xFF`）**：
  - `1` = `<`、`2` = `>`、`3` = `<=`、**`4` = `>=`**（3,095 筆，如交任務道具 `w0=1,w1=1,w2=30028,w3=260` 即 `count >= 1`）、`5` = `==`、**`6` = `!=`**（467 筆）。切勿將 `4` 與 `6` 顛倒。
- **高頻特殊條件（`w0 < 1000`）**：
  - `w0=1, w1=2`（`op != 0`）：**玩家金幣 24-bit 檢查**，`goldTarget = target | (w4 << 8)`（全圖實值涵蓋 `500`～`1,000,000` 金幣）。
  - `w0=1, w1=4, w2>=10000`：載具檢查（`op=5/0` 持有、`op=6` 未持有）。
  - `w0=2, w1=6, w2==0`：**出戰夥伴 NpcID 比對**，`targetNpcId = target | (w4 << 8)`（`op=5` `==`、`op=6` `!=`，例如 `w3=20997/20998, w4=55` → `14162 蘿卡`）。
  - `w0=2, w1=7, w2>=10000`：**指定夥伴好感度比對**（例如 `14242 依娃 > 79`、`12148 雅典娜 >= 90`）。
  - **`mapId >= 30000` 副本計數器條件**（`w0=1..999, w1=1, w2=0, op!=0`）：比對 `GetDungeonVar(charId, mapId, w0)`（未初始化固定視為 `0`，不可回退 `true`），且必須置於 Pitfall #4 的 `(w0 < 1000 && w1 == 3)` 之後、`w0 == 1`/`w0 == 2` 之前。
- **任務旗標 `<` / `<=` 與分支選取規則（`QuestEventEngine`）**：
  - 任務旗標（`w0 >= 1000`, `w1 == 1 || w1 == 5`）使用 `op=1 (<)` 或 `op=3 (<=)` 且 `target > 0` 時，僅比對**已啟用旗標**（`curVal > 0 && CompareOp(curVal, op, target)`）；未接取（`0`）在 `eve.Emg` 一律透過 `w1 == 2`（`!HasQuestFlag`）或 `op=5, target=0` 表達（如羅卡 `12001 ev=3 SUB#1` vs `SUB#8`）。
  - `FindMatchingClickBranch` / `FindMatchingChoiceBranch` / `FindMatchingBattleResultBranch` 統一依 `GetBranchSpecificity(b)`（排除無條件 `w0==0` 與選項標頭後的有效條件數）選取最精確分支（同分維持順序）；唯一例外為純狀態前導分支（`IsPureStateSetupBranch`，如艾密 `12000 ev=16 SUB#9` 重置舊旗標後串接），維持由上而下優先執行。

---

## 4. 背包／裝備道具實例欄位（AC 23, 5/6/11，已逆向 FUN_007cac78 / FUN_007ca060 / FUN_007f659c / FUN_0082a388）

- 客戶端道具實例：Forge（鍛造 +N）位於背包物件 +0x30（裝備欄 +0x18、UI 欄 +0xf8），BombID 緊接其後 +0x31，SewID(2B) 位於 +0x32。即 **Forge/BombID 緊鄰 SewID 之前**，不是緊接在 Damage 之後。
- 伺服端封包偏移：AC 23,6 extra[26]：Socket=[10..11]、Forge=[20]、BombID=[21]、SewID=[22..23]；AC 23,5 每筆 26B：Socket=[8..9]、Forge=[18]、BombID=[19]、SewID=[20..21]；AC 23,11 每件 id(2)+dmg(1)+17B：Socket=[2..3]、Forge=[12]、BombID=[13]、SewID=[14..15]。
- 舊版錯放於前段（extra[2] / 
Val[0] / obj[0]）會導致重新登入或換格刷新後客戶端不顯示 +N（伺服端能力值仍正常）。
