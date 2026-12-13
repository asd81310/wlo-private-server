#!/usr/bin/env python3
"""
Generate docs/items/06_alchemy_guide.md directly from server Data/Compound.dat and Data/Item.dat
using the exact decoding and filtering logic of CompoundDatLoader.cs & ItemDatLoader.cs.
"""
import os
import struct
import sys
from collections import defaultdict

ROOT = os.path.dirname(os.path.dirname(os.path.abspath(__file__)))
DATA_DIR = os.path.join(ROOT, "server", "Data")
OUT_MD = os.path.join(ROOT, "docs", "items", "06_alchemy_guide.md")

TYPE_NAMES = {
    1: "刀類武器",
    2: "劍類武器",
    3: "矛戟武器",
    4: "弓類武器",
    5: "法杖武器",
    6: "爪類武器",
    8: "斧類武器",
    9: "槌棒武器",
    10: "扇類武器",
    11: "火槍／火器",
    12: "衣服／鎧甲",
    13: "頭飾／頭盔",
    14: "護手／手套",
    15: "鞋子／靴子",
    16: "飾品",
    17: "武器禮盒",
    20: "糖果／點心",
    21: "任務／特殊道具",
    23: "料理／食物",
    24: "藥水／毒藥",
    25: "消耗／功能道具",
    26: "活動禮盒",
    27: "帳篷",
    28: "加工零件／半成品",
    29: "製作工具／設備",
    30: "家具／裝潢",
    31: "花卉／植物",
    32: "農作／食材",
    33: "礦物／金屬",
    34: "岩石／石材",
    35: "黏土／陶土",
    36: "木材",
    37: "羽毛／毛皮／雜材",
    40: "兌換卡",
    41: "福袋／禮盒",
    42: "載具／吊床",
    52: "魔晶石／結晶",
}


def type_label(t):
    name = TYPE_NAMES.get(t)
    return "%s(T%d)" % (name, t) if name else "物種%d(T%d)" % (t, t)


def load_items_exact(data_dir):
    """Load Item.dat using exact byte/word decoding from ItemDatLoader.cs."""
    path = os.path.join(data_dir, "Item.dat")
    with open(path, "rb") as f:
        data = f.read()

    def dec_b(raw, off):
        return ((raw[off] ^ 154) - 9) & 0xFF

    def dec_w(raw, off):
        return ((struct.unpack_from("<H", raw, off)[0] ^ 61379) - 9) & 0xFFFF

    rec_size = 451
    items = {}
    for idx in range(1, len(data) // rec_size):
        raw = data[idx * rec_size : (idx + 1) * rec_size]
        nlen = raw[0]
        if nlen > 14:
            continue
        iid = dec_w(raw, 16)
        if iid == 0 or iid in items:
            continue
        name = raw[1:15][::-1][:nlen].decode("big5", "replace").strip()
        itype = dec_b(raw, 15)
        rank = dec_b(raw, 45)
        wear_at = dec_b(raw, 46)
        eq_lv = dec_b(raw, 113)
        is_unreleased = dec_b(raw, 112) != 0
        flags = dec_w(raw, 123)
        is_non_comp = (flags & 0x0008) != 0
        excl_npc = dec_w(raw, 413)
        is_comp_out = (
            iid != 0
            and rank > 0
            and bool(name)
            and not is_unreleased
            and not is_non_comp
            and excl_npc == 0
            and ("未開" not in name)
            and ("預備" not in name)
        )
        items[iid] = {
            "id": iid,
            "name": name,
            "type": itype,
            "rank": rank,
            "wear_at": wear_at,
            "eq_lv": eq_lv,
            "is_unreleased": is_unreleased,
            "is_non_comp": is_non_comp,
            "excl_npc": excl_npc,
            "is_comp_out": is_comp_out,
        }
    return items


def load_compound_dat(path):
    """Exact match to CompoundDatLoader.cs (8B/record)."""
    with open(path, "rb") as f:
        data = f.read()

    def dec_b(b):
        return ((b ^ 0xD3) - 3) & 0xFF

    two_by_out = defaultdict(set)    # outType -> set of (t1, t2) sorted
    three_by_out = defaultdict(set)  # outType -> set of (t1, t2, t3) sorted
    two_count = 0
    three_count = 0

    for off in range(8, len(data) - 7, 8):
        out_raw = (((data[off] | (data[off + 1] << 8)) ^ 0xFBBC) - 3) & 0xFFFF
        if out_raw == 0 or out_raw > 255:
            continue
        out_t = out_raw
        t1 = dec_b(data[off + 2])
        t2 = dec_b(data[off + 3])
        t3 = dec_b(data[off + 4])
        mode = dec_b(data[off + 7])
        if mode == 0 or t3 == 0:
            if t1 == 0 or t2 == 0:
                continue
            pair = tuple(sorted((t1, t2)))
            two_by_out[out_t].add(pair)
            two_count += 1
        else:
            if t1 == 0 or t2 == 0 or t3 == 0:
                continue
            tri = tuple(sorted((t1, t2, t3)))
            three_by_out[out_t].add(tri)
            three_count += 1

    return two_by_out, three_by_out, two_count, three_count


def main():
    items = load_items_exact(DATA_DIR)
    comp_path = os.path.join(DATA_DIR, "Compound.dat")
    two_by_out, three_by_out, two_raw, three_raw = load_compound_dat(comp_path)

    comp_pool_by_type = defaultdict(list)
    for it in items.values():
        if it["is_comp_out"]:
            comp_pool_by_type[it["type"]].append(it)
    for t in comp_pool_by_type:
        comp_pool_by_type[t].sort(key=lambda x: (x["rank"], x["id"]))

    total_comp_items = sum(len(v) for v in comp_pool_by_type.values())
    total_two_unique = sum(len(v) for v in two_by_out.values())
    total_three_unique = sum(len(v) for v in three_by_out.values())

    all_types_in_rules = sorted(
        set(two_by_out.keys())
        | set(three_by_out.keys())
        | {t for pairs in two_by_out.values() for p in pairs for t in p}
        | {t for tris in three_by_out.values() for tr in tris for t in tr}
    )

    lines = []
    lines.append("# 鍊金術系統與全配方導覽（Compound.dat）")
    lines.append("")
    lines.append(
        "> 本冊由伺服器實裝之 `Compound.dat`（**%d** 條 2 物規則 + **%d** 條 3 物規則）與 `Item.dat` 合法可鍊金產出池（**%d** 件，嚴格對應 `ItemDatLoader.IsCompoundableOutput`：`+112 == 0` 且 `+123 & 0x0008 == 0` 且 `ExclusiveNpcID == 0`）自動匯出，與現行伺服器 `CompoundDatLoader.cs` / `AC23.cs` 邏輯 100%% 一致。"
        % (total_two_unique, total_three_unique, total_comp_items)
    )
    lines.append("")
    lines.append("---")
    lines.append("")
    lines.append("## 1. 鍊金術規則、技能階級與觸媒公式")
    lines.append("")
    lines.append("### 1.1 鍊金技能階級表")
    lines.append("")
    lines.append("| 鍊金技能階級 | 技能 ID | 最高可合出物等（Rank 上限） | 跳階偏移範圍 | 基礎降階失敗率 | 熟練度經驗（非降階） |")
    lines.append("| :--- | :---: | :--- | :---: | :--- | :---: |")
    lines.append("| 未學鍊金術（Tier 0） | - | `10` | `[-2, +1]` | `25%` | - |")
    lines.append("| 初階鍊金術（Tier 1） | `15997` | `14 + skillLv / 3`（Lv30 最高 `24`） | `[-1, +2]` | `max(8%, 18% - skillLv / 3)` | 成功 `+5`／大成功 `+8` |")
    lines.append("| 中階鍊金術（Tier 2） | `15998` | `22 + skillLv / 3`（Lv30 最高 `32`） | `[-1, +3]` | `max(4%, 12% - skillLv / 4)` | 成功 `+5`／大成功 `+8` |")
    lines.append("| 高階鍊金術（Tier 3） | `15999` | `30 + skillLv / 2`（Lv30 最高 `45`） | `[0, +4]` | `max(0%, 6% - skillLv / 5)` | 成功 `+5`／大成功 `+8` |")
    lines.append("")
    lines.append("### 1.2 鍊金百科觸媒與多材投入加成")
    lines.append("")
    lines.append("| 觸媒／材料件數 | ItemID | 物等上限加成 | 跳階偏移加成 | 降階失敗率調整 | 備註 |")
    lines.append("| :--- | :---: | :---: | :---: | :---: | :--- |")
    lines.append("| 鍊金百科一 | `34009` | `+4` | 上限 `+1` | `-8%` | 單次鍊金最多投入 1 本，不計入一般材料件數 |")
    lines.append("| 鍊金百科二 | `34010` | `+8` | 上限 `+2`、下限 `+1` | `-16%` | 單次鍊金最多投入 1 本，不計入一般材料件數 |")
    lines.append("| 鍊金百科三 | `34011` | `+12` | 上限 `+3`、下限 `>= 0` | **歸 `0%`（防降階）** | 單次鍊金最多投入 1 本，不計入一般材料件數 |")
    lines.append("| 鍊金百科四 | `34012` | `+16` | 上限 `+4`、下限 `>= 0` | **歸 `0%`（防降階）** | 單次鍊金最多投入 1 本，不計入一般材料件數 |")
    lines.append("| 投入 4 件一般材料 | - | - | `15%` 機率額外 `+1` | `-3%` | 優先掃描所有不重複 3 物組合，無命中再掃描 2 物組合 |")
    lines.append("| 投入 5 件一般材料 | - | - | `30%` 機率額外 `+1` | `-6%` | 優先掃描所有不重複 3 物組合，無命中再掃描 2 物組合 |")
    lines.append("")
    lines.append("### 1.3 特殊 2 物合成（優先於一般鍊金）")
    lines.append("")
    lines.append("- **寶石鑲嵌**：任一可裝備武器／防具 + 魔晶石／鑽石（`Type=52/54`）→ 將寶石鑲嵌至裝備。")
    lines.append("- **寶石拆卸**：已鑲嵌裝備 + `拆卸小鉗子(34155)` → 拆下寶石歸還背包。")
    lines.append("- **裝備鍛造強化**：裝備 + 鍛造卷（如 `34238` 等）→ 提升裝備鍛造等級（`Forge`）。")
    lines.append("")
    lines.append("---")
    lines.append("")
    lines.append("## 2. 物種分類速查表（Item Type）")
    lines.append("")
    lines.append("| Type | 物種名稱 | 可鍊金產出數 | 可產出物等範圍 | 代表物品（低階 → 高階） |")
    lines.append("| :---: | :--- | ---: | :---: | :--- |")
    for t in all_types_in_rules:
        pool = comp_pool_by_type.get(t, [])
        if pool:
            rmin, rmax = pool[0]["rank"], pool[-1]["rank"]
            samples = [pool[0]["name"]]
            if len(pool) >= 3:
                samples.append(pool[len(pool) // 2]["name"])
            if len(pool) >= 2:
                samples.append(pool[-1]["name"])
            sample_str = " → ".join(samples)
            lines.append("| `%d` | %s | %d | `%d ~ %d` | %s |" % (t, TYPE_NAMES.get(t, "物種%d" % t), len(pool), rmin, rmax, sample_str))
        else:
            all_t = [it for it in items.values() if it["type"] == t and it["name"] and "未開" not in it["name"] and "預備" not in it["name"]]
            sample_str = "、".join(x["name"] for x in sorted(all_t, key=lambda z: z["id"])[:3]) if all_t else "（僅作材料／無可鍊金產出）"
            lines.append("| `%d` | %s | 0 | - | %s |" % (t, TYPE_NAMES.get(t, "物種%d" % t), sample_str))
    lines.append("")
    lines.append("---")
    lines.append("")
    lines.append("## 3. 2 物鍊金配方總表（依產出物種反查，共 %d 條）" % total_two_unique)
    lines.append("")
    lines.append("> 投入 2 件符合下列「物種 A + 物種 B」的裝備或材料（可附帶 1 本鍊金百科），即可依平均物等與技能上限合出對應產出物種之合法物品。")
    lines.append("")
    lines.append("| 產出物種 | 可產出件數 | 2 物投入組合（物種 A + 物種 B） |")
    lines.append("| :--- | ---: | :--- |")
    for out_t in sorted(two_by_out.keys()):
        pool_cnt = len(comp_pool_by_type.get(out_t, []))
        pairs = sorted(two_by_out[out_t])
        pair_strs = ["`%s + %s`" % (type_label(a), type_label(b)) for a, b in pairs]
        lines.append("| **%s** | %d | %s |" % (type_label(out_t), pool_cnt, "、".join(pair_strs)))
    lines.append("")
    lines.append("---")
    lines.append("")
    lines.append("## 4. 3 物鍊金配方總表（依產出物種反查，共 %d 條）" % total_three_unique)
    lines.append("")
    lines.append("> 投入 3～5 件一般材料時，伺服器會優先掃描所有不重複 3 物組合；若命中多條規則，會將可產出物種聯集去重後隨機抽選其一。")
    lines.append("")
    for out_t in sorted(three_by_out.keys()):
        tris = sorted(three_by_out[out_t])
        pool_cnt = len(comp_pool_by_type.get(out_t, []))
        lines.append("### 產出：%s（可產出 %d 件／%d 條 3 物配方）" % (type_label(out_t), pool_cnt, len(tris)))
        lines.append("")
        tri_strs = ["`%s + %s + %s`" % (type_label(a), type_label(b), type_label(c)) for a, b, c in tris]
        # Group into readable bullet lines of 4 per line
        for i in range(0, len(tri_strs), 4):
            lines.append("- " + " ｜ ".join(tri_strs[i : i + 4]))
        lines.append("")

    lines.append("---")
    lines.append("")
    lines.append("## 5. 全伺服器合法可鍊金產出物清單（共 %d 件，依物種與物等排序）" % total_comp_items)
    lines.append("")
    lines.append("> 以下清單與 `ItemDatLoader.GetCompoundableByTypeAndRankRange` 完全一致，已自動排除未開物、不可鍊金物（`flags & 0x0008`）、點商專屬裝與夥伴專用裝。")
    lines.append("")
    for t in sorted(comp_pool_by_type.keys()):
        pool = comp_pool_by_type[t]
        lines.append("### %s（%d 件，物等 %d ~ %d）" % (type_label(t), len(pool), pool[0]["rank"], pool[-1]["rank"]))
        lines.append("")
        lines.append("| 物等(Rank) | ItemID | 物品名稱 | 裝備等級 |")
        lines.append("| :---: | :---: | :--- | :---: |")
        for it in pool:
            eq_str = str(it["eq_lv"]) if it["eq_lv"] > 0 else "-"
            lines.append("| `%d` | `%d` | %s | %s |" % (it["rank"], it["id"], it["name"], eq_str))
        lines.append("")

    os.makedirs(os.path.dirname(OUT_MD), exist_ok=True)
    with open(OUT_MD, "w", encoding="utf-8", newline="\n") as f:
        f.write("\n".join(lines))
    print("Wrote %s (%d lines, %d 2-item rules, %d 3-item rules, %d compoundable items)" % (
        OUT_MD, len(lines), total_two_unique, total_three_unique, total_comp_items
    ))


if __name__ == "__main__":
    main()
