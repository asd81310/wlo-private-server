# 01. Architecture Map（整體架構與資料流）

> 專案定位：飄流幻境（Wonderland Online）本機單機／私服環境。  
> 客戶端為未加殼 32 位元原生 Borland Delphi 執行檔（`client/aLogin.exe`）；伺服端為 C# 5（.NET Framework 4.x）自編譯三專案結構（`server_src/`），資料庫為本機 MariaDB 10.11（port `3306`）。

---

## 1. 根目錄與專案職責

| 路徑 | 職責 | 是否入版控 |
| :--- | :--- | :---: |
| `server_src/PhoenixData/` | 基礎資料檔結構（`PhxItemDat` / `PhxNpcDat` / `eItemType`）→ 產出 `PhoenixData.dll` | ✅ |
| `server_src/wlo.pserver.core/` | 核心領域模型與 DB 層：`Player`、`Character`、`GameMap`、`Inventory`、`EquipManager`、`Tent`、`PetData`、`Battle`、`CharacterDataBase`、`UserDataBase`、`GameDataBase`、`Tools` → 產出 `wlo.pserver.core.dll` | ✅ |
| `server_src/WonderlandPrivateServer/` | 伺服器主程序與業務邏輯：`Form1`、`LoginServer`、`WorldServer`、`GenericMap`、`BattleManager`、`QuestEventEngine`、`PartyManager`、`TradeManager`、所有 `AC*.cs` 與 `DataFiles/*DatLoader.cs` → 產出 `Wonderland Private Server.exe` | ✅ |
| `server_src/build.ps1` | 三階段 `csc.exe /langversion:5` 編譯與 `-Deploy`（部署到 `server/` 並自動備份 `.bak_*`） | ✅ |
| `docs/` | 本索引與逆向知識庫（排查問題前先查表） | ✅ |
| `tools/` | 動態追蹤腳本（如 `tools/frida_trace.py`） | ✅ |
| `server/` | 執行期目錄（編譯產物、第三方 DLL、`Data/`、`Logs/`） | ❌（`.gitignore`） |
| `client/` | 32-bit 遊戲客戶端 `aLogin.exe` 與資源檔 | ❌（`.gitignore`） |
| `mysql/` | 內嵌 MariaDB 10.11（`my.ini`, `data/`, `bin/mysqld.exe`） | ❌（`.gitignore`） |
| `ghidra_out/` | Ghidra 12.2 專案（`project/wlo` `/aLogin.exe`）與反編譯輸出 | ❌（`.gitignore`） |

---

## 2. 網路協定與收發總入口（Dispatcher）

### 封包層 framing
- **TCP 埠號**：`127.0.0.1:6414`
- **加密**：線路上逐位元組 `XOR 0xAD`（由 `RCLibrary.dll` 的 `Client3` / `SocketClient` 處理）
- **封包頭**：`0xF4 0x44`（`ushort 17652`）＋ `ushort payloadLen` ＋ `[byte AC][byte Sub][payload...]`
- **組包工具**：`Tools.FromFormat("bbWb", ac, sub, ...)`（`server_src/wlo.pserver.core/System/Tools.cs`）、`new SendPacket(17652)`，或領域封包 Builder（`server_src/wlo.pserver.core/Network/Packets/`：`MissionPackets`、`TentPackets`、`PetPackets`）

### Server 端入口
1. **監聽與連線**：`server_src/WonderlandPrivateServer/Server/LoginServer.cs` 接受 TCP 連線，建立 `Player`（包裝 `SocketClient`）。
2. **封包分派**：`AC.GetAction(byte ac)`（`server_src/wlo.pserver.core/Network.ActionCodes/AC.cs`）依第一個位元組 `AC` 派發至 `Network.ActionCodes/AC*.cs` 或 `Wonderland_Private_Server.ActionCodes/AC*.cs` 的 `ProcessPkt(Player, RecievePacket)`。
3. **主迴圈 / 排程與共用啟動**：
   - `ServerBootstrap.cs`（`server_src/WonderlandPrivateServer/Server/ServerBootstrap.cs`）：統一初始化根節點，負責從 `Item.dat`（單一道具真值來源，`PhxItemDat.LoadItemDat` ＋ `ItemDatLoader`）與其餘 `.dat`/`eve.Emg` 載入靜態資料，並接線全部 11 個靜態委派；`Form1.cs` 與測試 `Harness.cs` 共用同一份 `ServerBootstrap.Initialize`。
   - `Form1.cs` 啟動 `LoginServer`、`WorldServer`、`TaskManager`，並呼叫 `ServerBootstrap.Initialize`。
   - `WorldServer.cs` 維護線上玩家、地圖管理（`GetMap` 建立 `GenericMap`）、登入完成（`AC 23/63`）、離線清理（`OnPlayerDisconnected`）。
   - `BattleManager.TickAll()` 與 `GenericMap.TickMobWandering()` 由背景計時迴圈驅動戰鬥回合與怪物巡邏。

### Client 端入口（`aLogin.exe`）
- **RECV 總分派（Server → Client）**：`0x006d1a50`
  - `MOV AL, byte ptr [AC + 0x006d1a75]`
  - `JMP dword ptr [EAX * 4 + 0x006d1b3d]`（預設忽略落點：`0x006e3362`）
- **SEND 總分派（Client → Server）**：`FUN_006b6200`（`0x006b6230`）
  - `MOV AL, byte ptr [AC + 0x006b6261]`
  - `JMP dword ptr [EAX * 4 + 0x006b6329]`（預設落點：`0x006d15cd`）
- **客戶端主畫面 / 互動迴圈**：`0x0088e3c4` → `0x006fb888`（對話/事件推進）、`0x006f857c`（傳送門與接近觸發）、`0x00802cb8`（滑鼠點擊物件 → `0x006f80dc` 送出 `AC 20, 1`）。

---

## 3. 資料庫存取層（MariaDB `wlo`）

| 類別 | 檔案 | 負責資料表 |
| :--- | :--- | :--- |
| `UserDataBase` | `server_src/wlo.pserver.core/DataBase/UserDataBase.cs` | `user`（帳號密碼驗證、不存在自動註冊且 `char_delete_code = password`、`character1ID`/`character2ID`、`IM`） |
| `CharacterDataBase` | `server_src/wlo.pserver.core/DataBase/CharacterDataBase*.cs`（依領域拆分為 `Schema` / `Tent` / `Pets` / `QuestSkills`）＋ `SchemaMigrator.cs` | `characters`、`stats`、`inventory`、`charactersextdata`、`charquest`、`charunlocks`、`charskills`、`charpets`、`chartent`、`chartentitems` |
| `GameDataBase` | `server_src/wlo.pserver.core/DataBase/GameDataBase.cs` | `charquest` / `charunlocks` 輔助與遊戲世界設定 |
