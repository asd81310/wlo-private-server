# Wonderland Online (WLO) 私服物品與系統百科總目錄

> 本百科全集以 `docs/data/items_01..05.json`、`server_src/data/mall.csv`、`MallBoxHelper.cs` 與 `AC71.cs` 為依據，並於 Wave 6B 完成清洗瘦身（自 3,560 件精簡為 **2,407** 件：合併 45 筆 `+1..+9` 強化變體裝備並移除測試／預備用／無來源佔位項），所有商店、採集與任務地點均採 **`繁中地名(MapID)`** 格式。

## 七冊百科總覽

| 分冊檔案 | 收錄規模 | 核心內容與文首速查表 |
| :--- | ---: | :--- |
| [01_equipment.md](./01_equipment.md) | 297 件 | 武器、防具、飾品全表（已合併 `+1~+4` 強化變體）+ **NPC 武器／防具商店速查表** |
| [02_materials_and_gathering.md](./02_materials_and_gathering.md) | 454 件 | 加工材料、礦木毛皮、載具全表 + **材料商店速查表** + **地圖採集座標表** |
| [03_crafting_and_furniture.md](./03_crafting_and_furniture.md) | 207 件 | 帳篷、製作工具、生產設備與家具全表（含工作台完整合成配方 `Compound2.dat`） |
| [04_consumables_and_vehicles.md](./04_consumables_and_vehicles.md) | 722 件 | 料理、藥草、消耗品、水類、魔晶石與任務道具全表 + **食品雜貨商店表** + **食材採集座標** |
| [05_mall_and_playground.md](./05_mall_and_playground.md) | 727 件 | **完整 `mall.csv`（106 項）商城售價表** + **`遊樂場(11094)` 機台獎池（`AC71.cs`）** + 有效商城／福袋／功能道具 |
| [06_alchemy_guide.md](./06_alchemy_guide.md) | 1,352 規則 / 1,394 產出 | **鍊金術系統公式**（技能階級／鍊金百科／多材加成）+ **`Compound.dat` 2 物／3 物全配方反查表** + 全伺服器可鍊金產出物清單 |
| [07_luckybag_equipment.md](./07_luckybag_equipment.md) | 560 裝備 / 421 福袋 | **期間限定福袋／禮盒武器、防具、翅膀與時裝總表**（含基礎屬性、爆擊效果與來源福袋雙向反查） |
| **基礎物品合計** | **2,407 件** | **清洗後有效道具 + 鍊金全配方 + 期間限定福袋裝備完整收錄** |

## 使用方式與檢索建議

1. **依 `ItemID` 或中文名稱搜尋**：每件道具皆附唯一 `ItemID`、等級／階級、買價與完整來源（商店、採集、製作配方、掉寶、任務、商城）；可強化裝備已整併為單一基底條目並標註強化範圍。
2. **搭配 GM Web 後台即時查詢與發放**：開啟本機 GM Web 工具（`http://127.0.0.1:8088/` →「**道具百科**」分頁），即可即時搜尋本目錄所有道具並一鍵發送給當前角色。
3. **搭配任務攻略查閱**：若需確認某項道具對應的任務流程與 NPC 座標，請參閱 [全任務與轉生攻略總目錄](../walkthrough/README.md)。
