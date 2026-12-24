#!/usr/bin/env python3
"""
Generate docs/data/partner_quests.json from existing docs/data/quests_part1..4.json
plus eve.Emg, Mark.dat, and Npc.dat without modifying quests_part1..4.json.

Produces:
  - questPrereqs: { "<markId>": { prereqMarks, reqCompanions, reqAmity, reqLevel, prereqText } }
  - partners: ordered list of 24 story companions, each with topologically sorted steps
    and stage labels (join / story / death / reborn / post).
"""
import json
import os
import sys
from collections import deque

ROOT = os.path.dirname(os.path.dirname(os.path.abspath(__file__)))
sys.path.insert(0, os.path.join(ROOT, "tools"))
import wlo_inspect as w
import export_quest_catalog as eqc

STAGE_META = {
    1: ("join", "① 入隊"),
    2: ("story", "② 劇情／好感"),
    3: ("death", "③ 死亡／復活"),
    4: ("reborn", "④ 轉生"),
    5: ("post", "⑤ 後續／變體"),
}

PARTNERS = [
    ("roca",      "蘿卡",   14162, 31025, [17999], ["蘿卡"]),
    ("nise",      "妮絲",   14081, 31026, [],      ["妮絲"]),
    ("xiaolan",   "小蘭",   14156, 31027, [31211], ["小蘭"]),
    ("cliff",     "克里夫", 14175, 31028, [],      ["克里夫"]),
    ("elin",      "艾琳",   14230, 31029, [],      ["艾琳"]),
    ("sasha",     "莎莎",   14609, 31034, [],      ["莎莎"]),
    ("kanako",    "加奈子", 14548, 31033, [],      ["加奈子"]),
    ("fred",      "弗雷德", 12095, 31038, [12217], ["弗雷德"]),
    ("yanling",   "燕玲",   15657, 31039, [],      ["燕玲"]),
    ("salz",      "薩爾斯", 14274, 31032, [],      ["薩爾斯"]),
    ("lingyin",   "鈴音",   14637, 0,     [],      ["鈴音"]),
    ("hayate",    "疾風",   15689, 31040, [],      ["疾風"]),
    ("eva",       "依娃",   14242, 31030, [12222], ["依娃", "伊娃"]),
    ("ares",      "亞雷斯", 17454, 0,     [],      ["亞雷斯"]),
    ("charlotte", "夏綠蒂", 17914, 31036, [],      ["夏綠蒂"]),
    ("angela",    "安琪拉", 14243, 31031, [12219], ["安琪拉"]),
    ("jeanne",    "貞德",   35253, 35834, [],      ["貞德"]),
    ("athena",    "雅典娜", 12148, 12320, [],      ["雅典娜"]),
    ("venus",     "維納斯", 12149, 12321, [],      ["維納斯"]),
    ("louis",     "路易斯", 12147, 31041, [],      ["路易斯"]),
    ("magellan",  "麥哲倫", 12068, 31037, [],      ["麥哲倫"]),
    ("robinson",  "魯賓遜", 12178, 0,     [],      ["魯賓遜"]),
    ("sanbao",    "三保大人", 12081, 0,   [],      ["三保大人", "三保"]),
    ("nachila",   "娜琪拉", 14615, 31035, [],      ["娜琪拉"]),
]

DEATH_KEYWORDS = ("死", "犧牲", "復活", "靈魂", "永別", "救回")


def load_catalog_quests(data_dir):
    quests = []
    companion_joins = []
    files = [
        "quests_part1_starter_north.json",
        "quests_part2_south_sea.json",
        "quests_part3_world_dungeons.json",
        "quests_part4_companions_reborn.json",
    ]
    for fn in files:
        fp = os.path.join(data_dir, fn)
        if not os.path.exists(fp):
            continue
        with open(fp, "r", encoding="utf-8") as f:
            obj = json.load(f)
        for q in obj.get("quests", []):
            quests.append(q)
        for cj in obj.get("companionJoins", []):
            companion_joins.append(cj)
    return quests, companion_joins


def build_event_index(eve_maps):
    idx = {}
    for mid, mdata in eve_maps.items():
        ev_map = {}
        for ev in mdata.get("events", []):
            ev_map[ev["click_id"]] = ev
        idx[mid] = ev_map
    return idx


def get_mark_display_title(mark_id, marks, quest_by_mark):
    q = quest_by_mark.get(mark_id)
    qtitle = (q.get("title") or "").strip() if q else ""
    m = marks.get(mark_id)
    mtitle = (m.get("title") or "").strip() if m else ""
    if qtitle and qtitle != "任務標記":
        return qtitle
    if mtitle and mtitle != "任務標記":
        return mtitle
    return qtitle or mtitle


def normalize_own_marks(q):
    s = set()
    mid = q.get("markId", 0)
    if mid:
        s.add(int(mid))
    for m in q.get("markIds", []):
        if m:
            s.add(int(m))
    for key in ("progressMarkId", "doneMarkId"):
        v = q.get(key, 0)
        if v:
            s.add(int(v))
    return s


def extract_quest_facts(q, eve_idx, marks, npcs, quest_by_mark):
    own_marks = normalize_own_marks(q)
    prog_mid = int(q.get("progressMarkId", 0) or 0)
    done_mid = int(q.get("doneMarkId", 0) or 0)

    ev_list = []
    for eref in q.get("events", []):
        mid = int(eref.get("mapId", 0) or 0)
        eid = int(eref.get("evId", 0) or 0)
        ev = eve_idx.get(mid, {}).get(eid)
        if ev:
            ev_list.append((mid, ev))

    all_subs = []
    all_blocks = []
    setter_blocks = []
    trigger_blocks = []
    setter_trigger_blocks = []
    for mid, ev in ev_list:
        subs = ev.get("subs", [])
        si = 0
        while si < len(subs):
            head_words = subs[si].get("words", [])
            w5 = head_words[5] if len(head_words) > 5 else 0
            cnt = (w5 >> 8) & 0xFF
            if cnt < 1:
                cnt = 1
            block = subs[si : min(si + cnt, len(subs))]
            si += cnt

            sets_own = False
            requires_own_progress = False
            for sub in block:
                all_subs.append((mid, ev, sub))
                if not sets_own:
                    for ss in sub.get("items", []):
                        if ss.get("dp", 0) == 5 and ss.get("d1", 0) in own_marks:
                            sets_own = True
                            break
                words = sub.get("words", [])
                w0 = words[0] if len(words) > 0 else 0
                w1 = words[1] if len(words) > 1 else 0
                w3 = words[3] if len(words) > 3 else 0
                op = w3 & 0xFF
                target = (w3 >> 8) & 0xFF
                if (prog_mid and w0 == prog_mid) or (done_mid and w0 == done_mid):
                    if w1 in (1, 5) and (op in (0, 2, 4, 5) and target >= 1):
                        requires_own_progress = True

            all_blocks.append((mid, ev, block))
            if sets_own:
                setter_blocks.append((mid, ev, block))
            if not requires_own_progress:
                trigger_blocks.append((mid, ev, block))
            if sets_own and not requires_own_progress:
                setter_trigger_blocks.append((mid, ev, block))

    # For prerequisites, prefer whole multi-condition blocks that START/ADVANCE this quest
    # without requiring its own progress flag.
    prereq_blocks = setter_trigger_blocks if setter_trigger_blocks else (
        setter_blocks if setter_blocks else (trigger_blocks if trigger_blocks else all_blocks)
    )
    prereq_subs = []
    for mid, ev, block in prereq_blocks:
        for sub in block:
            prereq_subs.append((mid, ev, sub))

    # Flatten setter_blocks for companion/amity/level checks so intermediate advancing steps
    # (like 13114 requiring Cliff 14175) are captured without introducing cyclic prereqMarks.
    setter_subs_flat = []
    for mid, ev, block in setter_blocks:
        for sub in block:
            setter_subs_flat.append((mid, ev, sub))

    prereq_marks_map = {}
    req_companions_map = {}
    req_amity = 0
    req_level = 0
    join_npc_ids = set()
    leave_npc_ids = set()
    cond_npc_ids = set()
    touched_maps = set()

    for mid, ev, sub in prereq_subs:
        words = sub.get("words", [])
        w0 = words[0] if len(words) > 0 else 0
        w1 = words[1] if len(words) > 1 else 0
        w2 = words[2] if len(words) > 2 else 0
        w3 = words[3] if len(words) > 3 else 0
        w4 = words[4] if len(words) > 4 else 0
        op = w3 & 0xFF
        target = (w3 >> 8) & 0xFF

        if w0 >= 10000 and w0 in marks and w0 not in own_marks and w1 in (1, 5):
            is_pos = (op in (0, 2, 4, 5) and target >= 1) or (op == 2 and target == 0)
            if is_pos:
                title = get_mark_display_title(w0, marks, quest_by_mark)
                if title and title != "任務標記":
                    prereq_marks_map[w0] = title

    def scan_req_companion_level(sub_list):
        local_amity = 0
        local_level = 0
        for mid, ev, sub in sub_list:
            words = sub.get("words", [])
            w0 = words[0] if len(words) > 0 else 0
            w1 = words[1] if len(words) > 1 else 0
            w2 = words[2] if len(words) > 2 else 0
            w3 = words[3] if len(words) > 3 else 0
            w4 = words[4] if len(words) > 4 else 0
            op = w3 & 0xFF
            target = (w3 >> 8) & 0xFF

            if w0 == 2:
                if w1 == 1 and w2 >= 10000 and w2 in npcs and op != 6:
                    req_companions_map[w2] = npcs[w2]["name"]
                elif w1 == 6 and w2 == 0 and op in (0, 5):
                    npc_id = target | ((w4 & 0xFF) << 8)
                    if npc_id >= 10000 and npc_id in npcs:
                        req_companions_map[npc_id] = npcs[npc_id]["name"]
                elif w1 == 8 and w2 >= 10000 and w2 in npcs:
                    req_companions_map[w2] = npcs[w2]["name"]
                elif w1 == 10 and w2 >= 10000 and w2 in npcs:
                    req_companions_map[w2] = npcs[w2]["name"]
                    if op in (2, 4, 5) and target > local_level:
                        local_level = target
                elif w1 == 7 and op in (2, 4, 5) and target > local_amity:
                    local_amity = target
                elif w1 == 11 and op in (2, 4, 5) and target > local_level:
                    local_level = target
            elif w0 == 1 and w1 == 3 and w2 == 0 and op in (2, 4, 5) and target > 1:
                if target > local_level:
                    local_level = target
        return local_amity, local_level

    req_amity, req_level = scan_req_companion_level(prereq_subs)
    if setter_subs_flat:
        s_amity, s_level = scan_req_companion_level(setter_subs_flat)
        if s_amity > req_amity:
            req_amity = s_amity
        if s_level > req_level:
            req_level = s_level

    # For partner association, scan ALL subs
    for mid, ev, sub in all_subs:
        touched_maps.add(mid)
        words = sub.get("words", [])
        w0 = words[0] if len(words) > 0 else 0
        w1 = words[1] if len(words) > 1 else 0
        w2 = words[2] if len(words) > 2 else 0
        w3 = words[3] if len(words) > 3 else 0
        w4 = words[4] if len(words) > 4 else 0
        target = (w3 >> 8) & 0xFF

        if w0 == 2:
            if w1 == 1 and w2 >= 10000:
                cond_npc_ids.add(w2)
            elif w1 == 6 and w2 == 0:
                npc_id = target | ((w4 & 0xFF) << 8)
                if npc_id >= 10000:
                    cond_npc_ids.add(npc_id)
            elif w1 in (4, 8, 9, 10) and w2 >= 10000:
                cond_npc_ids.add(w2)

        for ss in sub.get("items", []):
            dp = ss.get("dp", 0)
            d1 = ss.get("d1", 0)
            d2 = ss.get("d2", 0)
            if dp == 3 and d2 >= 10000:
                if d1 == 1:
                    join_npc_ids.add(d2)
                elif d1 == 2:
                    leave_npc_ids.add(d2)

    # Deduplicate prereq marks by title while keeping lowest markId for deterministic order
    prereq_marks = []
    seen_titles = set()
    for pm_id in sorted(prereq_marks_map.keys()):
        t = prereq_marks_map[pm_id]
        if t in seen_titles:
            continue
        seen_titles.add(t)
        prereq_marks.append({"markId": pm_id, "title": t})
        if len(prereq_marks) >= 6:
            break

    req_companions = [
        {"npcId": nid, "name": req_companions_map[nid]}
        for nid in sorted(req_companions_map.keys())
    ][:4]

    parts = []
    if prereq_marks:
        parts.append("前置任務：" + "、".join("%s(#%d)" % (pm["title"], pm["markId"]) for pm in prereq_marks))
    if req_companions:
        parts.append("需攜帶夥伴：" + "、".join(c["name"] for c in req_companions))
    if req_amity > 0:
        parts.append("好感度 ≥ %d" % req_amity)
    if req_level > 0:
        parts.append("等級 ≥ %d" % req_level)
    prereq_text = "；".join(parts)

    return {
        "prereqMarks": prereq_marks,
        "reqCompanions": req_companions,
        "reqAmity": req_amity,
        "reqLevel": req_level,
        "prereqText": prereq_text,
        "joinNpcIds": join_npc_ids,
        "leaveNpcIds": leave_npc_ids,
        "condNpcIds": cond_npc_ids,
        "touchedMaps": touched_maps,
    }


def classify_stage(q, facts, partner_base_id, partner_reborn_id, partner_extra_ids, is_synthetic_join=False):
    if is_synthetic_join:
        return 1
    title = (q.get("title") or "").strip()
    desc = (q.get("desc") or "").strip()
    text = title + " " + desc
    sub = (q.get("sub") or "").strip()
    pm = int(q.get("primaryMapId", 0) or 0)
    join_ids = facts["joinNpcIds"] if facts else set()
    cond_ids = facts["condNpcIds"] if facts else set()
    touched_maps = facts["touchedMaps"] if facts else set()

    is_reborn = ("轉生" in text) or pm == 12766 or (12766 in touched_maps and partner_reborn_id in cond_ids)
    is_death = (any(kw in text for kw in DEATH_KEYWORDS) or sub == "comp_reborn_death") and not is_reborn
    is_variant_post = (
        (partner_reborn_id > 0 and partner_reborn_id in cond_ids and not is_reborn)
        or any(eid in join_ids or eid in cond_ids for eid in partner_extra_ids)
    )
    is_join = (
        sub == "comp_join"
        or (partner_base_id in join_ids and not is_death and not is_reborn and "溫泉" not in title and "歸隊" not in title)
    )

    if is_reborn:
        return 4
    if is_death:
        return 3
    if is_join:
        return 1
    if is_variant_post:
        return 5
    return 2


def topo_sort_steps(steps, quest_by_mark):
    # Map every markId owned by a step to step indices
    mark_to_step = {}
    for idx, st in enumerate(steps):
        for mk in st["ownMarks"]:
            mark_to_step.setdefault(mk, idx)

    n = len(steps)
    adj = [set() for _ in range(n)]
    indeg = [0] * n
    for idx, st in enumerate(steps):
        for pm in st["prereqMarks"]:
            src = mark_to_step.get(pm["markId"])
            if src is not None and src != idx and idx not in adj[src]:
                adj[src].add(idx)
                indeg[idx] += 1

    # Back-propagate minimum stageRank along prerequisite edges (src -> dst)
    # so a prerequisite quest is never sorted behind the step that requires it.
    eff_stage_rank = [steps[i]["stageRank"] for i in range(n)]
    changed = True
    while changed:
        changed = False
        for src in range(n):
            for dst in adj[src]:
                if eff_stage_rank[src] > eff_stage_rank[dst]:
                    eff_stage_rank[src] = eff_stage_rank[dst]
                    changed = True

    # Tie-breaker: (effStageRank, order, markId)
    def sort_key(i):
        return (eff_stage_rank[i], steps[i]["order"], steps[i]["markId"])

    ready = [i for i in range(n) if indeg[i] == 0]
    ordered = []
    while ready:
        ready.sort(key=sort_key)
        u = ready.pop(0)
        ordered.append(steps[u])
        for v in adj[u]:
            indeg[v] -= 1
            if indeg[v] == 0:
                ready.append(v)

    # Append any remaining cycle nodes deterministically
    if len(ordered) < n:
        seen = set(id(s) for s in ordered)
        rem = [i for i in range(n) if id(steps[i]) not in seen]
        rem.sort(key=sort_key)
        for i in rem:
            ordered.append(steps[i])

    return ordered


def main():
    docs_data_dir = os.path.join(ROOT, "docs", "data")
    server_data_dir = os.path.join(ROOT, "server", "Data")

    print("Loading binary game data...")
    npcs = w.load_npcs(server_data_dir)
    marks = w.load_marks(server_data_dir)
    eve_maps = eqc.parse_all_eve_maps(server_data_dir)
    eve_idx = build_event_index(eve_maps)

    print("Loading existing quests_part1..4.json...")
    quests, companion_joins = load_catalog_quests(docs_data_dir)
    print("Loaded %d quests and %d companionJoins." % (len(quests), len(companion_joins)))

    quest_by_mark = {}
    for q in quests:
        mid = int(q.get("markId", 0) or 0)
        if mid:
            quest_by_mark[mid] = q
        for m in q.get("markIds", []):
            if m and int(m) not in quest_by_mark:
                quest_by_mark[int(m)] = q

    # Map companionJoin entries by petNpcId
    cj_by_npc = {}
    for cj in companion_joins:
        nid = int(cj.get("petNpcId", 0) or 0)
        if nid:
            cj_by_npc.setdefault(nid, []).append(cj)

    quest_prereqs = {}
    quest_facts = {}
    for q in quests:
        mid = int(q.get("markId", 0) or 0)
        if not mid:
            continue
        facts = extract_quest_facts(q, eve_idx, marks, npcs, quest_by_mark)
        quest_facts[mid] = facts
        if facts["prereqMarks"] or facts["reqCompanions"] or facts["reqAmity"] > 0 or facts["reqLevel"] > 0:
            quest_prereqs[str(mid)] = {
                "prereqMarks": facts["prereqMarks"],
                "reqCompanions": facts["reqCompanions"],
                "reqAmity": facts["reqAmity"],
                "reqLevel": facts["reqLevel"],
                "prereqText": facts["prereqText"],
            }

    print("Extracted structured prerequisites for %d quests." % len(quest_prereqs))

    partners_out = []
    for pid, pname, base_npc, reborn_npc, extra_npcs, aliases in PARTNERS:
        npc_set = set([base_npc])
        if reborn_npc > 0:
            npc_set.add(reborn_npc)
        for ex in extra_npcs:
            npc_set.add(ex)

        matched_steps = []
        seen_marks = set()

        for q in quests:
            mid = int(q.get("markId", 0) or 0)
            if not mid or mid in seen_marks:
                continue
            facts = quest_facts.get(mid)
            if not facts:
                continue

            is_misc = bool(q.get("isMisc", False))
            has_direct_join_leave = bool((facts["joinNpcIds"] | facts["leaveNpcIds"]) & npc_set)
            has_cond_npc = bool(facts["condNpcIds"] & npc_set)
            is_reborn_map = int(q.get("primaryMapId", 0) or 0) == 12766 or (12766 in facts["touchedMaps"])
            title = (q.get("title") or "").strip()
            desc = (q.get("desc") or "").strip()
            text = title + " " + desc
            has_alias = any(a in text for a in aliases)

            if is_misc and not ((base_npc in facts["joinNpcIds"]) or (is_reborn_map and (has_cond_npc or has_alias))):
                continue

            if not (has_direct_join_leave or has_cond_npc or has_alias):
                continue

            seen_marks.add(mid)
            stage_rank = classify_stage(q, facts, base_npc, reborn_npc, extra_npcs, is_synthetic_join=False)
            stage_key, stage_label = STAGE_META[stage_rank]
            matched_steps.append({
                "markId": mid,
                "companionNpcId": 0,
                "ownMarks": normalize_own_marks(q),
                "stageRank": stage_rank,
                "stage": stage_key,
                "stageLabel": stage_label,
                "order": int(q.get("order", 999999) or 999999),
                "prereqMarks": facts["prereqMarks"],
                "prereqText": facts["prereqText"],
                "title": title,
            })

        # Ensure every partner has at least their join step from companionJoins if no formal join step matched
        has_join_step = any(s["stageRank"] == 1 for s in matched_steps)
        if not has_join_step:
            cjs = cj_by_npc.get(base_npc, [])
            if cjs:
                cj = cjs[0]
                cj_marks = [int(m) for m in (cj.get("marks") or []) if m]
                matched_steps.append({
                    "markId": 0,
                    "companionNpcId": base_npc,
                    "ownMarks": set(cj_marks),
                    "stageRank": 1,
                    "stage": "join",
                    "stageLabel": STAGE_META[1][1],
                    "order": 0,
                    "prereqMarks": [],
                    "prereqText": "",
                    "title": "夥伴入隊：%s (NpcID:%d)" % (pname, base_npc),
                })

        ordered = topo_sort_steps(matched_steps, quest_by_mark)
        steps_out = []
        for idx, st in enumerate(ordered, start=1):
            steps_out.append({
                "step": idx,
                "stage": st["stage"],
                "stageLabel": st["stageLabel"],
                "markId": st["markId"],
                "companionNpcId": st["companionNpcId"],
                "prereqMarks": st["prereqMarks"],
                "prereqText": st["prereqText"],
            })

        partners_out.append({
            "id": pid,
            "name": pname,
            "npcId": base_npc,
            "rebornNpcId": reborn_npc,
            "steps": steps_out,
        })

    out_path = os.path.join(docs_data_dir, "partner_quests.json")
    payload = {
        "partnerCount": len(partners_out),
        "totalSteps": sum(len(p["steps"]) for p in partners_out),
        "questPrereqCount": len(quest_prereqs),
        "questPrereqs": quest_prereqs,
        "partners": partners_out,
    }
    with open(out_path, "w", encoding="utf-8") as f:
        json.dump(payload, f, ensure_ascii=False, separators=(",", ":"))

    print("Exported %s (%d bytes)" % (out_path, os.path.getsize(out_path)))
    print("Partners: %d, Total steps: %d, Quest prereqs: %d" % (
        payload["partnerCount"], payload["totalSteps"], payload["questPrereqCount"]
    ))

    # Print sample partner lines
    sample_ids = {"roca", "nise", "xiaolan", "elin", "charlotte"}
    for p in partners_out:
        if p["id"] in sample_ids:
            print("\n=== %s (%s, NpcID=%d, steps=%d) ===" % (p["name"], p["id"], p["npcId"], len(p["steps"])))
            for s in p["steps"]:
                q = quest_by_mark.get(s["markId"])
                t = q.get("title") if q else ("夥伴入隊：" + p["name"])
                print("  #%d [%s] mark=%d %s | %s" % (s["step"], s["stageLabel"], s["markId"], t, s["prereqText"]))


if __name__ == "__main__":
    main()
