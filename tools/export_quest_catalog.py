#!/usr/bin/env python3
"""
Export a structured Quest Catalog (docs/data/quest_catalog.json) from local WLO binary data:
  Mark.dat + eve.Emg + Npc.dat + Item.dat
so Gemini Task can author 100% accurate, server-verified walkthrough guides.
"""
import json
import os
import struct
import sys

ROOT = os.path.dirname(os.path.dirname(os.path.abspath(__file__)))
sys.path.insert(0, os.path.join(ROOT, "tools"))
import wlo_inspect as w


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
        # NPCs (sec[0])
        npcs = []
        try:
            np = base + sec[0]
            ncnt = w.u16(d, np)
            np += 2
            for _ in range(ncnt):
                cid = w.u16(d, np)
                np += 22
                btype = d[np]; np += 1
                x = w.u32(d, np); y = w.u32(d, np + 4); np += 8
                ecnt = d[np]; np += 1
                evs = list(d[np:np + ecnt]); np += ecnt
                excnt = d[np]; np += 1 + excnt + 1
                npc_id = w.u16(d, np); np += 5
                move_type = d[np]; np += 2
                n4 = d[np]; np += 1 + n4 * 12 + 2
                np += 19
                n5 = d[np]; np += 1 + n5 * 92 + 8
                npcs.append({"click_id": cid, "npc_id": npc_id, "x": x, "y": y, "ev": evs})
        except Exception:
            pass

        # Doors (sec[1])
        doors = []
        try:
            dp = base + sec[1]
            dcnt = w.u16(d, dp); dp += 2
            for _ in range(dcnt):
                cid = w.u16(d, dp); dp += 22
                x = w.u32(d, dp); y = w.u32(d, dp + 4); dp += 8
                ecnt = d[dp]; dp += 1
                evs = list(d[dp:dp + ecnt]); dp += ecnt
                dp += 2
                doors.append({"click_id": cid, "x": x, "y": y, "ev": evs})
        except Exception:
            pass

        # Events (sec[5])
        events = []
        try:
            events = w._parse_event_list(d, base + sec[5])
        except Exception:
            pass

        # Warps (sec[6])
        warps = {}
        try:
            wp = base + sec[6]
            wcnt = w.u16(d, wp); wp += 2
            for _ in range(wcnt):
                wid = w.u16(d, wp); wp += 2
                dst_map = w.u16(d, wp); wp += 2
                dst_x = w.u32(d, wp); dst_y = w.u32(d, wp + 4); wp += 8
                wp += 2
                warps[wid] = [dst_map, dst_x, dst_y]
        except Exception:
            pass

        maps[mid] = {"npcs": npcs, "doors": doors, "events": events, "warps": warps}
    return maps


def main():
    data_dir = os.path.join(ROOT, "server", "Data")
    items = w.load_items(data_dir)
    npcs = w.load_npcs(data_dir)
    marks = w.load_marks(data_dir)
    maps = parse_all_eve_maps(data_dir)

    def item_name(iid):
        it = items.get(iid)
        return it["name"] if it else str(iid)

    def npc_name(nid):
        n = npcs.get(nid)
        return n["name"] if n else str(nid)

    # Index MarkID -> all map events touching it (condition or dp=5 set)
    quest_refs = {}  # markId -> list of touch records
    companion_joins = []  # list of {mapId, npc, x, y, evId, petNpcId, petName, flags}

    for mid, mdata in sorted(maps.items()):
        # Map evId -> list of NPCs/doors referencing it
        ev_to_sources = {}
        for npc in mdata["npcs"]:
            for ev_id in npc["ev"]:
                ev_to_sources.setdefault(ev_id, []).append({
                    "kind": "npc",
                    "click": npc["click_id"],
                    "npcId": npc["npc_id"],
                    "name": npc_name(npc["npc_id"]),
                    "x": npc["x"],
                    "y": npc["y"],
                })
        for door in mdata["doors"]:
            for ev_id in door["ev"]:
                ev_to_sources.setdefault(ev_id, []).append({
                    "kind": "door",
                    "click": door["click_id"],
                    "name": "Door#%d" % door["click_id"],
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
                    req_items.append("%s(%d)" % (item_name(w2), w2))

                for ss in sub["items"]:
                    dp = ss["dp"]
                    d1, d2, d3 = ss["d1"], ss["d2"], ss["d3"]
                    if dp == 5 and d1 in marks:
                        touched_marks.add(d1)
                    elif dp == 1 and d1 == 1 and d3 > 0:
                        give_items.append("%s(%d)" % (item_name(d3), d3))
                    elif dp == 1 and d1 == 11 and d3 > 0:
                        give_items.append("%s(%d)" % (item_name(d3), d3))
                    elif dp == 1 and d1 == 2 and d2 > 0:
                        # item take or dialog? d2>=10000 is usually item/dialog
                        pass
                    elif dp == 1 and d1 == 3 and d2 > 0:
                        take_items.append("%s(%d)" % (item_name(d2), d2))
                    elif dp == 3 and d1 >= 10000 and d1 in npcs:
                        cname = npc_name(d1)
                        companions.append("%s(%d)" % (cname, d1))
                        companion_joins.append({
                            "mapId": mid,
                            "evId": ev_id,
                            "petNpcId": d1,
                            "petName": cname,
                            "sources": sources[:2],
                            "marks": sorted(touched_marks),
                        })
                    elif dp == 4:
                        battles.append("bg#%d" % d1)
                    elif dp == 14 and d1 > 0:
                        skills.append(d1)
                    elif dp == 6 and d1 in mdata["warps"]:
                        warps.append(mdata["warps"][d1][0])
                    elif dp in (11, 12, 13, 15, 16, 17):
                        unhandled_dps.add(dp)

            if touched_marks:
                rec = {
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

    # Build final compact catalog
    quests_out = []
    for mk_id, mk in sorted(marks.items()):
        title = mk.get("title", "").strip()
        desc = mk.get("desc", "").strip()
        refs = quest_refs.get(mk_id, [])
        if not title and not refs:
            continue
        primary_map = refs[0]["mapId"] if refs else 0
        quests_out.append({
            "markId": mk_id,
            "bitIndex": mk.get("bit_index", 0),
            "title": title,
            "desc": desc,
            "primaryMap": primary_map,
            "events": refs[:12],
        })

    # Deduplicate companion joins by (petNpcId, mapId)
    seen_cj = set()
    comp_out = []
    for cj in companion_joins:
        key = (cj["petNpcId"], cj["mapId"])
        if key in seen_cj:
            continue
        seen_cj.add(key)
        comp_out.append(cj)

    out_dir = os.path.join(ROOT, "docs", "data")
    os.makedirs(out_dir, exist_ok=True)
    old_single = os.path.join(out_dir, "quest_catalog.json")
    if os.path.exists(old_single):
        os.remove(old_single)

    part1 = []  # Starter & North Island (10000..12999)
    part2 = []  # South Island & Sea (13000..19999 or >=50000)
    part3 = []  # World & Dungeons (20000..49999)
    part4_extra = []  # Unmapped / Special (primaryMap == 0 or < 10000)

    for q in quests_out:
        pm = q["primaryMap"]
        # Keep only quests that have a non-empty title or eve events
        if not q["title"] and not q["events"]:
            continue
        # Trim events to top 6 most relevant for compact size
        q["events"] = q["events"][:6]
        if 10000 <= pm <= 12999:
            part1.append(q)
        elif (13000 <= pm <= 19999) or pm >= 50000:
            part2.append(q)
        elif 20000 <= pm <= 49999:
            part3.append(q)
        else:
            part4_extra.append(q)

    splits = [
        ("quests_part1_starter_north.json", {"region": "Starter & North Island (Maps 10000-12999)", "count": len(part1), "quests": part1}),
        ("quests_part2_south_sea.json", {"region": "South Island & Sea (Maps 13000-19999, 50000+)", "count": len(part2), "quests": part2}),
        ("quests_part3_world_dungeons.json", {"region": "World & Dungeons (Maps 20000-49999)", "count": len(part3), "quests": part3}),
        ("quests_part4_companions_reborn.json", {
            "region": "Companions, Reborn (12625/12766) & Special Quests",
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


if __name__ == "__main__":
    main()
