#!/usr/bin/env python3
"""
Export 5 categorized Item Catalog JSONs under docs/data/items_*.json
using exact verified parsers matching wlo_inspect.py & SceneData.Dat:
  - SceneData.Dat (official Traditional Chinese Map Names)
  - Item.dat (id, name, type, rank, wear_at, level, buy, sell, desc)
  - Npc.dat (monster drops)
  - Compound2.dat (workbench crafting recipes)
  - eve.Emg sec[3] (ground pickups / gathering), sec[7] (NPC shops), sec[4] (quest rewards)
  - server_src/data/mall.csv (Point Mall IM items)
"""
import csv
import json
import os
import struct
import sys

ROOT = os.path.dirname(os.path.dirname(os.path.abspath(__file__)))
sys.path.insert(0, os.path.join(ROOT, "tools"))
import wlo_inspect as w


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

    # First pass: read sec[6] warps so indoor maps get "ParentTown・ShopName(id)" labels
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
                wcnt = w.u16(d, wp); wp += 2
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

    shop_maps = {}     # itemId -> set("MapName(id)")
    ground_spots = {}  # itemId -> list of "MapName(id)(x,y)"
    quest_maps = {}    # itemId -> set("MapName(id)")

    for mid, base, datalen in entries:
        if datalen < 44 or base + datalen > len(d):
            continue
        tail = base + datalen - 44
        sec = [w.u32(d, tail + i * 4) for i in range(10)]
        mlabel = mname(mid)

        # sec[3]: ground items (EXACT wlo_inspect.py offsets!)
        if sec[3] != 0:
            try:
                gp = base + sec[3]
                gcnt = w.u16(d, gp)
                gp += 2
                for _ in range(gcnt):
                    gp += 23  # cid(2) + 21
                    x = w.u32(d, gp)
                    y = w.u32(d, gp + 4)
                    gp += 8
                    n2 = d[gp]
                    gp += 1 + n2
                    n3 = d[gp]
                    gp += 1 + n3 + 1
                    item_id = w.u32(d, gp)
                    gp += 11  # 7 + respawn(2) + 2? wlo_inspect uses +7, u16(respawn), +4 => total +11 after item_id? Wait: u32 reads 4 bytes, wlo_inspect does gp += 7 then gp += 4 => total +11!
                    if 0 < item_id < 65536:
                        lst = ground_spots.setdefault(item_id, [])
                        spot = "%s(%d,%d)" % (mlabel, x, y)
                        if len(lst) < 6 and spot not in lst:
                            lst.append(spot)
            except Exception:
                pass

        # sec[4]: events (quest rewards: dp=1 d1=1 positive delta -> d3; dp=1 d1=11 -> d2)
        if sec[4] != 0:
            try:
                events = w._parse_event_list(d, base + sec[4])
                for ev in events:
                    for sub in ev["subs"]:
                        for ss in sub["items"]:
                            dp, d1, d2, d3, d4 = ss["dp"], ss["d1"], ss["d2"], ss["d3"], ss["d4"]
                            if dp == 1 and d1 == 1 and d3 > 0:
                                signed_d4 = d4 - 65536 if d4 >= 32768 else d4
                                delta = signed_d4 >> 8
                                if delta == 0:
                                    delta = d2 if 0 < d2 <= 99 else 1
                                if delta > 0:
                                    quest_maps.setdefault(d3, set()).add(mlabel)
                            elif dp == 1 and d1 == 11 and d2 > 0:
                                quest_maps.setdefault(d2, set()).add(mlabel)
            except Exception:
                pass

        # sec[7]: NPC shops (EXACT EveEventLoader.LoadShops offsets; only kind >= 2 are real shops, kind < 2 are dialog menus!)
        if sec[7] != 0:
            try:
                sp = base + sec[7]
                scnt = w.u16(d, sp)
                sp += 2
                for _ in range(scnt):
                    sp += 22  # cid(2) + name(20)
                    kind = d[sp]
                    sp += 3   # kind(1) + unk(2)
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


def classify_item(it, is_mall, is_crafted_furniture):
    t = it["type"]
    wear = it["wear_at"]
    if is_mall or t in (17, 25, 26, 41):
        return "mall"
    if wear in (1, 2, 3, 4, 5, 6) or t in (1, 2, 3, 4, 5, 6, 7, 8, 9, 10, 11, 12, 13, 14, 15, 16):
        return "equipment"
    if t in (27, 29, 30) or is_crafted_furniture:
        return "crafting"
    if t in (28, 31, 33, 34, 35, 36, 37, 38, 39, 40, 42, 43, 44, 45):
        return "materials"
    return "consumables"


def main():
    data_dir = os.path.join(ROOT, "server", "Data")
    scenes = load_scenes(data_dir)
    items = w.load_items(data_dir)
    npcs = w.load_npcs(data_dir)
    recipes = w.load_recipes(data_dir)
    shop_maps, ground_spots, quest_maps = parse_eve_item_sources(data_dir, scenes)
    mall = load_mall_csv()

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

    buckets = {
        "equipment": [],
        "materials": [],
        "crafting": [],
        "consumables": [],
        "mall": [],
    }

    for iid, it in sorted(items.items()):
        name = it["name"].strip()
        if not name or "(未)" in name or "問號" in name:
            if iid not in mall and iid not in craft_by_out:
                continue

        rec = {
            "id": iid,
            "name": name,
            "type": it["type"],
            "lv": it["level"],
            "rank": it["rank"],
        }
        if it["wear_at"]:
            rec["wear"] = it["wear_at"]
        if it["buy"]:
            rec["buy"] = it["buy"]
        if it["desc"]:
            rec["desc"] = it["desc"][:80]

        has_source = False
        if iid in mall:
            rec["mall"] = mall[iid]
            has_source = True
        if iid in shop_maps:
            rec["shops"] = sorted(shop_maps[iid])[:8]
            has_source = True
        if iid in ground_spots:
            rec["gather"] = ground_spots[iid]
            has_source = True
        if iid in mob_drops:
            rec["drops"] = mob_drops[iid]
            has_source = True
        if iid in craft_by_out:
            rec["craft"] = craft_by_out[iid]
            has_source = True
        if iid in quest_maps:
            rec["quests"] = sorted(quest_maps[iid])[:6]
            has_source = True

        if not has_source and it["type"] not in (17, 25, 26, 27, 29, 30, 41):
            continue

        is_cf = (iid in craft_by_out and it["type"] in (27, 29, 30))
        cat = classify_item(it, iid in mall, is_cf)
        buckets[cat].append(rec)

    out_dir = os.path.join(ROOT, "docs", "data")
    os.makedirs(out_dir, exist_ok=True)
    files = [
        ("items_01_equipment.json", "裝備與武器 (Equipment & Weapons)", buckets["equipment"]),
        ("items_02_materials.json", "材料與採集物 (Materials & Gathering)", buckets["materials"]),
        ("items_03_crafting_furniture.json", "工作台、工具與帳篷家具 (Crafting & Tent Furniture)", buckets["crafting"]),
        ("items_04_consumables_vehicles.json", "補給、載具、寶石與任務道具 (Consumables, Vehicles & Gems)", buckets["consumables"]),
        ("items_05_mall_playground.json", "點數商城、禮盒福袋與遊樂場 (Mall & Playground)", buckets["mall"]),
    ]
    for fname, title, lst in files:
        fpath = os.path.join(out_dir, fname)
        with open(fpath, "w", encoding="utf-8") as f:
            json.dump({"category": title, "count": len(lst), "items": lst}, f, ensure_ascii=False, separators=(",", ":"))
        print("Exported:", fname, "count:", len(lst), "bytes:", os.path.getsize(fpath))

    # Sanity check: Clay (黏土) & gather counts!
    gather_items = sum(1 for lst in buckets.values() for x in lst if "gather" in x)
    shop_items = sum(1 for lst in buckets.values() for x in lst if "shops" in x)
    print("Sanity: items with gather =", gather_items, "items with shops =", shop_items)
    for x in buckets["materials"]:
        if "黏土" in x["name"]:
            print("  Clay:", x["id"], x["name"], "shops=", x.get("shops"), "gather=", x.get("gather"), "drops=", x.get("drops"))


if __name__ == "__main__":
    main()
