#!/usr/bin/env python3
"""
wlo_inspect.py - Unified CLI for WLO client/server binary data files:
  item   <id|name>                     Query Item.dat
  npc    <id|name>                     Query Npc.dat
  mark   <id|name>                     Query Mark.dat
  recipe <query> [--tool <itemId>]     Query Compound2.dat
  eve    <mapId> [--ev N] [--npc N] [--pre]  Query eve.Emg
"""

import argparse
import os
import struct
import sys

if hasattr(sys.stdout, "reconfigure"):
    sys.stdout.reconfigure(encoding="utf-8", errors="replace")
if hasattr(sys.stderr, "reconfigure"):
    sys.stderr.reconfigure(encoding="utf-8", errors="replace")

DEFAULT_DATA_DIR = r"D:\Game\WLO\server\Data"
FALLBACK_DATA_DIR = r"D:\Game\WLO\client\data"


def resolve_data_file(data_dir, filename):
    p = os.path.join(data_dir, filename)
    if os.path.isfile(p):
        return p
    fb = os.path.join(FALLBACK_DATA_DIR, filename)
    if os.path.isfile(fb):
        return fb
    raise FileNotFoundError(f"Could not find {filename} in {data_dir} or {FALLBACK_DATA_DIR}")


def u16(buf, off):
    return struct.unpack_from("<H", buf, off)[0]


def u32(buf, off):
    return struct.unpack_from("<I", buf, off)[0]


def dec_cp950(raw_bytes):
    return raw_bytes.decode("cp950", errors="replace").rstrip("\x00")


# ---------------------------------------------------------------------------
# Item.dat (451B records, header = 1 record)
# ---------------------------------------------------------------------------
ITEM_RECORD_BYTES = 451
ITEM_BYTE_OFFSETS = (
    15, 34, 35, 44, 45, 46, 47, 112, 113, 122,
    129, 401, 402, 403, 406, 407, 408, 415, 416, 417,
    418, 419, 420,
)
ITEM_WORD_OFFSETS = (
    16, 18, 20, 22, 24, 26, 28, 30, 32, 123,
    134, 136, 138, 140, 142, 144, 404, 409, 411, 413,
    421, 423, 425, 427, 429,
)
ITEM_DWORD_OFFSETS = (
    36, 40, 48, 52, 56, 60, 64, 68, 72, 76,
    80, 84, 88, 92, 96, 100, 104, 108, 114, 118,
    125, 130, 431, 435, 439, 443, 447,
)


def load_items(data_dir):
    path = resolve_data_file(data_dir, "Item.dat")
    with open(path, "rb") as f:
        data = f.read()
    items = {}
    for off in range(ITEM_RECORD_BYTES, len(data) - ITEM_RECORD_BYTES + 1, ITEM_RECORD_BYTES):
        rec = bytearray(data[off : off + ITEM_RECORD_BYTES])
        rec[1:15] = rec[1:15][::-1]
        rec[147:401] = rec[147:401][::-1]
        for o in ITEM_BYTE_OFFSETS:
            rec[o] = ((rec[o] ^ 0x9A) - 9) & 0xFF
        for o in ITEM_WORD_OFFSETS:
            v = ((u16(rec, o) ^ 0xEFC3) - 9) & 0xFFFF
            struct.pack_into("<H", rec, o, v)
        for o in ITEM_DWORD_OFFSETS:
            v = ((u32(rec, o) ^ 0x0B80F4B4) - 9) & 0xFFFFFFFF
            struct.pack_into("<I", rec, o, v)
        nlen = rec[0]
        if nlen > 14:
            continue
        item_id = u16(rec, 16)
        if item_id == 0 or item_id in items:
            continue
        dlen = min(rec[146], 254)
        items[item_id] = {
            "id": item_id,
            "name": dec_cp950(bytes(rec[1 : 1 + nlen])),
            "type": rec[15],
            "rank": rec[45],
            "wear_at": rec[46],
            "special_status": rec[47],
            "is_unreleased": rec[112] != 0,
            "status_type0": u16(rec, 30),
            "status_type1": u16(rec, 32),
            "status_up0": u32(rec, 36),
            "status_up1": u32(rec, 40),
            "level": u16(rec, 123),
            "buy": u32(rec, 114),
            "sell": u32(rec, 118),
            "exclusive_npc": u16(rec, 413),
            "desc": dec_cp950(bytes(rec[147 : 147 + dlen])) if dlen > 0 else "",
        }
    return items


# ---------------------------------------------------------------------------
# Npc.dat (138B records, header = 1 record)
# ---------------------------------------------------------------------------
NPC_RECORD_BYTES = 138


def _npc_b(raw):
    return ((raw ^ 0xC8) - 1) & 0xFF


def _npc_w(buf, off):
    v = (u16(buf, off) ^ 0x5209) - 1
    return 0 if (v <= 0 or v >= 0xFFFF) else v


def _npc_dw(buf, off):
    x = u32(buf, off) ^ 0x0BAEB716
    return (x - 1) if x > 0 else 0


def load_npcs(data_dir):
    path = resolve_data_file(data_dir, "Npc.dat")
    with open(path, "rb") as f:
        data = f.read()
    npcs = {}
    for off in range(NPC_RECORD_BYTES, len(data) - NPC_RECORD_BYTES + 1, NPC_RECORD_BYTES):
        rec = data[off : off + NPC_RECORD_BYTES]
        npc_id = _npc_w(rec, 12)
        if npc_id == 0 or npc_id in npcs:
            continue
        nlen = min(rec[0], 10)
        name = dec_cp950(rec[1:11][::-1][:nlen])
        skills = [s for s in (_npc_w(rec, 58 + i * 2) for i in range(3)) if s != 0]
        drops = [d for d in (_npc_w(rec, 64 + i * 2) for i in range(5)) if d != 0]
        npcs[npc_id] = {
            "id": npc_id,
            "name": name,
            "type": _npc_b(rec[11]),
            "level": _npc_b(rec[37]),
            "hp": _npc_dw(rec, 38),
            "sp": _npc_dw(rec, 42),
            "str": _npc_w(rec, 46),
            "con": _npc_w(rec, 48),
            "int": _npc_w(rec, 50),
            "wis": _npc_w(rec, 52),
            "agi": _npc_w(rec, 54),
            "elem": _npc_b(rec[57]),
            "skills": skills,
            "drops": drops,
        }
    return npcs


# ---------------------------------------------------------------------------
# Mark.dat (553B records, header = 1 record)
# ---------------------------------------------------------------------------
MARK_RECORD_BYTES = 553


def load_marks(data_dir):
    path = resolve_data_file(data_dir, "Mark.dat")
    with open(path, "rb") as f:
        data = f.read()
    marks = {}
    for off in range(MARK_RECORD_BYTES, len(data) - MARK_RECORD_BYTES + 1, MARK_RECORD_BYTES):
        rec = data[off : off + MARK_RECORD_BYTES]
        mark_id = ((u16(rec, 256) ^ 0x2774) - 7) & 0xFFFF
        if mark_id == 0 or mark_id in marks:
            continue
        bit_idx = ((u16(rec, 258) ^ 0x2774) - 7) & 0xFFFF
        flag_type = ((rec[255] ^ 0x90) - 7) & 0xFF
        tlen = min(rec[0], 254)
        title = dec_cp950(rec[1:255][::-1][:tlen]) if tlen > 0 else ""
        dlen = min(rec[261], 254)
        desc = dec_cp950(rec[262:516][::-1][:dlen]) if dlen > 0 else ""
        marks[mark_id] = {
            "id": mark_id,
            "bit_index": bit_idx,
            "flag_type": flag_type,
            "title": title,
            "desc": desc,
        }
    return marks


# ---------------------------------------------------------------------------
# Compound2.dat (65B records, header = 1 record)
# ---------------------------------------------------------------------------
COMPOUND2_RECORD_BYTES = 65


def _c2_w(buf, off):
    return ((u16(buf, off) ^ 0xFBBC) - 3) & 0xFFFF


def _c2_b(raw):
    return ((raw ^ 0xD3) - 3) & 0xFF


def load_recipes(data_dir):
    path = resolve_data_file(data_dir, "Compound2.dat")
    with open(path, "rb") as f:
        data = f.read()
    recipes = []
    for off in range(COMPOUND2_RECORD_BYTES, len(data) - COMPOUND2_RECORD_BYTES + 1, COMPOUND2_RECORD_BYTES):
        rec = data[off : off + COMPOUND2_RECORD_BYTES]
        out_id = _c2_w(rec, 0)
        if out_id == 0:
            continue
        mats = []
        for m in range(5):
            mid = _c2_w(rec, 11 + m * 3)
            mqty = _c2_b(rec[13 + m * 3])
            if mid > 0 and mqty > 0:
                mats.append((mid, mqty))
        if not mats:
            continue
        oqty = _c2_b(rec[7])
        recipes.append({
            "index": off // COMPOUND2_RECORD_BYTES,
            "output_id": out_id,
            "category": _c2_b(rec[4]),
            "tool_id": _c2_w(rec, 5),
            "output_qty": 1 if oqty == 0 else oqty,
            "mat_count": _c2_b(rec[26]),
            "build_min": _c2_w(rec, 27),
            "materials": mats,
        })
    return recipes


# ---------------------------------------------------------------------------
# eve.Emg
# ---------------------------------------------------------------------------
def _parse_event_list(d, p):
    cnt = u16(d, p)
    p += 2
    events = []
    for _ in range(cnt):
        click_id = u16(d, p)
        ubyte1 = d[p + 2]
        p += 23
        sub_cnt = d[p]
        p += 1
        subs = []
        for _ in range(sub_cnt):
            sub_idx = d[p]
            p += 2
            words = [u16(d, p + k * 2) for k in range(6)]
            p += 12
            dwords = [u32(d, p), u32(d, p + 4)]
            p += 8
            item_cnt = d[p]
            p += 1
            items = []
            for _ in range(item_cnt):
                subsub_idx = d[p]
                dp = d[p + 1]
                d1, d2, d3, d4 = struct.unpack_from("<4H", d, p + 2)
                dw1, dw2, dw3 = struct.unpack_from("<3I", d, p + 10)
                p += 22
                items.append({
                    "idx": subsub_idx,
                    "dp": dp,
                    "d1": d1, "d2": d2, "d3": d3, "d4": d4,
                    "dw1": dw1, "dw2": dw2, "dw3": dw3,
                })
            subs.append({
                "sub_idx": sub_idx,
                "words": words,
                "dwords": dwords,
                "items": items,
            })
        events.append({"click_id": click_id, "ubyte1": ubyte1, "subs": subs})
    return events


def load_eve_map(data_dir, target_map_id):
    path = resolve_data_file(data_dir, "eve.Emg")
    with open(path, "rb") as f:
        d = f.read()
    map_cnt = u32(d, 8)
    p = 12
    found = None
    for _ in range(map_cnt):
        mid, _unk, dataptr, datalen = struct.unpack_from("<HHII", d, p)[:4] if False else (
            u16(d, p), u16(d, p + 2), u32(d, p + 4), u16(d, p + 8)
        )
        p += 10
        if mid == target_map_id:
            found = (mid, dataptr, datalen)
            break
    if not found:
        return None
    _, base, datalen = found
    tail = base + datalen - 44
    sec = [u32(d, tail + i * 4) for i in range(10)]

    # sec[0]: NPCs
    npcs = []
    if sec[0] or True:
        np = base + sec[0]
        ncnt = u16(d, np)
        np += 2
        for _ in range(ncnt):
            cid = u16(d, np)
            np += 22
            btype = d[np]
            np += 1
            x = u32(d, np)
            y = u32(d, np + 4)
            np += 8
            ecnt = d[np]
            np += 1
            evs = list(d[np : np + ecnt])
            np += ecnt
            excnt = d[np]
            np += 1 + excnt + 1
            npc_id = u16(d, np)
            np += 5
            move_type = d[np]
            np += 2
            n4 = d[np]
            np += 1 + n4 * 12 + 2
            wx = u32(d, np)
            wy = u32(d, np + 4)
            np += 11
            n5 = d[np]
            np += 1 + n5 * 92 + 8
            npcs.append({
                "click_id": cid, "npc_id": npc_id, "btype": btype,
                "x": x, "y": y, "move_type": move_type, "wx": wx, "wy": wy, "ev": evs,
            })

    # sec[1]: doors
    doors = []
    if sec[1] != 0:
        dp = base + sec[1]
        dcnt = u16(d, dp)
        dp += 2
        for _ in range(dcnt):
            cid = u16(d, dp)
            dp += 23
            x = u32(d, dp)
            y = u32(d, dp + 4)
            dp += 8
            ecnt = d[dp]
            dp += 1
            evs = list(d[dp : dp + ecnt])
            dp += ecnt
            excnt = d[dp]
            dp += 1 + excnt + 18
            doors.append({"click_id": cid, "x": x, "y": y, "ev": evs})

    # sec[3]: ground items
    ground = []
    if sec[3] != 0:
        gp = base + sec[3]
        gcnt = u16(d, gp)
        gp += 2
        for _ in range(gcnt):
            cid = u16(d, gp)
            gp += 23
            x = u32(d, gp)
            y = u32(d, gp + 4)
            gp += 8
            n2 = d[gp]
            gp += 1 + n2
            n3 = d[gp]
            gp += 1 + n3 + 1
            item_id = u32(d, gp)
            gp += 7
            respawn = u16(d, gp)
            gp += 4
            ground.append({"click_id": cid, "item_id": item_id, "x": x, "y": y, "respawn": respawn})

    # sec[4]: events
    events = _parse_event_list(d, base + sec[4])

    # sec[6]: warps (35B)
    warps = []
    if sec[6] != 0:
        wp = base + sec[6]
        wcnt = u16(d, wp)
        wp += 2
        for i in range(wcnt):
            rec_off = wp + i * 35
            warps.append({
                "key": u16(d, rec_off),
                "dst_map": u16(d, rec_off + 22),
                "dst_x": u32(d, rec_off + 24),
                "dst_y": u32(d, rec_off + 28),
            })

    # sec[7]: shops
    shops = []
    if sec[7] != 0:
        sp = base + sec[7]
        scnt = u16(d, sp)
        sp += 2
        for _ in range(scnt):
            cid = u16(d, sp)
            sp += 22
            kind = d[sp]
            sp += 3
            icnt = d[sp]
            sp += 1
            sitems = []
            for _ in range(icnt):
                slot = d[sp]
                iid = u16(d, sp + 1)
                sp += 5
                if slot != 0 and iid != 0:
                    sitems.append((slot, iid))
            shops.append({"click_id": cid, "kind": kind, "items": sitems})

    # sec[8]: battle groups
    bgroups = []
    if sec[8] != 0:
        bp = base + sec[8]
        bcnt = u16(d, bp)
        bp += 2
        for _ in range(bcnt):
            if bp + 39 > len(d):
                break
            gid = u16(d, bp)
            bp += 38
            mcnt = d[bp]
            bp += 1
            mobs = []
            for _ in range(mcnt):
                mobs.append((u16(d, bp), d[bp + 2]))
                bp += 3
            acnt = d[bp] if bp < len(d) else 0
            bp += 1
            allies = []
            for _ in range(acnt):
                allies.append((u16(d, bp), d[bp + 2]))
                bp += 3
            bp += 1  # trailing
            bgroups.append({"group_id": gid, "mobs": mobs, "allies": allies})

    # sec[9]: pre-events
    pre_events = _parse_event_list(d, base + sec[9]) if sec[9] != 0 else []

    return {
        "map_id": target_map_id,
        "npcs": npcs,
        "doors": doors,
        "ground": ground,
        "events": events,
        "warps": warps,
        "shops": shops,
        "bgroups": bgroups,
        "pre_events": pre_events,
    }


# ---------------------------------------------------------------------------
# Commands
# ---------------------------------------------------------------------------
def cmd_item(args):
    items = load_items(args.data_dir)
    q = args.query
    matches = []
    if q.isdigit():
        it = items.get(int(q))
        if it:
            matches = [it]
    else:
        ql = q.lower()
        matches = [it for it in items.values() if ql in it["name"].lower()]
    if not matches:
        print(f"No item matching '{q}'")
        return 1
    for it in matches[:25]:
        print(
            f"ItemID={it['id']} Name={it['name']} Type={it['type']} Rank={it['rank']} "
            f"WearAt={it['wear_at']} Level={it['level']} Buy={it['buy']} Sell={it['sell']} "
            f"ExclusiveNpcID={it['exclusive_npc']}"
        )
        if it["desc"]:
            print(f"  Desc: {it['desc']}")
    if len(matches) > 25:
        print(f"... ({len(matches) - 25} more)")
    return 0


def cmd_npc(args):
    npcs = load_npcs(args.data_dir)
    items = load_items(args.data_dir)
    q = args.query
    matches = []
    if q.isdigit():
        n = npcs.get(int(q))
        if n:
            matches = [n]
    else:
        ql = q.lower()
        matches = [n for n in npcs.values() if ql in n["name"].lower()]
    if not matches:
        print(f"No NPC matching '{q}'")
        return 1
    for n in matches[:25]:
        drops_str = ", ".join(
            f"{did}({items[did]['name']})" if did in items else str(did) for did in n["drops"]
        )
        print(
            f"NpcID={n['id']} Name={n['name']} Type={n['type']} Lv={n['level']} "
            f"HP={n['hp']} SP={n['sp']} Elem={n['elem']} "
            f"Stats=[STR={n['str']} CON={n['con']} INT={n['int']} WIS={n['wis']} AGI={n['agi']}]"
        )
        if n["skills"] or drops_str:
            print(f"  Skills={n['skills']} Drops=[{drops_str}]")
    if len(matches) > 25:
        print(f"... ({len(matches) - 25} more)")
    return 0


def cmd_mark(args):
    marks = load_marks(args.data_dir)
    q = args.query
    matches = []
    if q.isdigit():
        m = marks.get(int(q))
        if m:
            matches = [m]
    else:
        ql = q.lower()
        matches = [m for m in marks.values() if ql in m["title"].lower() or ql in m["desc"].lower()]
    if not matches:
        print(f"No Mark matching '{q}'")
        return 1
    for m in matches[:25]:
        print(
            f"MarkID={m['id']} BitIndex={m['bit_index']} FlagType={m['flag_type']} Title={m['title']}"
        )
        if m["desc"]:
            print(f"  Desc: {m['desc']}")
    if len(matches) > 25:
        print(f"... ({len(matches) - 25} more)")
    return 0


def cmd_recipe(args):
    items = load_items(args.data_dir)
    recipes = load_recipes(args.data_dir)
    def iname(iid):
        return items[iid]["name"] if iid in items else "?"

    if args.tool is not None:
        matches = [r for r in recipes if r["tool_id"] == args.tool]
    elif args.query:
        q = args.query
        if q.isdigit():
            oid = int(q)
            matches = [r for r in recipes if r["output_id"] == oid or any(mid == oid for mid, _ in r["materials"])]
        else:
            ql = q.lower()
            matches = [r for r in recipes if ql in iname(r["output_id"]).lower()]
    else:
        print("Specify <query> or --tool <itemId>")
        return 1

    if not matches:
        print("No matching recipes")
        return 1
    for r in matches[:30]:
        mats = ", ".join(f"{mid}({iname(mid)})x{qty}" for mid, qty in r["materials"])
        print(
            f"[#{r['index']}] Out={r['output_id']}({iname(r['output_id'])})x{r['output_qty']} "
            f"Cat={r['category']} Tool={r['tool_id']}({iname(r['tool_id'])}) Time={r['build_min']}m | Mats: {mats}"
        )
    if len(matches) > 30:
        print(f"... ({len(matches) - 30} more)")
    return 0


def _print_event(ev):
    print(f"  Event clickID={ev['click_id']} ubyte1={ev['ubyte1']} subs={len(ev['subs'])}")
    for s in ev["subs"]:
        w = s["words"]
        print(f"    SUB#{s['sub_idx']} words={w} dw={s['dwords']}")
        for it in s["items"]:
            print(
                f"      [{it['idx']}] dp={it['dp']} d1={it['d1']} d2={it['d2']} d3={it['d3']} d4={it['d4']} "
                f"dw=({it['dw1']},{it['dw2']},{it['dw3']})"
            )


def cmd_eve(args):
    m = load_eve_map(args.data_dir, args.map_id)
    if not m:
        print(f"Map {args.map_id} not found in eve.Emg")
        return 1
    npcs = load_npcs(args.data_dir)
    items = load_items(args.data_dir)
    nname = lambda nid: npcs[nid]["name"] if nid in npcs else "?"
    iname = lambda iid: items[iid]["name"] if iid in items else "?"

    if args.ev is not None:
        evs = [e for e in m["events"] if e["click_id"] == args.ev]
        if not evs:
            print(f"Map {args.map_id} has no event clickID={args.ev}")
            return 1
        for e in evs:
            _print_event(e)
        return 0

    if args.npc is not None:
        ns = [n for n in m["npcs"] if n["click_id"] == args.npc]
        if not ns:
            print(f"Map {args.map_id} has no NPC clickID={args.npc}")
            return 1
        for n in ns:
            print(
                f"NPC click={n['click_id']} npcId={n['npc_id']}({nname(n['npc_id'])}) bType={n['btype']} "
                f"pos=({n['x']},{n['y']}) move={n['move_type']} walk=({n['wx']},{n['wy']}) ev={n['ev']}"
            )
            for eid in n["ev"]:
                for e in m["events"]:
                    if e["click_id"] == eid:
                        _print_event(e)
        return 0

    if args.pre:
        print(f"Map {args.map_id} PreEvents (sec[9]): {len(m['pre_events'])}")
        for e in m["pre_events"]:
            _print_event(e)
        return 0

    print(
        f"Map {args.map_id}: NPCs={len(m['npcs'])} Doors={len(m['doors'])} Ground={len(m['ground'])} "
        f"Events={len(m['events'])} Warps={len(m['warps'])} Shops={len(m['shops'])} "
        f"BattleGroups={len(m['bgroups'])} PreEvents={len(m['pre_events'])}"
    )
    if m["npcs"]:
        print("NPCs:")
        for n in m["npcs"]:
            print(
                f"  click={n['click_id']} npc={n['npc_id']}({nname(n['npc_id'])}) bType={n['btype']} "
                f"pos=({n['x']},{n['y']}) move={n['move_type']} ev={n['ev']}"
            )
    if m["doors"]:
        print("Doors:")
        for dr in m["doors"]:
            print(f"  click={dr['click_id']} pos=({dr['x']},{dr['y']}) ev={dr['ev']}")
    if m["warps"]:
        print("Warps (sec[6]):")
        for w in m["warps"]:
            print(f"  key={w['key']} -> Map {w['dst_map']} ({w['dst_x']},{w['dst_y']})")
    if m["ground"]:
        print("GroundItems:")
        for g in m["ground"]:
            print(f"  click={g['click_id']} item={g['item_id']}({iname(g['item_id'])}) pos=({g['x']},{g['y']}) respawn={g['respawn']}")
    if m["shops"]:
        print("Shops:")
        for s in m["shops"]:
            s_str = ", ".join(f"{iid}({iname(iid)})" for _, iid in s["items"][:8])
            more = f" ...+{len(s['items']) - 8}" if len(s["items"]) > 8 else ""
            print(f"  click={s['click_id']} kind={s['kind']} items=[{s_str}{more}]")
    if m["bgroups"]:
        print("BattleGroups (sec[8]):")
        for bg in m["bgroups"]:
            ms = ", ".join(f"{mid}({nname(mid)})@{pos}" for mid, pos in bg["mobs"])
            print(f"  group={bg['group_id']} mobs=[{ms}]")
    return 0


def main():
    parser = argparse.ArgumentParser(description="WLO binary data inspector")
    parser.add_argument("--data-dir", default=DEFAULT_DATA_DIR, help="Path to server\\Data")
    sub = parser.add_subparsers(dest="cmd", required=True)

    p_item = sub.add_parser("item", help="Query Item.dat by ID or name")
    p_item.add_argument("query")
    p_item.set_defaults(func=cmd_item)

    p_npc = sub.add_parser("npc", help="Query Npc.dat by ID or name")
    p_npc.add_argument("query")
    p_npc.set_defaults(func=cmd_npc)

    p_mark = sub.add_parser("mark", help="Query Mark.dat by MarkID or keyword")
    p_mark.add_argument("query")
    p_mark.set_defaults(func=cmd_mark)

    p_rec = sub.add_parser("recipe", help="Query Compound2.dat by output/material ID or name")
    p_rec.add_argument("query", nargs="?", default=None)
    p_rec.add_argument("--tool", type=int, default=None, help="Filter by ToolItemID")
    p_rec.set_defaults(func=cmd_recipe)

    p_eve = sub.add_parser("eve", help="Query eve.Emg map summary, event, npc, or pre-events")
    p_eve.add_argument("map_id", type=int)
    p_eve.add_argument("--ev", type=int, default=None, help="Dump specific event clickID")
    p_eve.add_argument("--npc", type=int, default=None, help="Dump specific NPC clickID + its events")
    p_eve.add_argument("--pre", action="store_true", help="Dump sec[9] map-enter pre-events")
    p_eve.set_defaults(func=cmd_eve)

    args = parser.parse_args()
    sys.exit(args.func(args))


if __name__ == "__main__":
    main()
