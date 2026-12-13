#!/usr/bin/env python3
"""
Generate docs/items/07_luckybag_equipment.md from local server/Data/Item.dat:
Scans all released Type 17/25/26/41 lucky bags & gift boxes, extracts all
equipment/weapon/costume items (Type 1..16) referenced by their name or description,
and builds both:
  1. Equipment-first reverse lookup tables (by weapon/armor/accessory category, with stats & source bag IDs)
  2. Lucky-bag-first catalog (every equipment lucky bag and all gear it drops)
"""
import os
import re
import struct
from collections import defaultdict

ROOT = os.path.dirname(os.path.dirname(os.path.abspath(__file__)))
DATA_DIR = os.path.join(ROOT, "server", "Data")
OUT_MD = os.path.join(ROOT, "docs", "items", "07_luckybag_equipment.md")

EQUIP_TYPES = {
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
    16: "飾品／翅膀",
}

STAT_NAMES = {
    25: "HP",
    26: "SP",
    27: "INT",
    28: "STR",
    29: "CON",
    30: "AGI",
    33: "WIS",
    207: "MaxHP",
    208: "MaxSP",
    210: "ATK",
    211: "DEF",
    214: "SPD",
    215: "MATK",
    216: "MDEF",
}

NOISE_PREFIXES = ("超可愛的", "可愛的", "稀有的", "限量的", "帥氣的", "華麗的", "全新的", "實用的", "一個", "一件", "一把", "一頂", "一雙", "一只", "「", "『", "【", "[")


def load_items_full(data_dir):
    """Exact Item.dat parser matching ItemDatLoader.cs (451B/rec)."""
    path = os.path.join(data_dir, "Item.dat")
    with open(path, "rb") as f:
        data = f.read()

    def db(raw, off):
        return ((raw[off] ^ 154) - 9) & 0xFF

    def dw(raw, off):
        return ((struct.unpack_from("<H", raw, off)[0] ^ 61379) - 9) & 0xFFFF

    def dd(raw, off):
        return ((struct.unpack_from("<I", raw, off)[0] ^ 193000628) - 9) & 0xFFFFFFFF

    rec_size = 451
    items = {}
    for idx in range(1, len(data) // rec_size):
        raw = data[idx * rec_size : (idx + 1) * rec_size]
        nlen = raw[0]
        if nlen > 14:
            continue
        iid = dw(raw, 16)
        if iid == 0 or iid in items:
            continue
        name = raw[1:15][::-1][:nlen].decode("big5", "replace").strip()
        if not name or db(raw, 112) != 0 or "測試" in name or "(未)" in name or "未開" in name or "預備" in name:
            continue
        # Description at offset 146..400 (len byte at 146, reversed 254 bytes at 147..401)
        dlen = raw[146]
        desc = ""
        if 0 < dlen <= 254:
            desc = raw[147 : 147 + 254][::-1][:dlen].decode("big5", "replace").strip("\0").strip()

        st0 = dw(raw, 30)
        up0 = struct.unpack("<i", struct.pack("<I", dd(raw, 36)))[0] - 100
        st1 = dw(raw, 32)
        up1 = struct.unpack("<i", struct.pack("<I", dd(raw, 40)))[0] - 100

        items[iid] = {
            "id": iid,
            "name": name,
            "type": db(raw, 15),
            "rank": db(raw, 45),
            "wear": db(raw, 46),
            "eq_lv": db(raw, 113),
            "excl": dw(raw, 413),
            "st0": st0,
            "up0": up0,
            "st1": st1,
            "up1": up1,
            "desc": desc,
        }
    return items


def format_stats(it):
    parts = []
    for st, up in ((it["st0"], it["up0"]), (it["st1"], it["up1"])):
        if st > 0 and up != 0:
            sname = STAT_NAMES.get(st, "Stat%d" % st)
            parts.append("%s %+d" % (sname, up))
    return " / ".join(parts) if parts else "-"


def extract_equip_ids_from_bag(bag, equip_by_name, sorted_equip_names):
    """Extract all equipment ItemIDs referenced in a bag's name or description."""
    found = []
    seen = set()

    def add_id(eid):
        if eid not in seen:
            seen.add(eid)
            found.append(eid)

    name = bag["name"]
    desc = bag["desc"]

    # 1. Strip bag suffix from name
    for suf in ("驚喜包", "組合包", "禮盒", "福袋", "寶盒", "包"):
        if name.endswith(suf) and len(name) > len(suf):
            base = name[: -len(suf)].strip()
            if base in equip_by_name:
                add_id(equip_by_name[base])
            break

    # 2. Parse description segments after 獲得 / 內含 / 開出 / 抽中
    m = re.search(r"(?:獲得|內含|開出|抽中|得到)(.+)", desc)
    if m:
        seg = m.group(1)
        # Cut off trailing sentence after period/exclamation
        seg = re.split(r"[。！!（(]", seg)[0]
        # Split on enumeration separators
        tokens = re.split(r"[、，,與及和]|或者|或", seg)
        for tok in tokens:
            t = tok.strip()
            for np in NOISE_PREFIXES:
                if t.startswith(np):
                    t = t[len(np) :].strip()
            t = t.rstrip("」』】]等喔！")
            if not t or len(t) < 2 or t in ("道具", "實用道具", "各種道具", "神秘道具", "精美好禮"):
                continue
            if t in equip_by_name:
                add_id(equip_by_name[t])
            else:
                # Check longest substring match of a known equip name (>= 3 chars) inside this token
                for en in sorted_equip_names:
                    if len(en) >= 3 and en in t:
                        add_id(equip_by_name[en])
                        break

    return found


def main():
    items = load_items_full(DATA_DIR)

    # Index all equipment items (Type 1..16) by name (prefer highest rank / lowest id if duplicate)
    equip_by_name = {}
    for it in sorted(items.values(), key=lambda x: (x["id"])):
        if it["type"] in EQUIP_TYPES and len(it["name"]) >= 2:
            if it["name"] not in equip_by_name:
                equip_by_name[it["name"]] = it["id"]

    sorted_equip_names = sorted(equip_by_name.keys(), key=len, reverse=True)

    # Scan all bags/boxes (Type 17, 25, 26, 41)
    bag_to_equips = {}          # bagId -> list of equipId
    equip_to_bags = defaultdict(list)  # equipId -> list of bagId

    for it in sorted(items.values(), key=lambda x: x["id"]):
        t = it["type"]
        nm = it["name"]
        is_bag = (t in (17, 26, 41)) or (
            t == 25 and any(nm.endswith(s) for s in ("禮盒", "福袋", "寶盒", "驚喜包", "組合包"))
        )
        if not is_bag:
            continue
        eids = extract_equip_ids_from_bag(it, equip_by_name, sorted_equip_names)
        if eids:
            bag_to_equips[it["id"]] = eids
            for eid in eids:
                equip_to_bags[eid].append(it["id"])

    # Also find notable high-tier/crit/special equipment in Item.dat that has NO bag match? No, keep strictly bag-sourced!
    equips_by_type = defaultdict(list)
    for eid in sorted(equip_to_bags.keys()):
        it = items[eid]
        equips_by_type[it["type"]].append(it)
    for t in equips_by_type:
        equips_by_type[t].sort(key=lambda x: (x["rank"], x["id"]))

    total_equips = len(equip_to_bags)
    total_bags = len(bag_to_equips)

    lines = []
    lines.append("# 期間限定福袋與禮盒裝備總表（Item.dat 完整反查）")
    lines.append("")
    lines.append(
        "> 本冊直接解析伺服器 `Item.dat` 全部 `Type 17 / 25 / 26 / 41` 禮盒與福袋說明，完整反查出 **%d 件**可由福袋／禮盒開出的武器、防具、翅膀與時裝裝備（涵蓋 **%d 個**裝備類福袋與禮盒，例如 `12175 天使長槍 ← 56607 長槍福袋 / 56681 花羽長槍福袋`、`11166 惡魔之劍 ← 56019 魔劍福袋`）。"
        % (total_equips, total_bags)
    )
    lines.append("> 搭配內建 **GM Web 後台（`http://127.0.0.1:8088/` →「商城管理」或「道具發放」）**，可直接搜尋下列福袋 ID 動態上架至商城或發放體驗。")
    lines.append("")
    lines.append("---")
    lines.append("")
    lines.append("## 1. 各類福袋限定裝備統計總覽")
    lines.append("")
    lines.append("| 裝備分類 | 收錄件數 | 代表裝備（含來源福袋） |")
    lines.append("| :--- | ---: | :--- |")
    for t in sorted(EQUIP_TYPES.keys()):
        lst = equips_by_type.get(t, [])
        if not lst:
            continue
        samples = []
        for x in lst[:3]:
            b0 = items[equip_to_bags[x["id"]][0]]
            samples.append("%s(`%d` ← `%d` %s)" % (x["name"], x["id"], b0["id"], b0["name"]))
        lines.append("| %s | %d | %s |" % (EQUIP_TYPES[t], len(lst), "、".join(samples)))
    lines.append("| **合計** | **%d** | **涵蓋 %d 個裝備類福袋／禮盒** |" % (total_equips, total_bags))
    lines.append("")
    lines.append("---")
    lines.append("")
    lines.append("## 2. 福袋限定武器／裝備／時裝全表（依部位分類）")
    lines.append("")
    for t in sorted(EQUIP_TYPES.keys()):
        lst = equips_by_type.get(t, [])
        if not lst:
            continue
        lines.append("### %s（%d 件）" % (EQUIP_TYPES[t], len(lst)))
        lines.append("")
        lines.append("| ItemID | 裝備名稱 | 物等/等級 | 基礎屬性 | 來源福袋／禮盒 | 裝備說明 |")
        lines.append("| :---: | :--- | :---: | :--- | :--- | :--- |")
        for it in lst:
            lv_str = "R%d / Lv.%d" % (it["rank"], it["eq_lv"]) if it["eq_lv"] > 0 else "R%d" % it["rank"]
            bags_str = "、".join("`%d` %s" % (bid, items[bid]["name"]) for bid in equip_to_bags[it["id"]][:4])
            if len(equip_to_bags[it["id"]]) > 4:
                bags_str += " 等 %d 個" % len(equip_to_bags[it["id"]])
            desc_clean = it["desc"].replace("|", "｜").replace("\r", "").replace("\n", " ")[:60]
            lines.append("| `%d` | **%s** | %s | %s | %s | %s |" % (
                it["id"], it["name"], lv_str, format_stats(it), bags_str, desc_clean or "-"
            ))
        lines.append("")

    lines.append("---")
    lines.append("")
    lines.append("## 3. 裝備類福袋／禮盒反查清單（共 %d 個）" % total_bags)
    lines.append("")
    lines.append("| 福袋 ItemID | 福袋／禮盒名稱 | Type | 可開出之武器／裝備／時裝 | 原廠說明 |")
    lines.append("| :---: | :--- | :---: | :--- | :--- |")
    for bid in sorted(bag_to_equips.keys()):
        b = items[bid]
        eq_str = "、".join("`%d` %s" % (eid, items[eid]["name"]) for eid in bag_to_equips[bid])
        desc_clean = b["desc"].replace("|", "｜").replace("\r", "").replace("\n", " ")[:70]
        lines.append("| `%d` | **%s** | %d | %s | %s |" % (
            bid, b["name"], b["type"], eq_str, desc_clean or "-"
        ))
    lines.append("")

    os.makedirs(os.path.dirname(OUT_MD), exist_ok=True)
    with open(OUT_MD, "w", encoding="utf-8", newline="\n") as f:
        f.write("\n".join(lines))
    print("Wrote %s (%d lines, %d equipment items from %d bags)" % (OUT_MD, len(lines), total_equips, total_bags))


if __name__ == "__main__":
    main()
