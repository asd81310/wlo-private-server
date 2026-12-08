# 03. Module Map（領域模組對照表）

> 查表原則：修哪個系統就只開該模組列出的檔案，不必全域掃描 `server_src/`。

---

## 1. 登入、帳號自動註冊、創角與刪角
- `server_src/wlo.pserver.core/DataBase/UserDataBase.cs` — `GetUserData`（查無帳號時執行執行緒安全自動 `INSERT`，`char_delete_code = password`）、`UpdateUser`
- `server_src/wlo.pserver.core/Game.Code/User.cs` — `UserID`、`UserName`、`Cipher`（刪角暗碼）
- `server_src/WonderlandPrivateServer/Network.ActionCodes/AC63.cs` — 登入驗證、回傳角色槽位、選角進場
- `server_src/WonderlandPrivateServer/Network.ActionCodes/AC09.cs` — 創角(`Recv1`)、刪角暗碼比對(`Recv2`)
- `server_src/WonderlandPrivateServer/Network.ActionCodes/AC35.cs` — 進入世界完成確認
- `server_src/WonderlandPrivateServer/Server/WorldServer.cs` — `OnPlayerConnected`、`OnPlayerDisconnected`

## 2. 地圖移動、傳送門、NPC 巡邏與物件初始化
- `server_src/wlo.pserver.core/Game/GameMap.cs` — `Warp_In`、`Warp_Out`、`Teleport`、`SendMapInfo`、`onItemDrop`、`onItemPickup`
- `server_src/WonderlandPrivateServer/Server/GenericMap.cs` — `SendMapInfo`（呼叫 `QuestEventEngine.SendInitialPropStates`）、`SendMapObjects`、`HasPortal`、`Teleport`、`TickMobWandering`（`AC 22, 2`）
- `server_src/WonderlandPrivateServer/Server/EveWarpLoader.cs` — 載入 `eve.Emg` 傳送點（`GetWarp(mapId, portalId)`）
- `server_src/WonderlandPrivateServer/Network.ActionCodes/AC06.cs` — 走路移動廣播
- `server_src/WonderlandPrivateServer/Wonderland_Private_Server.ActionCodes/AC12.cs` — 踩傳送門

## 3. 任務事件引擎、對話、可破壞物件與轉職
- `server_src/WonderlandPrivateServer/Server/QuestEventEngine.cs` — 核心事件狀態機：
  - `ParseBranches`、`EvaluateCondition`、`FindMatchingClickBranch`、`FindMatchingBattleResultBranch`
  - `StartNpcInteraction`、`OnDialogNext`、`OnMenuChoice`、`OnBattleResult`、`AdvanceSession`
  - 可破壞／雙態物件：`IsStatefulPropType`、`GetPropState`、`SetPropState`、`SendPropState`(`AC 22,1`)、`SendPropVisibility`(`AC 22,10/11`)、`SendInitialPropStates`
- `server_src/WonderlandPrivateServer/Server/EveEventLoader.cs` — 解析 `Data/eve.Emg`（`EvMap` / `EvNpc` / `EvEvent` / `EvSub` / `EvSubSub` / `EvGroundItem`）
- `server_src/WonderlandPrivateServer/Wonderland_Private_Server.ActionCodes/AC20.cs` — `Recv1`(點NPC)、`Recv6`(對話下一頁)、`Recv8`(踩門)、`Recv9`(選單)、`BuildDialog`、`StartEventBattle`、`OpenShop`
- `server_src/wlo.pserver.core/Game/Player.cs` — `GetQuestFlag`/`SetQuestFlag`、`HasUnlock`/`AddUnlock`、`PerformReborn`

## 4. 戰鬥系統、技能、屬性相剋與合擊
- `server_src/WonderlandPrivateServer/Server/BattleManager.cs` — 完整回合制戰鬥引擎：
  - `StartWildBattle`、組隊共戰（`PartyManager` 整合）、`OnPlayerAction`、`TickAll`
  - **合擊（Combo）**：同目標且速度差門檻內自動合併為單一 `TurnGroup`，透過 `BuildComboActionPacket`（`AC 50, 1` 多區塊）一次派發
  - 技能消耗、元素相剋、護盾/回血/AoE、戰後掉落 `GrantMobDrop`、經驗升級與 `dp == 4` 任務回呼
- `server_src/WonderlandPrivateServer/Wonderland_Private_Server.ActionCodes/AC50.cs` — 接收戰鬥出招指令
- `server_src/WonderlandPrivateServer/Wonderland_Private_Server.ActionCodes/AC11.cs` — 戰鬥進出控制
- `server_src/WonderlandPrivateServer/DataFiles/SkillDatLoader.cs` — `Skill.dat` 與技能樹解鎖
- `server_src/WonderlandPrivateServer/DataFiles/NpcDatLoader.cs` — `Npc.dat` 138B 結構解碼與野外選怪

## 5. 寵物、坐騎與載具
- `server_src/wlo.pserver.core/Game/PetData.cs` — 寵物屬性、好感度、6 格寵物裝備與加成計算
- `server_src/wlo.pserver.core/Game/Player.cs` — `AddPet`、`SetActivePet`、`MountPet`、`DismountPet`、`SendPetAllStats`、`BuildPetEquipLoginPacket`
- `server_src/WonderlandPrivateServer/Server/PetHelper.cs` — 依 `NpcID` 建立寵物實例
- `server_src/WonderlandPrivateServer/Server/VehicleHelper.cs` ＋ `DataFiles/TrafficDatLoader.cs` — 交通載具
- `server_src/WonderlandPrivateServer/Wonderland_Private_Server.ActionCodes/AC15.cs` / `AC19.cs` / `AC34.cs`

## 6. 背包、裝備、商店、合成與工作台
- `server_src/wlo.pserver.core/Game.Code/Inventory.cs` ＋ `EquipManager.cs` — 背包 50 格與穿脫裝備
- `server_src/WonderlandPrivateServer/Wonderland_Private_Server.ActionCodes/AC23.cs` — 撿物、消耗品、裝備、寵物穿脫(`ProcessPetEquip`/`ProcessPetUnequip`)、鍊金合成(`ProcessCompound`)
- `server_src/WonderlandPrivateServer/DataFiles/ItemDatLoader.cs` / `CompoundDatLoader.cs` / `Compound2DatLoader.cs`
- `server_src/WonderlandPrivateServer/Wonderland_Private_Server.ActionCodes/AC27.cs`（商店）、`AC30.cs`（倉庫）、`AC62.cs`（工作台製造）

## 7. 小屋帳篷與家具
- `server_src/wlo.pserver.core/Game.Code/Tent.cs` / `TentInventoryManager.cs` / `TentItem.cs`
- `server_src/WonderlandPrivateServer/Wonderland_Private_Server.ActionCodes/AC65.cs`

## 8. 社交：組隊、交易、好友與聊天指令
- `server_src/WonderlandPrivateServer/Server/PartyManager.cs` ＋ `ActionCodes/AC13.cs` — 組隊與共戰
- `server_src/WonderlandPrivateServer/Server/TradeManager.cs` ＋ `ActionCodes/AC25.cs` — 雙人原子交換與取消回滾
- `server_src/WonderlandPrivateServer/Wonderland_Private_Server.ActionCodes/AC14.cs` — 好友列表與上下線通知
- `server_src/WonderlandPrivateServer/Network.ActionCodes/AC02.cs` — 聊天與 GM 指令（`:battle`、`:skill`、`:delcode` 等）
