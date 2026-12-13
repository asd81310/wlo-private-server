#!/usr/bin/env python3
"""
Export 4 regional Quest Catalog JSONs under docs/data/quests_part*.json
using exact verified parsers matching wlo_inspect.py & QuestEventEngine.cs:
  - SceneData.Dat (131B records, mapId = (u16(0) ^ 0xEA6C) - 9, Big5 name)
  - Mark.dat, Npc.dat, Item.dat, Skill.dat
  - eve.Emg sec[0] NPCs, sec[1] Doors, sec[4] Events, sec[6] Warps (35B)
"""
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


def parse_all_eve_maps(data_dir):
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

    maps = {}
    for mid, base, datalen in entries:
        if datalen < 44 or base + datalen > len(d):
            continue
        tail = base + datalen - 44
        sec = [w.u32(d, tail + i * 4) for i in range(10)]

        # sec[0]: NPCs (exact match to wlo_inspect.py)
        npcs = []
        try:
            np = base + sec[0]
            ncnt = w.u16(d, np)
            np += 2
            for _ in range(ncnt):
                cid = w.u16(d, np)
                np += 22
                np += 1  # btype
                x = w.u32(d, np)
                y = w.u32(d, np + 4)
                np += 8
                ecnt = d[np]
                np += 1
                evs = list(d[np : np + ecnt])
                np += ecnt
                excnt = d[np]
                np += 1 + excnt + 1
                npc_id = w.u16(d, np)
                np += 5
                np += 2  # move_type + pad
                n4 = d[np]
                np += 1 + n4 * 12 + 2
                np += 11  # wx(4) + wy(4) + 3 (exact match to wlo_inspect.py)
                n5 = d[np]
                np += 1 + n5 * 92 + 8
                npcs.append({"click_id": cid, "npc_id": npc_id, "x": x, "y": y, "ev": evs})
        except Exception:
            pass

        # sec[1]: Doors (exact match to wlo_inspect.py)
        doors = []
        if sec[1] != 0:
            try:
                dp = base + sec[1]
                dcnt = w.u16(d, dp)
                dp += 2
                for _ in range(dcnt):
                    cid = w.u16(d, dp)
                    dp += 23
                    x = w.u32(d, dp)
                    y = w.u32(d, dp + 4)
                    dp += 8
                    ecnt = d[dp]
                    dp += 1
                    evs = list(d[dp : dp + ecnt])
                    dp += ecnt
                    excnt = d[dp]
                    dp += 1 + excnt + 18
                    doors.append({"click_id": cid, "x": x, "y": y, "ev": evs})
            except Exception:
                pass

        # sec[4]: Events (exact match to wlo_inspect.py!)
        events = []
        if sec[4] != 0:
            try:
                events = w._parse_event_list(d, base + sec[4])
            except Exception:
                pass

        # sec[6]: Warps (35B records, exact match to wlo_inspect.py)
        warps = {}
        if sec[6] != 0:
            try:
                wp = base + sec[6]
                wcnt = w.u16(d, wp)
                wp += 2
                for i in range(wcnt):
                    rec_off = wp + i * 35
                    key = w.u16(d, rec_off)
                    dst_map = w.u16(d, rec_off + 22)
                    dst_x = w.u32(d, rec_off + 24)
                    dst_y = w.u32(d, rec_off + 28)
                    warps[key] = (dst_map, dst_x, dst_y)
            except Exception:
                pass

        maps[mid] = {"npcs": npcs, "doors": doors, "events": events, "warps": warps}
    return maps


def build_map_labels(scenes, maps):
    generic_prefixes = (
        "民宅", "民房", "小屋", "道具店", "道具屋", "武器店", "武器屋", "兵器店",
        "防具店", "雜貨店", "藥舖", "藥店", "旅館", "旅店", "客棧", "商店",
        "鐵匠", "村長家", "村民的家", "祭司的家", "教堂", "教堂內", "醫院",
        "活動中心", "國會大樓", "行政", "山洞", "洞穴", "樹洞", "密室", "地下",
        "二樓", "一樓", "帳篷", "飯店", "餐廳", "酒吧", "酒店", "書房", "房間", "屋內",
        "監牢", "地牢", "銀行",
    )
    labels = {}
    for mid, name in scenes.items():
        labels[mid] = "%s(%d)" % (name, mid)
    for mid, mdata in maps.items():
        name = scenes.get(mid, "")
        if not name:
            labels[mid] = "Map %d" % mid
            continue
        is_generic = any(name.startswith(g) or name == g for g in generic_prefixes)
        if is_generic:
            for dst_map, _, _ in mdata.get("warps", {}).values():
                parent = scenes.get(dst_map, "")
                if parent and parent != name and not any(parent.startswith(g) for g in generic_prefixes):
                    labels[mid] = "%s・%s(%d)" % (parent, name, mid)
                    break
    return labels


def main():
    data_dir = os.path.join(ROOT, "server", "Data")
    scenes = load_scenes(data_dir)
    items = w.load_items(data_dir)
    npcs = w.load_npcs(data_dir)
    marks = w.load_marks(data_dir)
    maps = parse_all_eve_maps(data_dir)
    map_labels = build_map_labels(scenes, maps)

    def mname(mid):
        return map_labels.get(mid, "Map %d" % mid)

    def iname(iid):
        it = items.get(iid)
        return ("%s(%d)" % (it["name"], iid)) if it else str(iid)

    def nname(nid):
        n = npcs.get(nid)
        return n["name"] if n else str(nid)

    quest_refs = {}
    companion_joins = []

    for mid, mdata in sorted(maps.items()):
        ev_to_sources = {}
        for npc in mdata["npcs"]:
            for ev_id in npc["ev"]:
                ev_to_sources.setdefault(ev_id, []).append({
                    "kind": "npc",
                    "click": npc["click_id"],
                    "npcId": npc["npc_id"],
                    "name": nname(npc["npc_id"]),
                    "x": npc["x"],
                    "y": npc["y"],
                })
        for door in mdata["doors"]:
            for ev_id in door["ev"]:
                ev_to_sources.setdefault(ev_id, []).append({
                    "kind": "door",
                    "click": door["click_id"],
                    "name": "門點#%d" % door["click_id"],
                    "x": door["x"],
                    "y": door["y"],
                })

        for ev in mdata["events"]:
            ev_id = ev["click_id"]
            sources = ev_to_sources.get(ev_id, [])
            touched_marks = set()
            give_items = []
            take_items = []
            req_items = []
            battles = []
            companions = []
            skills = []
            warps = []
            unhandled_dps = set()

            for sub in ev["subs"]:
                words = sub["words"]
                w0 = words[0] if len(words) > 0 else 0
                w1 = words[1] if len(words) > 1 else 0
                w2 = words[2] if len(words) > 2 else 0
                if w0 >= 10000 and w0 in marks:
                    touched_marks.add(w0)
                if w0 == 1 and w1 in (1, 2, 4) and w2 > 0:
                    req_items.append(iname(w2))

                for ss in sub["items"]:
                    dp = ss["dp"]
                    d1, d2, d3, d4 = ss["d1"], ss["d2"], ss["d3"], ss["d4"]
                    if dp == 5 and d1 in marks:
                        touched_marks.add(d1)
                    elif dp == 1 and d1 == 1 and d3 > 0:
                        # Signed hi-byte of d4 = delta (positive give, negative take)
                        signed_d4 = d4 - 65536 if d4 >= 32768 else d4
                        delta = signed_d4 >> 8
                        if delta == 0:
                            delta = d2 if 0 < d2 <= 99 else 1
                        if delta > 0:
                            give_items.append("%sx%d" % (iname(d3), delta))
                        elif delta < 0:
                            take_items.append("%sx%d" % (iname(d3), -delta))
                    elif dp == 1 and d1 == 11 and d2 > 0:
                        give_items.append(iname(d2))
                    elif dp == 1 and d1 == 3 and d2 in mdata["warps"]:
                        warps.append(mname(mdata["warps"][d2][0]))
                    elif dp == 3 and d1 == 1 and d2 > 0:
                        cname = nname(d2)
                        companions.append("%s(%d)" % (cname, d2))
                        companion_joins.append({
                            "map": mname(mid),
                            "mapId": mid,
                            "evId": ev_id,
                            "petNpcId": d2,
                            "petName": cname,
                            "sources": sources[:2],
                            "marks": sorted(touched_marks),
                        })
                    elif dp == 4:
                        battles.append("bg#%d" % d2)
                    elif dp == 14 and d1 > 0:
                        skills.append(d1)
                    elif dp in (11, 12, 13, 15, 16, 17):
                        unhandled_dps.add(dp)

            if touched_marks:
                rec = {
                    "map": mname(mid),
                    "mapId": mid,
                    "evId": ev_id,
                    "sources": sources[:3],
                }
                if req_items: rec["reqItems"] = sorted(set(req_items))[:6]
                if give_items: rec["giveItems"] = sorted(set(give_items))[:6]
                if take_items: rec["takeItems"] = sorted(set(take_items))[:6]
                if companions: rec["companions"] = sorted(set(companions))
                if battles: rec["battles"] = sorted(set(battles))[:4]
                if skills: rec["skills"] = sorted(set(skills))[:4]
                if warps: rec["warpsTo"] = sorted(set(warps))[:4]
                if unhandled_dps: rec["unhandledDps"] = sorted(unhandled_dps)
                for mk in touched_marks:
                    quest_refs.setdefault(mk, []).append(rec)

    quests_out = []
    for mk_id, mk in sorted(marks.items()):
        title = mk.get("title", "").strip()
        desc = mk.get("desc", "").strip()
        refs = quest_refs.get(mk_id, [])
        if not title and not refs:
            continue
        primary_map_id = refs[0]["mapId"] if refs else 0
        quests_out.append({
            "markId": mk_id,
            "bitIndex": mk.get("bit_index", 0),
            "title": title,
            "desc": desc,
            "primaryMap": mname(primary_map_id) if primary_map_id else "",
            "primaryMapId": primary_map_id,
            "events": refs[:8],
        })

    # Deduplicate companion joins by (petNpcId, mapId, evId)
    seen_cj = set()
    comp_out = []
    for cj in companion_joins:
        key = (cj["petNpcId"], cj["mapId"], cj["evId"])
        if key in seen_cj:
            continue
        seen_cj.add(key)
        comp_out.append(cj)

    part1, part2, part3, part4_extra = [], [], [], []
    for q in quests_out:
        pm = q["primaryMapId"]
        if 10000 <= pm <= 12999:
            part1.append(q)
        elif (13000 <= pm <= 19999) or pm >= 50000:
            part2.append(q)
        elif 20000 <= pm <= 49999:
            part3.append(q)
        else:
            part4_extra.append(q)

    out_dir = os.path.join(ROOT, "docs", "data")
    os.makedirs(out_dir, exist_ok=True)
    splits = [
        ("quests_part1_starter_north.json", {"region": "新手島、克蘭村、威靈村、基督村與北島 (Maps 10000-12999)", "count": len(part1), "quests": part1}),
        ("quests_part2_south_sea.json", {"region": "南島、練功島、世界村鎮與海域 (Maps 13000-19999, 50000+)", "count": len(part2), "quests": part2}),
        ("quests_part3_world_dungeons.json", {"region": "進階副本與活動地圖 (Maps 20000-49999)", "count": len(part3), "quests": part3}),
        ("quests_part4_companions_reborn.json", {
            "region": "全夥伴加入、入職神殿(12625)、祭壇夥伴轉生(12766)與其他任務",
            "companionJoinCount": len(comp_out),
            "specialQuestCount": len(part4_extra),
            "companionJoins": comp_out,
            "specialQuests": part4_extra[:200],
        }),
    ]
    for fname, obj in splits:
        fpath = os.path.join(out_dir, fname)
        with open(fpath, "w", encoding="utf-8") as f:
            json.dump(obj, f, ensure_ascii=False, separators=(",", ":"))
        print("Exported:", fname, "bytes:", os.path.getsize(fpath))

    # Sanity check: Cran Village (12000) & Wellington (12050) quests!
    cran_q = [q for q in part1 if any(e["mapId"] in (12000, 12001, 12002, 12003, 12004, 12005) for e in q["events"])]
    well_q = [q for q in part1 if any(e["mapId"] in (12050, 12051, 12052, 12062) for e in q["events"])]
    print("Sanity: Cran(12000..12005) quests =", len(cran_q), "Wellington(12050..12062) quests =", len(well_q), "Companions =", len(comp_out))
    for q in cran_q[:8]:
        print("  Cran:", q["markId"], q["title"], q["primaryMap"], [s["name"] for s in q["events"][0]["sources"][:2]])


if __name__ == "__main__":
    main()
