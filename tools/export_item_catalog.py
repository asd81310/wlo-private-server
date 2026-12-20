#!/usr/bin/env python3
"""
Export 6 categorized, 2-level Item Catalog JSONs under docs/data/items_*.json
using exact verified parsers matching wlo_inspect.py, ItemDatLoader.cs, and server_src/:
  - SceneData.Dat (official Traditional Chinese Map Names)
  - Item.dat (id, name, type, rank, wear_at, special_status, status_type/up, buy, desc, is_unreleased)
  - Npc.dat (monster drops)
  - Compound2.dat (workbench crafting recipes)
  - eve.Emg sec[3] (ground pickups), sec[7] (NPC shops), sec[4] (quest rewards d1=1/8/10/11)
  - server_src/data/mall.csv (Point Mall IM items)
  - server_src/ C# sources: AC71.cs (arcade pools), MallBoxHelper.cs (boxes/bags/pills/tickets),
    AC80.cs (convenience store), QuestEventEngine.cs (30 gathering nodes), PetHelper.cs (partner weapons)
"""
import csv
import json
import os
import re
import struct
import sys

ROOT = os.path.dirname(os.path.dirname(os.path.abspath(__file__)))
sys.path.insert(0, os.path.join(ROOT, "tools"))
import wlo_inspect as w


STAT_NAMES = {
    207: "HP",
    208: "SP",
    210: "ATK",
    211: "DEF",
    214: "SPD",
    215: "MATK",
    216: "MDEF",
}

JUNK_NAME_KEYWORDS = (
    "(未)", "(未開)", "(未開放)", "(預備用)", "(預備?", "預備用", "(預)", "(備用)",
    "問號", "測試用", "(測)", "GM專用", "日本測試",
)

CUSTOM_ITEM_OVERRIDES = {
    61081: {
        "name": "極限魔導石",
        "stats": "混沌17~32階強化 (+102~+192)",
        "desc": "限已達16階(恆彩結晶)裝備使用，可強化至17~32階，失敗倒扣1階(最低16階)",
    },
    61082: {
        "name": "影極限魔導石",
        "stats": "混沌17~32階強化 (+102~+192)",
        "desc": "限已達16階(恆彩結晶)裝備使用，可強化至17~32階，失敗不倒扣",
    },
    61083: {
        "name": "真極限魔導石",
        "stats": "混沌17~32階強化 (+102~+192)",
        "desc": "限已達16階(恆彩結晶)裝備使用，100%成功率強化至17~32階",
    },
}

FORGE_ITEM_IDS = {
    30101, 34152, 34155, 34167, 34170, 34179, 34198,
    34238, 34239, 34243, 34244, 34245, 34246, 34247, 34477,
}

POTENTIAL_RESET_IDS = {
    34089, 34122, 34137, 34139, 34514,
    34269, 34289, 34350, 34351,
}

STORAGE_FUNC_FURNITURE_KEYWORDS = (
    "櫥櫃", "衣櫃", "衣櫥", "收納", "儲藏", "材料櫃", "置物", "冰箱", "浴桶", "淋浴", "溫泉",
    "車庫", "展示", "點唱機", "唱片", "寵物", "狗屋", "貓窩", "鳥籠", "飼料", "販賣機",
    "回收", "垃圾桶", "工作", "鍛鐵", "爐", "床", "沙發", "桌", "電腦", "瓦斯", "灑水",
)

PLUS_SUFFIX_RE = re.compile(r"^(.*?)[\+＋]([0-9０-９]{1,2})$")
FULL_TO_ASCII = str.maketrans("０１２３４５６７８９＋％", "0123456789+%")


def norm_text(s):
    return (s or "").translate(FULL_TO_ASCII)


def load_scenes(data_dir):
    path = w.resolve_data_file(data_dir, "SceneData.Dat")
    with open(path, "rb") as f:
        data = f.read()
    scenes = {}
    for i in range(1, len(data) // 131):
        rec = data[i * 131 : (i + 1) * 131]
        mid = ((struct.unpack_from("<H", rec, 0)[0] ^ 0xEA6C) - 9) & 0xFFFF
        nlen = min(rec[2], 20)
        name = rec[3:23][::-1][:nlen].decode("big5", "replace").strip()
        if mid > 0 and name:
            scenes[mid] = name
    return scenes


def parse_eve_item_sources(data_dir, scenes):
    path = w.resolve_data_file(data_dir, "eve.Emg")
    with open(path, "rb") as f:
        d = f.read()
    map_cnt = w.u32(d, 8)
    entries = []
    p = 12
    for _ in range(map_cnt):
        mid = w.u16(d, p)
        dataptr = w.u32(d, p + 4)
        datalen = w.u16(d, p + 8)
        p += 10
        entries.append((mid, dataptr, datalen))

    generic_prefixes = (
        "民宅", "民房", "小屋", "道具店", "道具屋", "武器店", "武器屋", "兵器店",
        "防具店", "雜貨店", "藥舖", "藥店", "旅館", "旅店", "客棧", "商店",
        "鐵匠", "村長家", "村民的家", "祭司的家", "教堂", "醫院",
        "活動中心", "國會大樓", "行政", "山洞", "洞穴", "樹洞", "密室", "地下",
        "二樓", "一樓", "帳篷", "飯店", "餐廳", "酒吧", "酒店", "書房", "房間", "屋內",
        "監牢", "地牢", "銀行",
    )
    map_labels = {}
    for mid, name in scenes.items():
        map_labels[mid] = "%s(%d)" % (name, mid)
    for mid, base, datalen in entries:
        if datalen < 44 or base + datalen > len(d):
            continue
        name = scenes.get(mid, "")
        if not name or not any(name.startswith(g) for g in generic_prefixes):
            continue
        tail = base + datalen - 44
        sec6 = w.u32(d, tail + 6 * 4)
        if sec6 != 0:
            try:
                wp = base + sec6
                wcnt = w.u16(d, wp)
                wp += 2
                for i in range(wcnt):
                    dst_map = w.u16(d, wp + i * 35 + 22)
                    parent = scenes.get(dst_map, "")
                    if parent and parent != name and not any(parent.startswith(g) for g in generic_prefixes):
                        map_labels[mid] = "%s・%s(%d)" % (parent, name, mid)
                        break
            except Exception:
                pass

    def mname(mid):
        return map_labels.get(mid, "Map %d" % mid)

    shop_maps = {}
    ground_spots = {}
    quest_maps = {}

    for mid, base, datalen in entries:
        if datalen < 44 or base + datalen > len(d):
            continue
        tail = base + datalen - 44
        sec = [w.u32(d, tail + i * 4) for i in range(10)]
        mlabel = mname(mid)

        # sec[3]: ground pickups
        if sec[3] != 0:
            try:
                gp = base + sec[3]
                gcnt = w.u16(d, gp)
                gp += 2
                for _ in range(gcnt):
                    gp += 23
                    x = w.u32(d, gp)
                    y = w.u32(d, gp + 4)
                    gp += 8
                    n2 = d[gp]
                    gp += 1 + n2
                    n3 = d[gp]
                    gp += 1 + n3 + 1
                    item_id = w.u32(d, gp)
                    gp += 11
                    if 0 < item_id < 65536:
                        lst = ground_spots.setdefault(item_id, [])
                        spot = "%s(%d,%d)" % (mlabel, x, y)
                        if len(lst) < 6 and spot not in lst:
                            lst.append(spot)
            except Exception:
                pass

        # sec[4]: events (dp=1 d1=1 positive delta -> d3; d1=8 d2=1 shrine lottery -> d3; d1=10/11 -> d2)
        if sec[4] != 0:
            try:
                events = w._parse_event_list(d, base + sec[4])
                for ev in events:
                    for sub in ev["subs"]:
                        for ss in sub["items"]:
                            dp, d1, d2, d3, d4 = ss["dp"], ss["d1"], ss["d2"], ss["d3"], ss["d4"]
                            if dp == 1 and d1 == 1 and d2 in (1, 7) and d3 > 0:
                                signed_d4 = d4 - 65536 if d4 >= 32768 else d4
                                delta = signed_d4 >> 8
                                if delta == 0:
                                    delta = 1
                                if delta > 0:
                                    quest_maps.setdefault(d3, set()).add(mlabel)
                            elif dp == 1 and d1 == 8 and d2 == 1 and d3 > 0:
                                quest_maps.setdefault(d3, set()).add(mlabel + "[摸彩]")
                            elif dp == 1 and d1 in (10, 11) and d2 > 0:
                                quest_maps.setdefault(d2, set()).add(mlabel)
            except Exception:
                pass

        # sec[7]: NPC shops
        if sec[7] != 0:
            try:
                sp = base + sec[7]
                scnt = w.u16(d, sp)
                sp += 2
                for _ in range(scnt):
                    sp += 22
                    kind = d[sp]
                    sp += 3
                    icnt = d[sp]
                    sp += 1
                    for _ in range(icnt):
                        slot = d[sp]
                        iid = w.u16(d, sp + 1)
                        sp += 5
                        if kind >= 2 and slot != 0 and iid != 0:
                            shop_maps.setdefault(iid, set()).add(mlabel)
            except Exception:
                pass

    return shop_maps, ground_spots, quest_maps


def load_mall_csv():
    path = os.path.join(ROOT, "server_src", "data", "mall.csv")
    mall = {}
    if not os.path.exists(path):
        return mall
    with open(path, "r", encoding="utf-8-sig") as f:
        reader = csv.reader(f)
        for row in reader:
            if not row or row[0].strip().startswith("#"):
                continue
            try:
                iid = int(row[0].strip())
                cnt = int(row[1].strip()) if len(row) > 1 else 1
                cost = int(row[2].strip()) if len(row) > 2 else 0
                cat = int(row[5].strip()) if len(row) > 5 else 0
                mall[iid] = {"costIM": cost, "qty": cnt, "cat": cat}
            except Exception:
                continue
    return mall


def scan_server_cs_sources(items):
    """Scan server_src/ C# tables for arcade, box/bag, convenience store, gathering & partner weapon sources."""
    arcade_sources = {}   # iid -> set(label)
    box_sources = {}      # iid -> set(label)
    gather_node_ids = set()
    partner_weapons = {}  # iid -> set(label)
    ac80_items = set()

    def read_cs(relpath):
        fp = os.path.join(ROOT, relpath)
        if not os.path.exists(fp):
            return ""
        with open(fp, "r", encoding="utf-8-sig", errors="replace") as f:
            return f.read()

    # 1. AC71.cs: Arcade machines (13 machines)
    ac71 = read_cs("server_src/WonderlandPrivateServer/Wonderland_Private_Server.ActionCodes/AC71.cs")
    for m in re.finditer(r"new\s+(?:ArcadePrize|WeightedReward|PrizeEntry|MachinePrize)\s*\(\s*(\d{4,5})\b", ac71):
        iid = int(m.group(1))
        if iid in items:
            arcade_sources.setdefault(iid, set()).add("遊樂場機台")
    # Also scan array/list literals of 5-digit item IDs in AC71.cs (e.g. 610xx, 620xx, 34xxx)
    for blk in re.finditer(r"(?:Pool|Prizes|Table|Items|Rewards)[^{;]{0,80}\{([^}]{10,4000})\}", ac71, re.S):
        for num in re.findall(r"\b([1-6]\d{4})\b", blk.group(1)):
            iid = int(num)
            if iid in items:
                arcade_sources.setdefault(iid, set()).add("遊樂場機台")

    # 2. MallBoxHelper.cs: fixed boxes & random bags
    mbh = read_cs("server_src/WonderlandPrivateServer/Server/MallBoxHelper.cs")
    for m in re.finditer(r"\{\s*(\d{4,5})\s*,\s*(?:new\s+ushort\[\]\s*\{([^}]+)\}|(\d{4,5}))", mbh):
        box_id = int(m.group(1))
        box_name = items[box_id]["name"] if box_id in items else str(box_id)
        if m.group(3):
            rid = int(m.group(3))
            if rid in items and box_id in items:
                box_sources.setdefault(rid, set()).add("%s(%d)" % (box_name, box_id))
        elif m.group(2):
            for num in re.findall(r"\b(\d{4,5})\b", m.group(2)):
                rid = int(num)
                if rid in items and box_id in items:
                    box_sources.setdefault(rid, set()).add("%s(%d)" % (box_name, box_id))
    for m in re.finditer(r"new\s+WeightedReward\s*\(\s*(\d{4,5})\b", mbh):
        rid = int(m.group(1))
        if rid in items:
            box_sources.setdefault(rid, set()).add("商城福袋")

    # 3. AC80.cs: Convenience Store point shop
    ac80 = read_cs("server_src/WonderlandPrivateServer/Wonderland_Private_Server.ActionCodes/AC80.cs")
    for m in re.finditer(r"new\s+\w+\s*\(\s*(?:\d+\s*,\s*)?(\d{4,5})\s*,", ac80):
        iid = int(m.group(1))
        if iid in items:
            ac80_items.add(iid)

    # 4. QuestEventEngine.cs: 30 gathering resource tables
    qee = read_cs("server_src/WonderlandPrivateServer/Server/QuestEventEngine.cs")
    m_gt = re.search(r"ResolveGatherResourceItem.*?^\t\t\}", qee, re.S | re.M)
    if m_gt:
        for num in re.findall(r"\b(\d{4,5})\b", m_gt.group(0)):
            iid = int(num)
            if iid in items:
                gather_node_ids.add(iid)

    # 5. PetHelper.cs: companion default exclusive equips
    ph = read_cs("server_src/WonderlandPrivateServer/Server/PetHelper.cs")
    for m in re.finditer(r"\{\s*(\d{4,5})\s*,\s*new\s+DefaultEquipInfo\s*\(\s*\d+\s*,\s*(\d{4,5})\s*\)", ph):
        iid = int(m.group(2))
        if iid in items:
            partner_weapons.setdefault(iid, set()).add("夥伴預設專武")

    return arcade_sources, box_sources, gather_node_ids, partner_weapons, ac80_items


def format_item_stats(it):
    """Build concise, human-readable stat & passive summary directly from Item.dat fields."""
    parts = []
    t = it["type"]
    rank = it["rank"]
    sp = it["special_status"]
    name = norm_text(it["name"])
    desc = norm_text(it["desc"])

    # 1. Direct StatusType0/1 & StatusUp0/1
    is_equip_or_gem = (it["wear_at"] in (1, 2, 3, 4, 5, 6) or t in range(1, 17) or t == 52)
    if is_equip_or_gem:
        for st_k, su_k in (("status_type0", "status_up0"), ("status_type1", "status_up1")):
            st = it.get(st_k, 0)
            su = it.get(su_k, 0)
            if st in STAT_NAMES and su > 0 and su != 100:
                val = su - 100
                sign = "+" if val > 0 else ""
                parts.append("%s%s%d" % (STAT_NAMES[st], sign, val))
            elif st == 250 and sp == 136 and su > 0:
                if su >= 100:
                    parts.append("好感100攻魔×2")
                else:
                    parts.append("好感100攻魔+%d%%" % su)
    elif t in (23, 32):
        for st_k, su_k in (("status_type0", "status_up0"), ("status_type1", "status_up1")):
            st = it.get(st_k, 0)
            su = it.get(su_k, 0)
            if st == 207 and su > 100:
                parts.append("回HP+%d" % (su - 100))
            elif st == 208 and su > 100:
                parts.append("回SP+%d" % (su - 100))

    # 2. Type 52 Gems / Colorful Diamonds
    if t == 52 and not parts and rank > 0:
        parts.append("鑲嵌全屬+%d" % (rank * 2))

    # 3. Type 54 Crit Diamonds
    if t == 54:
        m = re.search(r"(\d+)\s*%", name) or re.search(r"(\d+)\s*%", desc)
        if m:
            parts.append("鑲嵌爆擊+%s%%" % m.group(1))

    # 4. SpecialStatus / description passives (matching EquipmentPassiveHelper.cs)
    spec_parts = []
    if sp == 185 or "爆擊時造成的傷害大幅增加" in desc or "暴擊時造成的傷害大幅增加" in desc:
        spec_parts.append("高倍爆擊(3x)")
    if sp == 137 or (t in range(1, 17) and ("爆擊" in desc or "暴擊" in desc) and "爆擊鑽" not in desc):
        m = re.search(r"(\d+)\s*%\s*(?:的)?[爆暴]擊|[爆暴]擊率?\s*\+?(\d+)\s*%", desc)
        if m:
            pct = m.group(1) or m.group(2)
            spec_parts.append("爆擊+%s%%" % pct)
        elif sp == 137:
            spec_parts.append("爆擊+20%")
    if sp == 165 or "爆擊時造成的傷害微幅增加" in desc or "爆擊時造成的傷害略微增加" in desc:
        spec_parts.append("爆傷+15%")
    if sp in (145, 162, 186) or "抗封印" in desc:
        m = re.search(r"(\d+)\s*%\s*抗封印|抗封印\s*\+?(\d+)\s*%", desc)
        if m:
            pct = m.group(1) or m.group(2)
            spec_parts.append("抗封印+%s%%" % pct)
        elif sp == 145:
            spec_parts.append("抗封印+15%")
        else:
            spec_parts.append("抗封印")
    if sp == 138:
        spec_parts.append("風屬SPD加成")
    if sp == 127:
        spec_parts.append("經驗×1.5")
    if sp == 126:
        spec_parts.append("反擊35%")
    if sp == 117:
        spec_parts.append("吸塵器掉寶+25%")
    if sp == 133:
        spec_parts.append("掉寶+20%")
    if sp == 115:
        spec_parts.append("免扣經/好感")
    if sp == 116:
        spec_parts.append("逃跑+50%")
    if sp == 119:
        spec_parts.append("防射擊減傷")
    if sp == 122:
        spec_parts.append("夥伴不叛逃")
    if sp == 134:
        spec_parts.append("攻擊扣敵SP")
    if sp == 135:
        spec_parts.append("商店5折")
    if sp == 140:
        spec_parts.append("捕寵+25%/+10等")
    if sp == 160:
        spec_parts.append("反擊")
    if sp in (161, 177, 203):
        spec_parts.append("鍛造加爆擊")
    if sp == 172:
        spec_parts.append("鍛造加SPD")
    if sp == 182:
        spec_parts.append("鍛造加HP")
    if sp == 184:
        spec_parts.append("鍛造加全屬")
    if sp in (166, 188):
        spec_parts.append("火傷減免")
    if sp in (169, 189):
        spec_parts.append("水傷減免")
    if sp == 167:
        spec_parts.append("弓傷加成")
    if sp == 181:
        spec_parts.append("劍槍傷加成")
    if sp == 170:
        spec_parts.append("普攻減傷")
    if sp in (190, 193):
        spec_parts.append("傷害減免")
    if sp == 191:
        spec_parts.append("低血增傷")
    if sp == 202:
        spec_parts.append("免疫睡眠")

    all_parts = parts + [s for s in spec_parts if s not in parts]
    return " / ".join(all_parts)


def is_junk_item(it, has_explicit_source):
    if it["id"] in CUSTOM_ITEM_OVERRIDES:
        return False
    name = it["name"].strip()
    if not name:
        return True
    if any(k in name for k in JUNK_NAME_KEYWORDS):
        if not has_explicit_source:
            return True
    if it["is_unreleased"] and not has_explicit_source:
        return True
    return False


def classify_cat_and_sub(it, is_mall, is_crafted_furniture):
    iid = it["id"]
    t = it["type"]
    wear = it["wear_at"]
    sp = it["special_status"]
    name = it["name"]
    desc = it["desc"]

    # Cat 6: 鑲嵌與強化 (Gems, Crit Diamonds, Forge Scrolls, Potential & Rebirth Pills)
    if t == 52:
        return 6, "gem_stat"
    if t == 54:
        return 6, "gem_crit"
    if iid in FORGE_ITEM_IDS or "鍛造卷" in name or "鍛造捲" in name or "馬鞍強化" in name or "拆卸" in name and "鉗" in name:
        return 6, "forge_scroll"
    if iid in POTENTIAL_RESET_IDS or sp == 173 or "轉生丹" in name or "潛能" in name and "丸" in name or "洗點" in name or "遺忘" in name and ("卷" in name or "捲" in name) or "回點" in name or "重置寵卷" in name:
        return 6, "potential_reborn"

    # Cat 1: 裝備與武器 (Wear 1..6 or Type 1..16)
    if wear in (1, 2, 3, 4, 5, 6) or t in range(1, 17):
        if wear == 3 or t in (1, 2, 3, 4, 5, 6, 7, 8, 9, 10, 11):
            return 1, "weapon"
        if wear == 1 or t == 13:
            return 1, "head"
        if wear == 2 or t == 12:
            return 1, "body"
        if wear == 4 or t == 14:
            return 1, "hand"
        if wear == 5 or t == 15:
            return 1, "foot"
        return 1, "special"

    # Cat 3: 工具與帳篷家具
    if t in (27, 29):
        return 3, "tool"
    if t == 30 or is_crafted_furniture:
        if any(k in name for k in STORAGE_FUNC_FURNITURE_KEYWORDS):
            return 3, "storage_func"
        return 3, "decor"

    # Cat 2: 材料與採集物
    if t in (33, 34, 35, 53):
        return 2, "mineral"
    if t in (31, 36, 38):
        return 2, "wood_plant"
    if t == 37:
        return 2, "animal_part"
    if t in (28, 51):
        return 2, "component"

    # Cat 4: 補給、戰鬥、夥伴零食與載具
    if t == 39 or "膠囊" in name and ("船" in name or "車" in name or "機" in name or "艇" in name or "鴨" in name or "火箭" in name or "飛碟" in name or "馬車" in name):
        return 4, "vehicle"
    if t == 24:
        return 4, "battle"
    if t == 20 or "飯糰" in name or "果凍" in name and ("點頭" in name or "搖擺" in name or "滿足" in name or "開心" in name or "好感" in desc or "友好" in desc):
        return 4, "pet_snack"
    if t in (23, 32) or sp == 151 or "補血罐" in name or "補魔罐" in name or "填充瓶" in name:
        return 4, "heal"

    # Cat 5: 商城、福袋、兌換卡與輔助工具
    if t == 40:
        return 5, "exchange_card"
    if t in (17, 26, 41):
        return 5, "box_bag"
    if "兌換卷" in name or "兌換券" in name:
        return 5, "companion_ticket"
    if is_mall:
        return 5, "mall_direct"
    if t == 25:
        if any(k in name for k in ("聖水", "經驗", "菩薩", "拉麵", "竹蜻蜓", "定位", "晶片", "神行", "逃生", "時光", "延時", "碼錶", "練功", "接著劑", "扳手", "契約", "黏土", "調色盤", "幸運草", "代幣", "遙控")):
            return 5, "buff_tool"
        return 5, "buff_tool"

    # Remaining Type 21 / misc quest items
    return 4, "quest_misc"


def fold_plus_variants(records):
    """Fold +1..+10 / ＋１..＋１０ upgrade variants into base equipment items to avoid spam."""
    groups = {}
    passthrough = []
    for rec in records:
        m = PLUS_SUFFIX_RE.match(rec["name"])
        if m and m.group(1).strip():
            base_name = m.group(1).strip()
            tier_str = norm_text(m.group(2))
            tier = int(tier_str) if tier_str.isdigit() else 0
            if 1 <= tier <= 10:
                groups.setdefault(base_name, []).append((tier, rec))
                continue
        passthrough.append(rec)

    by_name = {}
    for rec in passthrough:
        by_name.setdefault(rec["name"], []).append(rec)

    extra_promoted = []
    for base_name, variants in sorted(groups.items()):
        variants.sort(key=lambda x: (x[0], x[1]["id"]))
        # Find matching base item (prefer same wear slot)
        v_wear = variants[0][1].get("wear", 0)
        base_rec = None
        if base_name in by_name:
            for cand in by_name[base_name]:
                if cand.get("wear", 0) == v_wear:
                    base_rec = cand
                    break
            if base_rec is None:
                base_rec = by_name[base_name][0]
        if base_rec is None:
            # Promote lowest +N variant as base record, stripping trailing +N
            base_rec = dict(variants[0][1])
            base_rec["name"] = base_name
            extra_promoted.append(base_rec)

        tiers = [v[0] for v in variants]
        ids = [v[1]["id"] for v in variants]
        lo, hi = min(tiers), max(tiers)
        if len(ids) <= 5:
            id_str = ", ".join(str(i) for i in ids)
        else:
            id_str = "%d..%d, 共%d階" % (ids[0], ids[-1], len(ids))
        pv = "+%d..+%d (ID %s)" % (lo, hi, id_str) if lo != hi else "+%d (ID %s)" % (lo, id_str)
        base_rec["plusVariants"] = pv

        # Merge any extra sources from variants into base_rec
        for _, vrec in variants:
            for k in ("shops", "quests", "drops", "arcade", "boxes"):
                if k in vrec:
                    cur = base_rec.setdefault(k, [])
                    for s in vrec[k]:
                        if s not in cur and len(cur) < 8:
                            cur.append(s)

    result = passthrough + extra_promoted
    result.sort(key=lambda x: x["id"])
    return result


def main():
    data_dir = os.path.join(ROOT, "server", "Data")
    scenes = load_scenes(data_dir)
    items = w.load_items(data_dir)
    npcs = w.load_npcs(data_dir)
    recipes = w.load_recipes(data_dir)
    shop_maps, ground_spots, quest_maps = parse_eve_item_sources(data_dir, scenes)
    mall = load_mall_csv()
    arcade_sources, box_sources, gather_node_ids, partner_weapons, ac80_items = scan_server_cs_sources(items)

    def iname(iid):
        it = items.get(iid)
        return it["name"] if it else str(iid)

    mob_drops = {}
    for nid, n in npcs.items():
        for iid in n["drops"]:
            lst = mob_drops.setdefault(iid, [])
            if len(lst) < 6:
                lst.append("%s(Lv%d)" % (n["name"], n["level"]))

    craft_by_out = {}
    for r in recipes:
        oid = r["output_id"]
        if oid not in craft_by_out:
            craft_by_out[oid] = {
                "tool": "%s(%d)" % (iname(r["tool_id"]), r["tool_id"]),
                "qty": r["output_qty"],
                "mats": ["%s(%d)x%d" % (iname(m), m, q) for m, q in r["materials"]],
            }

    buckets = {1: [], 2: [], 3: [], 4: [], 5: [], 6: []}

    for iid, it in sorted(items.items()):
        has_explicit = (
            iid in mall
            or iid in shop_maps
            or iid in ground_spots
            or iid in mob_drops
            or iid in craft_by_out
            or iid in quest_maps
            or iid in arcade_sources
            or iid in box_sources
            or iid in gather_node_ids
            or iid in partner_weapons
            or iid in ac80_items
        )
        if is_junk_item(it, has_explicit):
            continue

        t = it["type"]
        wear = it["wear_at"]
        is_equip = (wear in (1, 2, 3, 4, 5, 6) or t in range(1, 17))
        is_always_keep_type = t in (
            1, 2, 3, 4, 5, 6, 7, 8, 9, 10, 11, 12, 13, 14, 15, 16,
            17, 20, 23, 24, 25, 26, 27, 29, 30, 32, 39, 40, 41, 52, 54,
        )
        is_ticket_or_scroll = (
            t == 21 and (
                "兌換卷" in it["name"] or "兌換券" in it["name"]
                or "強化卷" in it["name"] or "鍛造" in it["name"]
                or "轉生" in it["name"] or "契約" in it["name"]
            )
        )
        if not has_explicit and not is_always_keep_type and not is_ticket_or_scroll:
            continue

        is_cf = (iid in craft_by_out and t in (27, 29, 30))
        cat, sub = classify_cat_and_sub(it, iid in mall, is_cf)

        name = it["name"].strip()
        desc = it["desc"].strip()
        stats_str = format_item_stats(it)
        override = CUSTOM_ITEM_OVERRIDES.get(iid)
        if override:
            name = override.get("name", name)
            desc = override.get("desc", desc)
            stats_str = override.get("stats", stats_str)
        is_pet_gear = (
            cat == 1 and (
                it["exclusive_npc"] > 0
                or it["special_status"] == 136
                or "馬鞍" in name
                or "胸針" in name
                or "夥伴" in desc
                or "寵物" in desc
                or "坐騎" in desc
                or iid in partner_weapons
            )
        )

        rec = {
            "id": iid,
            "name": name,
            "type": t,
            "sub": sub,
            "rank": it["rank"],
        }
        if is_equip and it["rank"] > 0:
            rec["reqLv"] = it["rank"] * 2
        if wear:
            rec["wear"] = wear
        if is_pet_gear:
            rec["petGear"] = 1
        if stats_str:
            rec["stats"] = stats_str
        if it["buy"]:
            rec["buy"] = it["buy"]
        if desc:
            rec["desc"] = desc[:100]

        if iid in mall:
            rec["mall"] = mall[iid]
        if iid in ac80_items:
            rec["ac80"] = 1
        if iid in shop_maps:
            rec["shops"] = sorted(shop_maps[iid])[:6]
        if iid in ground_spots:
            rec["gather"] = ground_spots[iid]
        if iid in gather_node_ids:
            rec.setdefault("gather", []).append("野外採集點(30處)")
        if iid in mob_drops:
            rec["drops"] = mob_drops[iid]
        if iid in craft_by_out:
            rec["craft"] = craft_by_out[iid]
        if iid in quest_maps:
            rec["quests"] = sorted(quest_maps[iid])[:6]
        if iid in arcade_sources:
            rec["arcade"] = sorted(arcade_sources[iid])
        if iid in box_sources:
            rec["boxes"] = sorted(box_sources[iid])[:4]
        if iid in partner_weapons:
            rec["partnerWpn"] = 1
        elif is_equip and not has_explicit and it["rank"] > 0:
            rec["alchemy"] = 1

        buckets[cat].append(rec)

    # Fold +1..+10 upgrade variants in Cat 1 (Equipment)
    buckets[1] = fold_plus_variants(buckets[1])

    out_dir = os.path.join(ROOT, "docs", "data")
    os.makedirs(out_dir, exist_ok=True)
    files = [
        ("items_01_equipment.json", "裝備與武器 (Equipment & Weapons)", buckets[1]),
        ("items_02_materials.json", "材料與採集物 (Materials & Gathering)", buckets[2]),
        ("items_03_crafting_furniture.json", "工作台、工具與帳篷家具 (Crafting & Tent Furniture)", buckets[3]),
        ("items_04_consumables_vehicles.json", "補給、戰鬥、零食與載具 (Consumables, Battle & Vehicles)", buckets[4]),
        ("items_05_mall_playground.json", "商城、禮盒福袋與兌換 (Mall, Boxes & Tickets)", buckets[5]),
        ("items_06_gems_enhance.json", "鑲嵌寶石、爆擊鑽與強化 (Gems, Crit Diamonds & Enhance)", buckets[6]),
    ]
    total_exported = 0
    for fname, title, lst in files:
        fpath = os.path.join(out_dir, fname)
        with open(fpath, "w", encoding="utf-8") as f:
            json.dump({"category": title, "count": len(lst), "items": lst}, f, ensure_ascii=False, separators=(",", ":"))
        total_exported += len(lst)
        sub_counts = {}
        for x in lst:
            sub_counts[x["sub"]] = sub_counts.get(x["sub"], 0) + 1
        print("Exported:", fname, "count:", len(lst), "bytes:", os.path.getsize(fpath), "subs:", sub_counts)

    print("TOTAL EXPORTED:", total_exported)
    # Sanity checks
    for check_id in (11101, 25207, 61019, 61022, 62000, 62011, 27003, 34477, 48019):
        found = [x for lst in buckets.values() for x in lst if x["id"] == check_id]
        if found:
            f0 = found[0]
            print("  CHECK [%d] %s sub=%s stats=%s plus=%s" % (f0["id"], f0["name"], f0["sub"], f0.get("stats", ""), f0.get("plusVariants", "")))
        else:
            print("  MISSING [%d]!" % check_id)


if __name__ == "__main__":
    main()
