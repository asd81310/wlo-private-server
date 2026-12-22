#!/usr/bin/env python3
"""
WLO eve.Emg Cross-Map Static Coverage & Reachability Auditor.

Scans all maps in eve.Emg (sec[4] events & sec[9] pre-events) against the
current QuestEventEngine.cs implementation using 3 high-signal rules:
  1. unknown-condition : (w0, w1, op) not covered by QuestEventEngine.EvaluateCondition /
                         battle-result / minigame-result handlers
  2. unknown-action    : EvSubSub dialogPtr (dp) / subcode not handled by
                         QuestEventEngine.AdvanceSession
  3. shadowed-branch   : click-triggered branch strictly unreachable under Interval-SAT
                         and current specificity / pure-state-setup precedence rules

Usage:
  python tools/audit_eve_coverage.py --self-test
  python tools/audit_eve_coverage.py --update-baseline
  python tools/audit_eve_coverage.py --baseline tools/audit_eve_coverage.baseline.json
  python tools/audit_eve_coverage.py --baseline tools/audit_eve_coverage.baseline.json --summary-only
"""
import argparse
import collections
import json
import os
import sys

if hasattr(sys.stdout, "reconfigure"):
    sys.stdout.reconfigure(encoding="utf-8", errors="replace")
if hasattr(sys.stderr, "reconfigure"):
    sys.stderr.reconfigure(encoding="utf-8", errors="replace")

ROOT = os.path.abspath(os.path.join(os.path.dirname(__file__), ".."))
sys.path.insert(0, os.path.join(ROOT, "tools"))
import wlo_inspect as w  # noqa: E402

DEFAULT_DATA_DIR_REL = os.path.join("server", "Data")
DEFAULT_BASELINE_REL = os.path.join("tools", "audit_eve_coverage.baseline.json")

RULE_ORDER = [
    "unknown-condition",
    "unknown-action",
    "shadowed-branch",
    "pre-event-unhandled",
]

# QuestEventEngine.AdvanceSession handled dialogPtr values (dp=6 is not handled)
HANDLED_DP = frozenset({1, 2, 3, 4, 5, 7, 8, 9, 10, 11, 12, 13, 14, 15, 16, 17, 18})
HANDLED_DP1_D1 = frozenset({1, 2, 3, 4, 5, 6, 7, 8, 10, 11})
HANDLED_DP1_D1_1_D2 = frozenset({1, 2, 5, 6, 7})
HANDLED_DP3_D1 = frozenset({1, 2, 3, 4, 5})
HANDLED_DP10_D1 = frozenset({1, 6})
HANDLED_DP12_D1 = frozenset({1, 2, 3})
HANDLED_DP17_D2 = frozenset({1, 2, 3})

# QuestEventEngine.EvaluateCondition whitelists
W0_1_HANDLED_W1 = frozenset({0, 1, 2, 4, 5, 6, 7, 8, 9, 10})
W0_2_HANDLED_W1 = frozenset({1, 2, 4, 5, 6, 7, 8, 9, 10, 11})


def to_posix_rel(abs_path):
    return os.path.relpath(abs_path, ROOT).replace("\\", "/")


# ---------------------------------------------------------------------------
# eve.Emg full-map loader (reusing wlo_inspect parsers)
# ---------------------------------------------------------------------------
def load_all_eve_maps(data_dir):
    """Load sec[4] events and sec[9] pre-events for all maps in eve.Emg."""
    path = w.resolve_data_file(data_dir, "eve.Emg")
    with open(path, "rb") as f:
        d = f.read()

    map_cnt = w.u32(d, 8)
    p = 12
    entries = []
    for _ in range(map_cnt):
        mid = w.u16(d, p)
        dataptr = w.u32(d, p + 4)
        datalen = w.u16(d, p + 8)
        p += 10
        entries.append((mid, dataptr, datalen))

    maps = []
    for mid, base, datalen in entries:
        if datalen < 44 or base + datalen > len(d):
            continue
        tail = base + datalen - 44
        sec = [w.u32(d, tail + i * 4) for i in range(10)]

        events = []
        if sec[4] != 0 and base + sec[4] + 2 <= base + datalen:
            events = w._parse_event_list(d, base + sec[4])

        pre_events = []
        if sec[9] != 0 and base + sec[9] + 2 <= base + datalen:
            pre_events = w._parse_event_list(d, base + sec[9])

        maps.append({
            "map_id": mid,
            "events": events,
            "pre_events": pre_events,
        })
    maps.sort(key=lambda m: m["map_id"])
    return path, maps


# ---------------------------------------------------------------------------
# QuestEventEngine branch parsing & classification helpers
# ---------------------------------------------------------------------------
def parse_branches(ev):
    """Exact mirror of QuestEventEngine.ParseBranches."""
    result = []
    subs = ev.get("subs") or []
    i = 0
    n = len(subs)
    while i < n:
        sub = subs[i]
        items = sub.get("items") or []
        if not items:
            i += 1
            continue
        words = sub.get("words") or []
        conds = [sub]
        cond_count = (words[5] >> 8) if len(words) >= 6 else 1
        if cond_count < 1:
            cond_count = 1
        extra = 0
        while extra < cond_count - 1 and i + 1 < n:
            nxt = subs[i + 1]
            if nxt is None or (nxt.get("items") or []):
                break
            conds.append(nxt)
            i += 1
            extra += 1
        result.append({
            "head": sub,
            "sub_idx": sub.get("sub_idx", 0),
            "conditions": conds,
            "actions": items,
        })
        i += 1
    return result


def is_choice_cond(cond):
    words = cond.get("words") or []
    if len(words) < 2:
        return False
    w0, w1 = words[0], words[1]
    return 0 < w0 < 1000 and 30 <= w1 <= 45


def is_choice_branch_any_cond(branch):
    """Scan all Conditions (not only Head) to exclude menu-choice branches."""
    return any(is_choice_cond(c) for c in branch["conditions"])


def has_battle_sub_step(branches):
    for b in branches:
        for a in b["actions"]:
            if a.get("dp") == 4:
                return True
    return False


def is_battle_result_branch(branch):
    words = branch["head"].get("words") or []
    if len(words) < 4:
        return False
    w0, w1, w2, w3 = words[0], words[1], words[2], words[3]
    return 1 <= w0 < 1000 and w1 in (1, 2) and w2 == 0 and w3 == 0


def get_mini_game_type_mask(branches):
    mask = 0
    for b in branches:
        for a in b["actions"]:
            if a.get("dp") == 9 and 1 <= a.get("d1", 0) <= 5:
                mask |= 1 << (a["d1"] - 1)
    return mask


def is_mini_game_result_condition(branch, cond_idx, mg_mask):
    if mg_mask == 0:
        return False
    conds = branch["conditions"]
    if cond_idx < 0 or cond_idx >= len(conds):
        return False
    words = conds[cond_idx].get("words") or []
    if len(words) < 4:
        return False
    w0, w1, w2 = words[0], words[1], words[2]
    if w0 < 1 or w0 > 5 or w1 != 0 or w2 != 0:
        return False
    if (mg_mask & (1 << (w0 - 1))) == 0:
        return False
    if w0 == 1 and cond_idx != 0:
        return False
    return True


def is_mini_game_result_branch(branch, mg_mask):
    if mg_mask == 0:
        return False
    for idx in range(len(branch["conditions"])):
        if is_mini_game_result_condition(branch, idx, mg_mask):
            return True
    return False


def is_pure_state_setup_branch(branch):
    """Exact mirror of QuestEventEngine.IsPureStateSetupBranch."""
    actions = branch.get("actions") or []
    if not actions:
        return False
    has_mutation = False
    for ss in actions:
        dp = ss.get("dp", 0)
        d1 = ss.get("d1", 0)
        d2 = ss.get("d2", 0)
        if dp in (4, 7, 8, 9):
            return False
        if dp == 1 and d1 in (2, 3):
            return False
        if dp == 2 and d2 in (1, 6):
            return False
        if dp in (5, 17, 14):
            has_mutation = True
    return has_mutation


def branch_mutates_chain_state(branch):
    """True if branch sets session.MutatedState = true so AdvanceSession can chain."""
    for ss in branch.get("actions") or []:
        if ss.get("dp") in (5, 17):
            return True
    return False


def get_branch_specificity(branch):
    """Exact mirror of QuestEventEngine.GetBranchSpecificity."""
    score = 0
    for cond in branch["conditions"]:
        words = cond.get("words") or []
        if len(words) < 4:
            continue
        w0, w1 = words[0], words[1]
        if w0 == 0 or (w0 < 1000 and 30 <= w1 <= 45):
            continue
        score += 1
    return score


# ---------------------------------------------------------------------------
# Rule 1: unknown-condition
# ---------------------------------------------------------------------------
def is_known_condition(cond, map_id, branch, cond_idx, has_battle, mg_mask):
    """Check if condition is handled by QuestEventEngine.EvaluateCondition or battle/minigame result."""
    words = cond.get("words") or []
    if len(words) < 4:
        return False
    w0, w1, w2, w3 = words[0], words[1], words[2], words[3]
    op = w3 & 0xFF

    # 1. Unconditional or choice branch header
    if w0 == 0 or (w0 < 1000 and 30 <= w1 <= 45):
        return True

    # 2. Battle result branch head (when event contains dp == 4)
    if has_battle and cond_idx == 0 and 1 <= w0 < 1000 and w1 in (1, 2) and w2 == 0 and w3 == 0:
        return True

    # 3. MiniGame result condition (when event contains dp == 9, d1 in 1..5)
    if mg_mask != 0 and is_mini_game_result_condition(branch, cond_idx, mg_mask):
        return op <= 6

    # Reject unknown CompareOp codes (> 6) on remaining evaluated conditions
    if op > 6:
        return False

    # 4. Map prop frame state (Pitfall #4: includes w0 == 1 and w0 == 2)
    if w0 < 1000 and w1 == 3:
        return True

    # 5. Quest flag / gather cooldown
    if w0 >= 1000:
        return True

    # 6. Dungeon variable on mapId >= 30000
    if map_id >= 30000 and 1 <= w0 <= 999 and w1 == 1 and w2 == 0 and op != 0:
        return True

    # 7. Player conditions (w0 == 1)
    if w0 == 1:
        if w1 == 0:
            return w2 == 0
        if w1 == 4:
            return w2 >= 10000
        if w1 == 5:
            return True
        return w1 in W0_1_HANDLED_W1

    # 8. Companion / pet conditions (w0 == 2)
    if w0 == 2:
        if w1 >= 10000 and w2 == 0 and op in (5, 6):
            return True
        if w1 >= 1000 and w2 == 0 and w3 == 0:
            return True
        return w1 in W0_2_HANDLED_W1

    # 9. Q-01 dungeon counter condition (w0=3..999, w1!=3)
    if 3 <= w0 <= 999 and w1 != 3:
        return True

    return False


# ---------------------------------------------------------------------------
# Rule 2: unknown-action
# ---------------------------------------------------------------------------
def classify_pre_event_unhandled(act):
    """Return None if action is handled by QuestEventEngine.ApplyPreEvents, else (key, reason)."""
    dp = act.get("dp", 0)
    d1 = act.get("d1", 0)
    d2 = act.get("d2", 0)

    if dp == 2 and d2 in (2, 3, 4, 5, 7, 8):
        return None
    if dp in (3, 5, 17):
        return None
    if dp == 8 and 1 <= d1 <= 4:
        return None
    if dp == 12 and d1 in (2, 3):
        return None
    if dp == 1 and d1 == 1 and d2 in (1, 7):
        return None
    if dp == 1 and d1 == 3:
        return None

    if dp == 13:
        return ("pre:dp=13", "unhandled pre-event dp=13 (cutscene/preload trigger, pending RE)")
    if dp == 18:
        return ("pre:dp=18", "unhandled pre-event dp=18 (dungeon objective metadata, pending RE)")
    if dp == 2 and d2 == 10:
        return ("pre:dp=2:d2=10", "pre-event dp=2 d2=10 (NPC facing via AC 20,1 MODE=11 requires active lock session, skipped in pre-events)")
    if dp == 1:
        return ("pre:dp=1:d1=%d" % d1, "unhandled pre-event dp=1 d1=%d (d2=%d)" % (d1, d2))
    return ("pre:dp=%d:d1=%d:d2=%d" % (dp, d1, d2), "unhandled pre-event dp=%d (d1=%d, d2=%d)" % (dp, d1, d2))


def classify_unknown_action(act):
    """Return None if action is handled by QuestEventEngine.AdvanceSession, else (key, reason)."""
    dp = act.get("dp", 0)
    d1 = act.get("d1", 0)
    d2 = act.get("d2", 0)

    if dp not in HANDLED_DP:
        return (
            "act:dp=%d:d1=%d:d2=%d" % (dp, d1, d2),
            "unhandled dialogPtr dp=%d (d1=%d, d2=%d)" % (dp, d1, d2),
        )

    if dp == 1:
        if d1 not in HANDLED_DP1_D1:
            return (
                "act:dp=1:d1=%d" % d1,
                "unhandled dp=1 d1=%d (sample d2=%d)" % (d1, d2),
            )
        if d1 == 1 and d2 not in HANDLED_DP1_D1_1_D2:
            return (
                "act:dp=1:d1=1:d2=%d" % d2,
                "unhandled dp=1,d1=1 subcode d2=%d" % d2,
            )
        if d1 == 8 and d2 not in (1, 2):
            return (
                "act:dp=1:d1=8:d2=%d" % d2,
                "unhandled dp=1,d1=8 subcode d2=%d" % d2,
            )

    elif dp == 3:
        if d1 not in HANDLED_DP3_D1:
            return (
                "act:dp=3:d1=%d" % d1,
                "unhandled dp=3 companion subcode d1=%d (sample d2=%d)" % (d1, d2),
            )

    elif dp == 9:
        if d1 < 1 or d1 > 22:
            return (
                "act:dp=9:d1=%d" % d1,
                "unhandled dp=9 minigame machine d1=%d" % d1,
            )

    elif dp == 10:
        if d1 not in HANDLED_DP10_D1:
            return (
                "act:dp=10:d1=%d" % d1,
                "unhandled dp=10 subcode d1=%d (sample d2=%d)" % (d1, d2),
            )

    elif dp == 12:
        if d1 not in HANDLED_DP12_D1:
            return (
                "act:dp=12:d1=%d" % d1,
                "unhandled dp=12 disguise subcode d1=%d (sample d2=%d)" % (d1, d2),
            )

    elif dp == 17:
        if d2 not in HANDLED_DP17_D2:
            return (
                "act:dp=17:d2=%d" % d2,
                "unhandled dp=17 dungeon var op d2=%d (sample d1=%d)" % (d2, d1),
            )

    return None


# ---------------------------------------------------------------------------
# Rule 3: Interval-SAT domain engine & shadowed-branch detector
# ---------------------------------------------------------------------------
# A domain over non-negative integers is a sorted list of disjoint inclusive
# intervals [(lo, hi), ...], where lo >= 0 and hi is int >= lo or None (+inf).
UNIV_NONNEG = [(0, None)]
UNIV_BOOL = [(0, 1)]


def _hi_lt(a, b):
    """Compare interval upper bounds where None represents +inf."""
    if a is None:
        return False
    if b is None:
        return True
    return a < b


def _hi_min(a, b):
    if a is None:
        return b
    if b is None:
        return a
    return a if a < b else b


def dom_normalize(intervals):
    cleaned = []
    for lo, hi in intervals:
        if lo < 0:
            lo = 0
        if hi is not None and hi < lo:
            continue
        cleaned.append((lo, hi))
    if not cleaned:
        return []
    cleaned.sort(key=lambda x: x[0])
    merged = [cleaned[0]]
    for lo, hi in cleaned[1:]:
        prev_lo, prev_hi = merged[-1]
        if prev_hi is None:
            break
        if lo <= prev_hi + 1:
            new_hi = None if hi is None else max(prev_hi, hi)
            merged[-1] = (prev_lo, new_hi)
        else:
            merged.append((lo, hi))
    return merged


def dom_and(d1, d2):
    out = []
    i = j = 0
    while i < len(d1) and j < len(d2):
        lo1, hi1 = d1[i]
        lo2, hi2 = d2[j]
        lo = lo1 if lo1 > lo2 else lo2
        hi = _hi_min(hi1, hi2)
        if hi is None or lo <= hi:
            out.append((lo, hi))
        if _hi_lt(hi1, hi2):
            i += 1
        elif _hi_lt(hi2, hi1):
            j += 1
        else:
            i += 1
            j += 1
    return out


def dom_complement(dom, universe):
    """Return universe \\ dom."""
    if not dom:
        return list(universe)
    out = []
    for u_lo, u_hi in universe:
        cur = u_lo
        for d_lo, d_hi in dom:
            if d_hi is not None and d_hi < cur:
                continue
            if u_hi is not None and d_lo > u_hi:
                break
            if d_lo > cur:
                out.append((cur, d_lo - 1))
            if d_hi is None:
                cur = None
                break
            cur = d_hi + 1
            if u_hi is not None and cur > u_hi:
                cur = None
                break
        if cur is not None and (u_hi is None or cur <= u_hi):
            out.append((cur, u_hi))
    return dom_normalize(out)


def dom_is_subset(sub, sup, universe):
    """True iff sub is a subset of sup."""
    if not sub:
        return True
    diff = dom_and(sub, dom_complement(sup, universe))
    return len(diff) == 0


def dom_from_op(op, target, universe=UNIV_NONNEG):
    if op == 1:  # <
        raw = [] if target <= 0 else [(0, target - 1)]
    elif op == 2:  # >
        raw = [(target + 1, None)]
    elif op == 3:  # <=
        raw = [] if target < 0 else [(0, target)]
    elif op == 4:  # >=
        raw = [(max(0, target), None)]
    elif op == 5:  # ==
        raw = [] if target < 0 else [(target, target)]
    elif op == 6:  # !=
        if target < 0:
            raw = [(0, None)]
        elif target == 0:
            raw = [(1, None)]
        else:
            raw = [(0, target - 1), (target + 1, None)]
    else:  # op == 0 default: target == 0 ? actual != 0 : actual == target
        if target == 0:
            raw = [(1, None)]
        else:
            raw = [(target, target)]
    return dom_and(dom_normalize(raw), universe)


def dom_from_inverted_bool_op(op, target):
    """CompareOp(notHas ? 1 : 0, op, target) translated to domain of has in {0, 1}."""
    allowed_not_has = dom_from_op(op, target, UNIV_BOOL)
    vals = []
    for nh in (0, 1):
        if dom_and([(nh, nh)], allowed_not_has):
            h = 1 - nh
            vals.append((h, h))
    return dom_normalize(vals)


def var_universe(var_key):
    kind = var_key[0]
    if kind in ("gather_cd", "vehicle", "equip", "reborn", "has_pet", "has_active_pet"):
        return UNIV_BOOL
    return UNIV_NONNEG


def var_category(var_key):
    kind = var_key[0]
    if kind in ("has_pet", "pet_count", "has_active_pet", "active_pet_npc", "pet_amity", "active_pet_amity", "free_pet_slots"):
        return "pet"
    if kind in ("flag", "gather_cd"):
        return "flag"
    return kind


def condition_to_constraint(cond, map_id):
    """
    Translate a single EvSub condition into:
      ("none", None, None)              -> unconditional / no-op
      ("var", var_key, domain)          -> modeled integer interval constraint
      ("unmodeled", raw_tuple, None)    -> unmodeled condition (handled conservatively)
    """
    words = cond.get("words") or []
    if len(words) < 4:
        return ("none", None, None)
    w0, w1, w2, w3 = words[0], words[1], words[2], words[3]
    w4 = words[4] if len(words) >= 5 else 0
    op = w3 & 0xFF
    target = (w3 >> 8) & 0xFF

    if w0 == 0 or (w0 < 1000 and 30 <= w1 <= 45):
        return ("none", None, None)

    # Prop frame state
    if w0 < 1000 and w1 == 3:
        return ("var", ("prop", w0), dom_from_op(op, target, UNIV_NONNEG))

    # Quest flag / gather cooldown
    if w0 >= 1000:
        if 11008 <= w0 <= 11043 and w2 == 0 and w3 == 0 and w1 in (1, 2):
            dom = [(1, 1)] if w1 == 1 else [(0, 0)]
            return ("var", ("gather_cd", w0), dom)
        if w1 == 2:
            return ("var", ("flag", w0), [(0, 0)])
        if w1 in (1, 5):
            # Active quest flag semantics for < and <= with target > 0
            if (op == 1 or op == 3) and target > 0:
                if op == 1:
                    dom = [] if target <= 1 else [(1, target - 1)]
                else:
                    dom = [(1, target)]
                return ("var", ("flag", w0), dom)
            return ("var", ("flag", w0), dom_from_op(op, target, UNIV_NONNEG))
        return ("none", None, None)

    # Dungeon var on mapId >= 30000
    if map_id >= 30000 and 1 <= w0 <= 999 and w1 == 1 and w2 == 0 and op != 0:
        return ("var", ("dvar", w0), dom_from_op(op, target, UNIV_NONNEG))

    # Player conditions (w0 == 1)
    if w0 == 1:
        if w1 == 0 and w2 == 0:
            if op == 0:
                return ("none", None, None)
            return ("var", ("free_inv",), dom_from_op(op, target, UNIV_NONNEG))
        if w1 == 1:
            if w2 >= 10000:
                return ("var", ("item", w2), dom_from_op(op, target, UNIV_NONNEG))
            if op != 0 and target > 0:
                return ("var", ("level",), dom_from_op(op, target, UNIV_NONNEG))
            if 0 < w2 <= 255 and op == 0:
                return ("var", ("level",), [(w2, None)])
            return ("none", None, None)
        if w1 == 2:
            if op == 0:
                return ("none", None, None)
            gold_target = target | (w4 << 8)
            return ("var", ("gold",), dom_from_op(op, gold_target, UNIV_NONNEG))
        if w1 == 4 and w2 >= 10000:
            if op == 6:
                dom = [(0, 0)]
            elif op in (0, 5):
                dom = [(1, 1)]
            else:
                dom = dom_from_op(op, target, UNIV_BOOL)
            return ("var", ("vehicle", w2), dom)
        if w1 == 5 and w2 >= 10000:
            if op == 6:
                dom = [(0, 0)]
            elif op in (0, 5):
                dom = [(1, 1)]
            else:
                dom = dom_from_op(op, target, UNIV_BOOL)
            return ("var", ("equip", w2), dom)
        if w1 == 6:
            dom = [(1, 1)] if op == 0 else dom_from_op(op, target, UNIV_BOOL)
            return ("var", ("reborn",), dom)
        if w1 == 7:
            if w2 > 0:
                dom = [(w2, None)] if op == 0 else dom_from_op(op, w2, UNIV_NONNEG)
                return ("var", ("gold",), dom)
            if op != 0 and target > 0:
                return ("var", ("gold",), dom_from_op(op, target, UNIV_NONNEG))
            return ("none", None, None)
        if w1 == 8:
            if op == 0:
                if w2 == 0:
                    return ("none", None, None)
                return ("var", ("gender",), [(w2, w2)])
            cmp_t = target if target > 0 else w2
            return ("var", ("gender",), dom_from_op(op, cmp_t, UNIV_NONNEG))
        if w1 == 9:
            if op == 0:
                if w2 == 0:
                    return ("none", None, None)
                return ("var", ("element",), [(w2, w2)])
            cmp_t = target if target > 0 else w2
            return ("var", ("element",), dom_from_op(op, cmp_t, UNIV_NONNEG))
        if w1 == 10:
            if op == 0:
                dom = [(1, None)] if w2 == 0 else [(w2, w2)]
                return ("var", ("job",), dom)
            cmp_t = target if target > 0 else w2
            return ("var", ("job",), dom_from_op(op, cmp_t, UNIV_NONNEG))
        return ("unmodeled", (w0, w1, w2, w3, w4), None)

    # Companion / pet conditions (w0 == 2)
    if w0 == 2:
        if w1 == 5:
            if op == 0:
                return ("none", None, None)
            return ("var", ("free_pet_slots",), dom_from_op(op, target, UNIV_NONNEG))
        if w1 == 1:
            if w2 >= 10000:
                dom = [(1, 1)] if op == 0 else dom_from_op(op, target, UNIV_BOOL)
                return ("var", ("has_pet", w2), dom)
            if op == 0:
                return ("none", None, None)
            return ("var", ("pet_count",), dom_from_op(op, target, UNIV_NONNEG))
        if w1 == 2:
            if w2 >= 10000:
                dom = [(0, 0)] if op == 0 else dom_from_inverted_bool_op(op, target)
                return ("var", ("has_pet", w2), dom)
            if op == 0:
                return ("none", None, None)
            return ("var", ("has_active_pet",), dom_from_op(op, target, UNIV_BOOL))
        if w1 == 6:
            if op == 0:
                return ("none", None, None)
            if w2 == 0:
                target_npc = target | (w4 << 8)
                return ("var", ("active_pet_npc",), dom_from_op(op, target_npc, UNIV_NONNEG))
            return ("var", ("pet_amity", w2), dom_from_op(op, target, UNIV_NONNEG))
        if w1 == 7:
            if op == 0:
                return ("none", None, None)
            if w2 >= 10000:
                return ("var", ("pet_amity", w2), dom_from_op(op, target, UNIV_NONNEG))
            return ("var", ("active_pet_amity",), dom_from_op(op, target, UNIV_NONNEG))
        if w1 == 9:
            if w2 >= 10000:
                dom = [(0, 0)] if op == 0 else dom_from_inverted_bool_op(op, target)
                return ("var", ("has_pet", w2), dom)
            if op == 0:
                return ("none", None, None)
            return ("var", ("has_active_pet",), dom_from_op(op, target, UNIV_BOOL))
        return ("unmodeled", (w0, w1, w2, w3, w4), None)

    # Q-01 dungeon counter (w0=3..999, w1!=3)
    if 3 <= w0 <= 999 and w1 != 3:
        return ("var", ("dvar", w0), dom_from_op(op, target, UNIV_NONNEG))

    return ("unmodeled", (w0, w1, w2, w3, w4), None)


def build_branch_profile(branch, map_id):
    """Build Interval-SAT domain map and metadata for a click-eligible branch."""
    domains = {}
    unmodeled = set()
    unsat = False
    for cond in branch["conditions"]:
        kind, key, dom = condition_to_constraint(cond, map_id)
        if kind == "none":
            continue
        if kind == "unmodeled":
            unmodeled.add(key)
            continue
        if key in domains:
            domains[key] = dom_and(domains[key], dom)
        else:
            domains[key] = dom
        if not domains[key]:
            unsat = True
    return {
        "sub_idx": branch["sub_idx"],
        "domains": domains,
        "unmodeled": unmodeled,
        "unsat": unsat,
        "specificity": get_branch_specificity(branch),
        "is_pure_setup": is_pure_state_setup_branch(branch),
        "chains_on_setup": is_pure_state_setup_branch(branch) and branch_mutates_chain_state(branch),
    }


def profiles_can_coexist(prof_a, prof_b):
    """Return True iff there exists an integer assignment satisfying both A and B."""
    if prof_a["unsat"] or prof_b["unsat"]:
        return False
    dom_a = prof_a["domains"]
    dom_b = prof_b["domains"]
    for var_key, da in dom_a.items():
        if var_key in dom_b:
            if not dom_and(da, dom_b[var_key]):
                return False
    return True


def profile_implies(prof_b, prof_a):
    """Return True iff every state satisfying B necessarily satisfies A (B => A)."""
    # Unmodeled conditions in A must appear verbatim in B to prove implication
    if not prof_a["unmodeled"].issubset(prof_b["unmodeled"]):
        return False
    dom_b = prof_b["domains"]
    for var_key, da in prof_a["domains"].items():
        univ = var_universe(var_key)
        db = dom_b.get(var_key, univ)
        if not dom_is_subset(db, da, univ):
            return False
    return True


def extra_condition_categories(prof_a, prof_b):
    """Summarize variable categories where B adds or tightens constraints beyond A."""
    cats = set()
    dom_a = prof_a["domains"]
    for var_key, db in prof_b["domains"].items():
        univ = var_universe(var_key)
        da = dom_a.get(var_key, univ)
        if not dom_is_subset(da, db, univ):
            cats.add(var_category(var_key))
    if prof_b["unmodeled"] - prof_a["unmodeled"]:
        cats.add("unmodeled")
    return sorted(cats) if cats else ["other"]


# ---------------------------------------------------------------------------
# Full audit runner
# ---------------------------------------------------------------------------
def audit_maps(maps):
    unknown_conds = collections.defaultdict(lambda: {"count": 0, "samples": []})
    unknown_acts = collections.defaultdict(lambda: {"count": 0, "samples": [], "reason": ""})
    pre_unhandled = collections.defaultdict(lambda: {"count": 0, "samples": [], "reason": ""})
    shadowed_findings = []

    overlap_stats = {
        "strict_subset": 0,
        "partial_overlap": 0,
        "by_extra_type": collections.Counter(),
        "samples": [],
    }

    stats = {
        "maps": len(maps),
        "events": 0,
        "pre_events": 0,
        "branches": 0,
        "conditions": 0,
        "actions": 0,
    }

    for m in maps:
        map_id = m["map_id"]

        # Scan sec[4] events and sec[9] pre_events
        event_groups = [
            ("ev", m.get("events") or [], False),
            ("pre", m.get("pre_events") or [], True),
        ]
        for prefix, ev_list, is_pre in event_groups:
            if is_pre:
                stats["pre_events"] += len(ev_list)
            else:
                stats["events"] += len(ev_list)

            for ev in ev_list:
                ev_id = ev.get("click_id", 0)
                branches = parse_branches(ev)
                stats["branches"] += len(branches)
                has_battle = False if is_pre else has_battle_sub_step(branches)
                mg_mask = 0 if is_pre else get_mini_game_type_mask(branches)

                # Rules 1 & 2 across all branches
                for b in branches:
                    sub_idx = b["sub_idx"]
                    loc = "map=%d:%s=%d:SUB#%d" % (map_id, prefix, ev_id, sub_idx)

                    for c_idx, cond in enumerate(b["conditions"]):
                        stats["conditions"] += 1
                        if not is_known_condition(cond, map_id, b, c_idx, has_battle, mg_mask):
                            words = cond.get("words") or [0, 0, 0, 0]
                            w0 = words[0] if len(words) > 0 else 0
                            w1 = words[1] if len(words) > 1 else 0
                            op = (words[3] & 0xFF) if len(words) > 3 else 0
                            key = "cond:w0=%d:w1=%d:op=%d" % (w0, w1, op)
                            rec = unknown_conds[key]
                            rec["count"] += 1
                            if len(rec["samples"]) < 5 and loc not in rec["samples"]:
                                rec["samples"].append(loc)

                    for act in b["actions"]:
                        stats["actions"] += 1
                        res = classify_unknown_action(act)
                        if res is not None:
                            key, reason = res
                            rec = unknown_acts[key]
                            rec["count"] += 1
                            if not rec["reason"]:
                                rec["reason"] = reason
                            if len(rec["samples"]) < 5 and loc not in rec["samples"]:
                                rec["samples"].append(loc)
                        if is_pre:
                            pre_res = classify_pre_event_unhandled(act)
                            if pre_res is not None:
                                pkey, preason = pre_res
                                prec = pre_unhandled[pkey]
                                prec["count"] += 1
                                if not prec["reason"]:
                                    prec["reason"] = preason
                                if len(prec["samples"]) < 5 and loc not in prec["samples"]:
                                    prec["samples"].append(loc)

                # Rule 3: shadowed-branch (click-triggered sec[4] events only)
                if is_pre:
                    continue

                click_profiles = []
                for b in branches:
                    if not b["actions"]:
                        continue
                    if is_choice_branch_any_cond(b):
                        continue
                    if has_battle and is_battle_result_branch(b):
                        continue
                    if mg_mask != 0 and is_mini_game_result_branch(b, mg_mask):
                        continue
                    click_profiles.append(build_branch_profile(b, map_id))

                n_clk = len(click_profiles)
                for j in range(1, n_clk):
                    prof_b = click_profiles[j]
                    if prof_b["unsat"]:
                        continue
                    shadowed_by = None
                    for i in range(j):
                        prof_a = click_profiles[i]
                        if not profiles_can_coexist(prof_a, prof_b):
                            continue

                        b_implies_a = profile_implies(prof_b, prof_a)
                        # Check if A strictly shadows B
                        if b_implies_a and not prof_a["chains_on_setup"]:
                            if prof_a["is_pure_setup"] or prof_a["specificity"] >= prof_b["specificity"]:
                                shadowed_by = prof_a
                                break

                        # Informational: simultaneously satisfiable where B has higher specificity
                        if not prof_a["is_pure_setup"] and prof_b["specificity"] > prof_a["specificity"]:
                            if b_implies_a:
                                overlap_stats["strict_subset"] += 1
                                ov_kind = "strict_subset"
                            else:
                                overlap_stats["partial_overlap"] += 1
                                ov_kind = "partial_overlap"
                            cats = extra_condition_categories(prof_a, prof_b)
                            for c in cats:
                                overlap_stats["by_extra_type"][c] += 1
                            if len(overlap_stats["samples"]) < 10:
                                overlap_stats["samples"].append(
                                    "map=%d:ev=%d:SUB#%d<SUB#%d (%s, spec %d<%d, extra=%s)" % (
                                        map_id, ev_id, prof_a["sub_idx"], prof_b["sub_idx"],
                                        ov_kind, prof_a["specificity"], prof_b["specificity"],
                                        ",".join(cats),
                                    )
                                )

                    if shadowed_by is not None:
                        key = "map=%d:ev=%d:SUB#%d->SUB#%d" % (
                            map_id, ev_id, shadowed_by["sub_idx"], prof_b["sub_idx"]
                        )
                        shadowed_findings.append({
                            "key": key,
                            "detail": "SUB#%d (spec=%d) strictly shadows SUB#%d (spec=%d)" % (
                                shadowed_by["sub_idx"], shadowed_by["specificity"],
                                prof_b["sub_idx"], prof_b["specificity"],
                            ),
                        })

    cond_items = []
    for key in sorted(unknown_conds.keys()):
        rec = unknown_conds[key]
        cond_items.append({
            "key": key,
            "count": rec["count"],
            "detail": "count=%d samples=[%s]" % (rec["count"], ", ".join(rec["samples"])),
        })

    act_items = []
    for key in sorted(unknown_acts.keys()):
        rec = unknown_acts[key]
        act_items.append({
            "key": key,
            "count": rec["count"],
            "detail": "%s | count=%d samples=[%s]" % (rec["reason"], rec["count"], ", ".join(rec["samples"])),
        })

    shadow_dedup = {}
    for item in shadowed_findings:
        if item["key"] not in shadow_dedup:
            shadow_dedup[item["key"]] = item
    shadow_items = sorted(shadow_dedup.values(), key=lambda x: x["key"])

    pre_items = []
    for key in sorted(pre_unhandled.keys()):
        rec = pre_unhandled[key]
        pre_items.append({
            "key": key,
            "count": rec["count"],
            "detail": "%s | count=%d samples=[%s]" % (rec["reason"], rec["count"], ", ".join(rec["samples"])),
        })

    results = {
        "unknown-condition": cond_items,
        "unknown-action": act_items,
        "shadowed-branch": shadow_items,
        "pre-event-unhandled": pre_items,
    }
    return results, stats, overlap_stats


# ---------------------------------------------------------------------------
# Baseline helpers
# ---------------------------------------------------------------------------
def build_baseline_payload(results):
    rules_map = {}
    for rule in RULE_ORDER:
        rules_map[rule] = sorted(item["key"] for item in results[rule])
    return {
        "version": 1,
        "description": "Baseline for tools/audit_eve_coverage.py. Only NEW violations outside this baseline fail the check.",
        "rules": rules_map,
    }


# ---------------------------------------------------------------------------
# Self-test (synthetic in-memory EvEvent suite, zero data files required)
# ---------------------------------------------------------------------------
def _mk_sub(sub_idx, words, items=None):
    w6 = list(words) + [0] * max(0, 6 - len(words))
    return {
        "sub_idx": sub_idx,
        "words": w6[:6],
        "dwords": [0, 0],
        "items": list(items) if items else [],
    }


def _mk_act(dp, d1=0, d2=0, d3=0, d4=0, dw1=0):
    return {
        "idx": 0, "dp": dp, "d1": d1, "d2": d2, "d3": d3, "d4": d4,
        "dw1": dw1, "dw2": 0, "dw3": 0,
    }


def run_self_test():
    """Run synthetic in-memory tests covering all 3 rules and edge cases."""
    failures = []

    def check(cond, msg):
        if not cond:
            failures.append(msg)

    # Case 1: Known conditions (player, pet, prop, flag, dungeon var, battle result, minigame result, Q-01 w0=3..9)
    # + 2 unknown conditions: (w0=1, w1=99, op=5) and (w0=2, w1=8, op=5)
    ev_conds = {
        "click_id": 1,
        "ubyte1": 0,
        "subs": [
            # Battle trigger + win/lose branches
            _mk_sub(1, [0, 0, 0, 0, 0, 1 << 8], [_mk_act(4, 0, 1)]),
            _mk_sub(2, [1, 1, 0, 0, 0, 1 << 8], [_mk_act(5, 10001, 1, 0, 256)]),  # battle win
            _mk_sub(3, [1, 2, 0, 0, 0, 1 << 8], [_mk_act(1, 2, 100)]),            # battle lose
            # Choice branch header
            _mk_sub(4, [10, 30, 0, 0, 0, 1 << 8], [_mk_act(1, 2, 101)]),
            # Prop state w0=1, w1=3
            _mk_sub(5, [1, 3, 0, 5, 0, 1 << 8], [_mk_act(2, 1, 5, 0, 256)]),
            # Player item count w0=1, w1=1, w2=30028, >=1
            _mk_sub(6, [1, 1, 30028, (1 << 8) | 4, 0, 1 << 8], [_mk_act(1, 2, 102)]),
            # Pet amity w0=2, w1=7, w2=14242, >79
            _mk_sub(7, [2, 7, 14242, (79 << 8) | 2, 0, 1 << 8], [_mk_act(1, 2, 103)]),
            # Q-01 dungeon counter w0=5, w1=1, w2=0, ==1
            _mk_sub(8, [5, 1, 0, (1 << 8) | 5, 0, 1 << 8], [_mk_act(1, 2, 104)]),
            # Unknown player condition w0=1, w1=99, op=5
            _mk_sub(9, [1, 99, 0, (1 << 8) | 5, 0, 1 << 8], [_mk_act(1, 2, 105)]),
            # Unknown pet condition w0=2, w1=99, op=5
            _mk_sub(10, [2, 99, 0, (1 << 8) | 5, 0, 1 << 8], [_mk_act(1, 2, 106)]),
        ],
    }

    # Case 2: MiniGame event (dp=9, d1=2) with minigame result condition (w0=2, w1=0, w2=0, w3=5)
    ev_mg = {
        "click_id": 2,
        "ubyte1": 0,
        "subs": [
            _mk_sub(1, [0, 0, 0, 0, 0, 1 << 8], [_mk_act(9, 2, 0, 0, 0)]),
            _mk_sub(2, [2, 0, 0, 5, 0, 1 << 8], [_mk_act(1, 2, 200)]),
        ],
    }

    # Case 3: Unknown actions (dp=0, dp=6, dp=19, dp=1 d1=9, dp=1 d1=1 d2=99)
    ev_acts = {
        "click_id": 3,
        "ubyte1": 0,
        "subs": [
            _mk_sub(1, [10010, 2, 0, 0, 0, 1 << 8], [
                _mk_act(0, 1, 2),
                _mk_act(6, 1, 2),
                _mk_act(19, 1, 2),
                _mk_act(1, 9, 500),
                _mk_act(1, 1, 99),
                _mk_act(1, 1, 1, 30028, 256),  # valid GiveItem
                _mk_act(18, 1, 1, 10001, 256), # valid DungeonObjectiveMeta
            ]),
        ],
    }

    # Case 4: Shadowed branch vs specificity-rescued vs mutually exclusive vs pure-state-setup
    ev_shadow = {
        "click_id": 4,
        "ubyte1": 0,
        "subs": [
            # SUB#1: flag 20001 >= 1 (spec=1, interactive dialog)
            _mk_sub(1, [20001, 1, 0, (1 << 8) | 4, 0, 1 << 8], [_mk_act(1, 2, 300)]),
            # SUB#2: flag 20001 == 2 (spec=1, interactive dialog) -> STRICTLY SHADOWED by SUB#1!
            _mk_sub(2, [20001, 1, 0, (2 << 8) | 5, 0, 1 << 8], [_mk_act(1, 2, 301)]),
            # SUB#3: flag 20001 >= 1 AND item 30028 >= 1 (spec=2) -> RESCUED by specificity!
            _mk_sub(3, [20001, 1, 0, (1 << 8) | 4, 0, 2 << 8], [_mk_act(1, 2, 302)]),
            _mk_sub(4, [1, 1, 30028, (1 << 8) | 4, 0, 0], []),
            # SUB#5: flag 20001 == 0 (w1=2, !HasQuestFlag) -> MUTUALLY EXCLUSIVE with SUB#1!
            _mk_sub(5, [20001, 2, 0, 0, 0, 1 << 8], [_mk_act(1, 2, 303)]),
        ],
    }

    # Case 5: Active flag `<` semantics (flag < 5 means 1..4, NOT 0) vs w1=2 (flag == 0) -> mutually exclusive!
    ev_active_lt = {
        "click_id": 5,
        "ubyte1": 0,
        "subs": [
            _mk_sub(1, [20002, 1, 0, (5 << 8) | 1, 0, 1 << 8], [_mk_act(1, 2, 400)]),  # flag in [1, 4]
            _mk_sub(2, [20002, 2, 0, 0, 0, 1 << 8], [_mk_act(1, 2, 401)]),             # flag == 0 (disjoint!)
        ],
    }

    # Case 6: Pure state-setup prefix (dp=5 only) chains to SUB#2 -> NOT strictly unreachable!
    ev_setup_chain = {
        "click_id": 6,
        "ubyte1": 0,
        "subs": [
            _mk_sub(1, [20003, 1, 0, (1 << 8) | 4, 0, 1 << 8], [_mk_act(5, 20003, 2)]),
            _mk_sub(2, [20003, 1, 0, (1 << 8) | 4, 0, 1 << 8], [_mk_act(1, 2, 500)]),
        ],
    }

    # Case 7: Companion has_pet (2,1,14162) vs not_has_pet (2,9,14162) -> mutually exclusive!
    ev_pet_mutex = {
        "click_id": 7,
        "ubyte1": 0,
        "subs": [
            _mk_sub(1, [2, 1, 14162, 0, 0, 1 << 8], [_mk_act(1, 2, 600)]),
            _mk_sub(2, [2, 9, 14162, 0, 0, 1 << 8], [_mk_act(1, 2, 601)]),
        ],
    }

    # Case 8: Choice condition in non-Head position (Conditions[1]) must be excluded from Rule 3
    ev_choice_nonhead = {
        "click_id": 8,
        "ubyte1": 0,
        "subs": [
            _mk_sub(1, [20004, 1, 0, (1 << 8) | 4, 0, 2 << 8], [_mk_act(1, 2, 700)]),
            _mk_sub(2, [10, 30, 0, 0, 0, 0], []),
            _mk_sub(3, [20004, 1, 0, (1 << 8) | 4, 0, 2 << 8], [_mk_act(1, 2, 701)]),
            _mk_sub(4, [10, 31, 0, 0, 0, 0], []),
        ],
    }

    # Case 9: Dungeon map (>= 30000) dvar < 15 vs >= 15 -> mutually exclusive
    ev_dungeon = {
        "click_id": 1,
        "ubyte1": 0,
        "subs": [
            _mk_sub(1, [1, 1, 0, (15 << 8) | 1, 0, 1 << 8], [_mk_act(1, 2, 800)]),
            _mk_sub(2, [1, 1, 0, (15 << 8) | 4, 0, 1 << 8], [_mk_act(1, 2, 801)]),
        ],
    }

    pre_ev_test = {
        "click_id": 1,
        "ubyte1": 0,
        "subs": [
            _mk_sub(1, [0, 0, 0, 0, 0, 1 << 8], [
                _mk_act(12, 2, 14001),       # handled: disguise
                _mk_act(12, 3, 0),           # handled: clear disguise
                _mk_act(1, 1, 1, 30028, 256),# handled: give item
                _mk_act(1, 3, 1),            # handled: warp kick
                _mk_act(13, 1, 0),           # unhandled (baseline)
                _mk_act(18, 1, 1, 10001, 256), # unhandled (baseline)
                _mk_act(2, 1, 4, 0, 0),      # unhandled (baseline)
                _mk_act(15, 1, 2),           # unhandled (new)
            ]),
        ],
    }

    synthetic_maps = [
        {
            "map_id": 12000,
            "events": [ev_conds, ev_mg, ev_acts, ev_shadow, ev_active_lt, ev_setup_chain, ev_pet_mutex, ev_choice_nonhead],
            "pre_events": [pre_ev_test],
        },
        {
            "map_id": 30000,
            "events": [ev_dungeon],
            "pre_events": [],
        },
    ]

    results, _, _ = audit_maps(synthetic_maps)

    cond_keys = {x["key"] for x in results["unknown-condition"]}
    expected_conds = {"cond:w0=1:w1=99:op=5", "cond:w0=2:w1=99:op=5"}
    check(cond_keys == expected_conds, "Rule 1 mismatch: got %s, expected %s" % (sorted(cond_keys), sorted(expected_conds)))

    act_keys = {x["key"] for x in results["unknown-action"]}
    expected_acts = {
        "act:dp=0:d1=1:d2=2",
        "act:dp=6:d1=1:d2=2",
        "act:dp=19:d1=1:d2=2",
        "act:dp=1:d1=9",
        "act:dp=1:d1=1:d2=99",
    }
    check(act_keys == expected_acts, "Rule 2 mismatch: got %s, expected %s" % (sorted(act_keys), sorted(expected_acts)))

    shadow_keys = {x["key"] for x in results["shadowed-branch"]}
    expected_shadows = {"map=12000:ev=4:SUB#1->SUB#2"}
    check(shadow_keys == expected_shadows, "Rule 3 mismatch: got %s, expected %s" % (sorted(shadow_keys), sorted(expected_shadows)))

    pre_keys = {x["key"] for x in results["pre-event-unhandled"]}
    expected_pre = {"pre:dp=13", "pre:dp=18", "pre:dp=15:d1=1:d2=2"}
    check(pre_keys == expected_pre, "Rule 4 mismatch: got %s, expected %s" % (sorted(pre_keys), sorted(expected_pre)))

    # Isolated check of specificity-rescued overlap stats on ev_shadow
    _, _, shadow_ov = audit_maps([{"map_id": 12000, "events": [ev_shadow], "pre_events": []}])
    check(
        shadow_ov["strict_subset"] == 1
        and shadow_ov["partial_overlap"] == 1
        and shadow_ov["by_extra_type"]["item"] == 2,
        "Rule 3 specificity-rescued stats mismatch: %s" % (shadow_ov,),
    )

    print("========================================================================")
    print("  WLO eve.Emg Coverage Audit -- Self-Test")
    print("========================================================================")
    if failures:
        for msg in failures:
            print("  [FAIL] %s" % msg)
        print("SELF-TEST FAILED (%d failure(s))." % len(failures))
        return 1

    print("  [PASS] unknown-condition : detected %d synthetic unknown(s), 0 false positives" % len(cond_keys))
    print("  [PASS] unknown-action    : detected %d synthetic unknown(s), 0 false positives" % len(act_keys))
    print("  [PASS] shadowed-branch   : detected SUB#1->SUB#2, rescued SUB#3 (spec=2), ignored mutex/setup-chain")
    print("  [PASS] pre-event-unhandled: detected %d unhandled pre-event action(s), 0 false positives" % len(pre_keys))
    print("SELF-TEST PASS.")
    return 0


# ---------------------------------------------------------------------------
# Main CLI
# ---------------------------------------------------------------------------
def main():
    ap = argparse.ArgumentParser(description="WLO eve.Emg static coverage & reachability auditor.")
    ap.add_argument(
        "--data-dir",
        default=DEFAULT_DATA_DIR_REL,
        help="Path to server/Data containing eve.Emg (default: server/Data relative to repo root).",
    )
    ap.add_argument(
        "--require-data",
        action="store_true",
        help="Exit non-zero if eve.Emg cannot be found instead of skipping safely.",
    )
    ap.add_argument(
        "--baseline",
        default=DEFAULT_BASELINE_REL,
        help="Path to baseline JSON (default: tools/audit_eve_coverage.baseline.json).",
    )
    ap.add_argument(
        "--update-baseline",
        action="store_true",
        help="Scan all maps and write/update baseline JSON, then exit 0.",
    )
    ap.add_argument(
        "--summary-only",
        action="store_true",
        help="Print concise summary output (for dev.ps1).",
    )
    ap.add_argument(
        "--self-test",
        action="store_true",
        help="Run built-in synthetic in-memory self-tests (no eve.Emg required).",
    )
    args = ap.parse_args()

    if args.self_test:
        return run_self_test()

    data_dir_abs = args.data_dir if os.path.isabs(args.data_dir) else os.path.join(ROOT, args.data_dir)
    try:
        eve_path, maps = load_all_eve_maps(data_dir_abs)
    except FileNotFoundError as exc:
        if args.require_data:
            print("ERROR: %s" % exc)
            return 2
        print("INFO: eve.Emg not found in %s; skipping eve.Emg static audit (use --require-data to fail)." % data_dir_abs)
        return 0

    results, stats, overlap_stats = audit_maps(maps)

    baseline_abs = args.baseline if os.path.isabs(args.baseline) else os.path.join(ROOT, args.baseline)
    if args.update_baseline:
        payload = build_baseline_payload(results)
        parent = os.path.dirname(baseline_abs)
        if parent:
            os.makedirs(parent, exist_ok=True)
        with open(baseline_abs, "w", encoding="utf-8", newline="\n") as f:
            json.dump(payload, f, ensure_ascii=False, indent=2)
            f.write("\n")
        total = sum(len(results[r]) for r in RULE_ORDER)
        print("========================================================================")
        print("  WLO eve.Emg Static Coverage Audit -- Baseline Updated")
        print("========================================================================")
        print("  Source : %s (%d maps, %d events, %d pre-events)" % (
            eve_path, stats["maps"], stats["events"], stats["pre_events"]))
        for rule in RULE_ORDER:
            print("  %-22s : %d item(s)" % (rule, len(results[rule])))
            if not args.summary_only:
                for item in results[rule][:20]:
                    print("    - %s (%s)" % (item["key"], item["detail"]))
                if len(results[rule]) > 20:
                    print("    ... (%d more)" % (len(results[rule]) - 20))
        print("Saved baseline (%d total) to %s" % (total, to_posix_rel(baseline_abs)))
        return 0

    baseline_loaded = False
    baseline_rules = {}
    if os.path.isfile(baseline_abs):
        with open(baseline_abs, "r", encoding="utf-8") as f:
            data = json.load(f)
        baseline_rules = data.get("rules", {})
        baseline_loaded = True

    print("========================================================================")
    print("  WLO eve.Emg Static Coverage & Reachability Audit")
    print("========================================================================")
    print("  Source : %s (%d maps, %d events, %d pre-events, %d branches)" % (
        eve_path, stats["maps"], stats["events"], stats["pre_events"], stats["branches"]))
    if not baseline_loaded:
        print("  Notice : baseline not found (%s); reporting all findings without failing." % args.baseline)
        print("           Run with --update-baseline to initialize baseline.")

    new_violations = []
    resolved_items = []
    total_found = 0

    for rule in RULE_ORDER:
        items = results[rule]
        total_found += len(items)
        base_set = set(baseline_rules.get(rule, [])) if baseline_loaded else set()
        cur_keys = {x["key"] for x in items}

        rule_new = [x for x in items if x["key"] not in base_set] if baseline_loaded else []
        rule_base = [x for x in items if x["key"] in base_set] if baseline_loaded else []
        rule_resolved = sorted(base_set - cur_keys) if baseline_loaded else []

        status = "FAIL" if rule_new else "PASS"
        print("  [%-4s] %-22s | total=%4d  baseline=%4d  new=%4d" % (
            status, rule, len(items), len(rule_base), len(rule_new)))

        display_list = rule_new if baseline_loaded else items
        if not args.summary_only:
            for item in display_list[:50]:
                tag = "[NEW]" if baseline_loaded else "[FIND]"
                print("         %s %s | %s" % (tag, item["key"], item["detail"]))
            if len(display_list) > 50:
                print("         ... (%d more)" % (len(display_list) - 50))
        elif rule_new:
            for item in rule_new[:15]:
                print("         [NEW] %s | %s" % (item["key"], item["detail"]))
            if len(rule_new) > 15:
                print("         ... (%d more)" % (len(rule_new) - 15))

        for item in rule_new:
            new_violations.append((rule, item))
        for k in rule_resolved:
            resolved_items.append((rule, k))

    if not args.summary_only:
        ov_total = overlap_stats["strict_subset"] + overlap_stats["partial_overlap"]
        print("\n--- [INFO] Specificity-Rescued Overlaps (%d total: strict_subset=%d, partial_overlap=%d) ---" % (
            ov_total, overlap_stats["strict_subset"], overlap_stats["partial_overlap"]))
        if overlap_stats["by_extra_type"]:
            parts = ["%s=%d" % (k, v) for k, v in sorted(overlap_stats["by_extra_type"].items(), key=lambda kv: (-kv[1], kv[0]))]
            print("  Extra condition types : %s" % ", ".join(parts))
        for s in overlap_stats["samples"]:
            print("  sample: %s" % s)

    if resolved_items and not args.summary_only:
        print("\n--- Resolved Baseline Entries (%d) ---" % len(resolved_items))
        for rule, k in resolved_items[:30]:
            print("  [FIXED] [%s] %s (consider running --update-baseline)" % (rule, k))
        if len(resolved_items) > 30:
            print("  ... (%d more)" % (len(resolved_items) - 30))
    elif resolved_items:
        print("  [INFO] %d baseline entry(s) resolved (run without --summary-only or --update-baseline)." % len(resolved_items))

    print("")
    if not baseline_loaded:
        print("AUDIT INFO: %d total finding(s) (no baseline; run --update-baseline to enforce)." % total_found)
        return 0
    if new_violations:
        print("AUDIT FAILED: %d new violation(s) beyond baseline." % len(new_violations))
        return 1
    print("AUDIT PASS: 0 new violations (total tracked=%d)." % total_found)
    return 0


if __name__ == "__main__":
    sys.exit(main())
