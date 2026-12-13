#!/usr/bin/env python3
"""
Export 5 categorized Item Catalog JSONs under docs/data/items_*.json
with all verified acquisition sources:
  - Item.dat (id, name, type, rank, wear_at, level, buy, sell, desc)
  - Npc.dat (monster drops)
  - Compound2.dat (workbench crafting recipes)
  - eve.Emg sec[3] (ground pickups / gathering), sec[7] (NPC shops), sec[4] (quest rewards)
  - server_src/data/mall.csv (Point Mall IM items)
"""
import csv
import json
import os
import sys

ROOT = os.path.dirname(os.path.dirname(os.path.abspath(__file__)))
sys.path.insert(0, os.path.join(ROOT, "tools"))
import wlo_inspect as w


def parse_eve_item_sources(data_dir):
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

    shop_maps = {}     # itemId -> set(mapId)
    ground_spots = {}  # itemId -> list of "map(x,y)"
    quest_maps = {}    # itemId -> set(mapId)

    for mid, base, datalen in entries:
        if datalen < 44 or base + datalen > len(d):
            continue
        tail = base + datalen - 44
        sec = [w.u32(d, tail + i * 4) for i in range(10)]

        # sec[3]: ground items (gathering / pickups)
        if sec[3] != 0:
            try:
                gp = base + sec[3]
                gcnt = w.u16(d, gp); gp += 2
                for _ in range(gcnt):
                    gp += 25
                    x = w.u32(d, gp); y = w.u32(d, gp + 4); gp += 8
                    n2 = d[gp]; gp += 1 + n2
                    n3 = d[gp]; gp += 1 + n3 + 1
                    item_id = w.u32(d, gp); gp += 13
                    if 0 < item_id < 65536:
                        lst = ground_spots.setdefault(item_id, [])
                        if len(lst) < 6:
                            lst.append("%d(%d,%d)" % (mid, x, y))
            except Exception:
                pass

        # sec[4]: events (quest rewards dp=1 d1=1/11)
        if sec[4] != 0:
            try:
                events = w._parse_event_list(d, base + sec[4])
                for ev in events:
                    for sub in ev["subs"]:
                        for ss in sub["items"]:
                            if ss["dp"] == 1 and ss["d1"] in (1, 11) and ss["d3"] > 0:
                                quest_maps.setdefault(ss["d3"], set()).add(mid)
            except Exception:
                pass

        # sec[7]: NPC shops
        if sec[7] != 0:
            try:
                sp = base + sec[7]
                scnt = w.u16(d, sp); sp += 2
                for _ in range(scnt):
                    sp += 24
                    sp += 3
                    icnt = d[sp]; sp += 1
                    for _ in range(icnt):
                        slot = d[sp]
                        iid = w.u16(d, sp + 1)
                        sp += 5
                        if slot != 0 and iid != 0:
                            shop_maps.setdefault(iid, set()).add(mid)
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
    # 5: Mall / Boxes / Lucky Bags
    if is_mall or t in (17, 25, 26, 41):
        return "mall"
    # 1: Equipment & Weapons
    if wear in (1, 2, 3, 4, 5, 6) or t in (1, 2, 3, 4, 5, 6, 7, 8, 9, 10, 11, 12, 13, 14, 15, 16):
        return "equipment"
    # 3: Crafting tools, Workbenches, Tent & Furniture
    if t in (27, 29, 30) or is_crafted_furniture:
        return "crafting"
    # 2: Raw Materials & Gathering
    if t in (28, 31, 33, 34, 35, 36, 37, 38, 39, 40, 42, 43, 44, 45):
        return "materials"
    # 4: Consumables, Food, Quest Items, Vehicles, Gems, Misc
    return "consumables"


def main():
    data_dir = os.path.join(ROOT, "server", "Data")
    items = w.load_items(data_dir)
    npcs = w.load_npcs(data_dir)
    recipes = w.load_recipes(data_dir)
    shop_maps, ground_spots, quest_maps = parse_eve_item_sources(data_dir)
    mall = load_mall_csv()

    def iname(iid):
        it = items.get(iid)
        return it["name"] if it else str(iid)

    # Index monster drops: itemId -> list of "mobName(Lv.X)"
    mob_drops = {}
    for nid, n in npcs.items():
        for iid in n["drops"]:
            lst = mob_drops.setdefault(iid, [])
            if len(lst) < 6:
                lst.append("%s(Lv%d)" % (n["name"], n["level"]))

    # Index workbench crafting recipes: output_id -> recipe summary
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
            # Skip unimplemented placeholders unless sold in mall or crafted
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
            rec["shops"] = sorted(shop_maps[iid])[:6]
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

        # Keep items that have at least one acquisition source OR are in mall/craft/important categories
        if not has_source and it["type"] not in (17, 25, 26, 27, 29, 30, 41):
            continue

        is_cf = (iid in craft_by_out and it["type"] in (27, 29, 30))
        cat = classify_item(it, iid in mall, is_cf)
        buckets[cat].append(rec)

    out_dir = os.path.join(ROOT, "docs", "data")
    os.makedirs(out_dir, exist_ok=True)
    files = [
        ("items_01_equipment.json", "Equipment & Weapons", buckets["equipment"]),
        ("items_02_materials.json", "Materials & Gathering", buckets["materials"]),
        ("items_03_crafting_furniture.json", "Crafting Tools, Workbenches & Tent Furniture", buckets["crafting"]),
        ("items_04_consumables_vehicles.json", "Consumables, Food, Quest Items, Vehicles & Gems", buckets["consumables"]),
        ("items_05_mall_playground.json", "Point Mall, Boxes, Lucky Bags & Playground", buckets["mall"]),
    ]
    for fname, title, lst in files:
        fpath = os.path.join(out_dir, fname)
        with open(fpath, "w", encoding="utf-8") as f:
            json.dump({"category": title, "count": len(lst), "items": lst}, f, ensure_ascii=False, separators=(",", ":"))
        print("Exported:", fname, "count:", len(lst), "bytes:", os.path.getsize(fpath))


if __name__ == "__main__":
    main()
