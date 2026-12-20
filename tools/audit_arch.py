#!/usr/bin/env python3
"""
WLO Cross-Module Static Architecture Auditor (Zero-DB, Zero-Network).

Catches five recurring architecture bug classes before runtime/live testing:
  1. session-cleanup            : static (Concurrent)?Dictionary<uint, ...> fields not cleaned in WorldServer.CleanupPlayerSession
  2. missing-client-sync        : direct Player.GainExp(...) without Send8_1 or RebornPetInPlace(...) without RefreshRebornPetClient in the same method
  3. swallow-exception-critical : empty catch { } blocks in ActionCodes / QuestEventEngine / MallBoxHelper wrapping RemoveItem / SavePetsNow / SetGold
  4. duplicate-ac-sub           : duplicate AC<N> class / ID definitions or duplicate `case N:` labels inside the same switch block in AC*.cs
  5. battle-stat-sync           : direct .CurHP/.CurSP mutations in BattleManager.cs without matching SyncBattleActorHp/SyncBattleActorSp/SyncMobHp/BroadcastBattleStat (+ SendPetStat for pets)

Usage:
  python tools/audit_arch.py --baseline tools/audit_arch.baseline.json
  python tools/audit_arch.py --update-baseline
  python tools/audit_arch.py --update-baseline --baseline tools/audit_arch.baseline.json
"""
import argparse
import collections
import json
import os
import re
import sys

ROOT = os.path.abspath(os.path.join(os.path.dirname(__file__), '..'))
SERVER_SRC = os.path.join(ROOT, 'server_src')
WORLD_SERVER_REL = 'server_src/WonderlandPrivateServer/Server/WorldServer.cs'
BATTLE_MANAGER_REL = 'server_src/WonderlandPrivateServer/Server/BattleManager.cs'
DEFAULT_BASELINE_REL = 'tools/audit_arch.baseline.json'

RULE_ORDER = [
    'session-cleanup',
    'missing-client-sync',
    'swallow-exception-critical',
    'duplicate-ac-sub',
    'battle-stat-sync',
]

BATTLE_STAT_SYNC_EXEMPT_METHODS = set([
    'FinishBattle',
    'StartWildBattle',
    'StartWildBattleVariant',
    'StartEventBattle',
    'StartPvpBattle',
    'StartBattle',
    'ApplyParticipantFleeSuccess',
    'OnPlayerPetSwitch',
    'TestRoundMode',
])

NO_BATTLE_SYNC_RE = re.compile(r'\[\s*NO-BATTLE-SYNC\s*\]', re.IGNORECASE)

NON_CHARID_HINT_RE = re.compile(
    r'\b(?:mapid|itemid|npcid|skillid|questid|warpid|sceneid|trafficid|templateid|mobid|guildid|roomid)\b',
    re.IGNORECASE,
)

EXEMPT_TAG_RE = re.compile(r'\[\s*(?:GLOBAL-CACHE|SESSION-PERSIST)\s*\]', re.IGNORECASE)


def to_posix_rel(abs_path):
    return os.path.relpath(abs_path, ROOT).replace('\\', '/')


def read_text(abs_path):
    if not os.path.exists(abs_path):
        return ''
    with open(abs_path, 'r', encoding='utf-8-sig', errors='replace') as f:
        return f.read()


def iter_cs_files(base_dir):
    out = []
    for dirpath, _, filenames in os.walk(base_dir):
        for fn in sorted(filenames):
            if fn.endswith('.cs'):
                out.append(os.path.join(dirpath, fn))
    out.sort()
    return out


def strip_comments_and_strings(code, keep_strings=True):
    """Strip C# // and /* */ comments while preserving exact line numbers."""
    out = []
    i = 0
    n = len(code)
    while i < n:
        c = code[i]
        if c == '@' and i + 1 < n and code[i + 1] == '"':
            # Verbatim string @"..."
            out.append('@"' if keep_strings else '  ')
            i += 2
            while i < n:
                ch = code[i]
                if ch == '"':
                    if i + 1 < n and code[i + 1] == '"':
                        out.append('""' if keep_strings else '  ')
                        i += 2
                        continue
                    out.append('"' if keep_strings else ' ')
                    i += 1
                    break
                out.append(ch if (keep_strings or ch == '\n') else ' ')
                i += 1
        elif c == '"' or c == "'":
            quote = c
            out.append(c if keep_strings else ' ')
            i += 1
            while i < n:
                ch = code[i]
                if ch == '\\' and i + 1 < n:
                    nxt = code[i + 1]
                    if keep_strings:
                        out.append(ch)
                        out.append(nxt)
                    else:
                        out.append(' ')
                        out.append('\n' if nxt == '\n' else ' ')
                    i += 2
                    continue
                out.append(ch if (keep_strings or ch == '\n') else ' ')
                i += 1
                if ch == quote:
                    break
        elif c == '/' and i + 1 < n and code[i + 1] == '/':
            while i < n and code[i] != '\n':
                out.append(' ')
                i += 1
        elif c == '/' and i + 1 < n and code[i + 1] == '*':
            out.append('  ')
            i += 2
            while i < n:
                if code[i] == '*' and i + 1 < n and code[i + 1] == '/':
                    out.append('  ')
                    i += 2
                    break
                out.append('\n' if code[i] == '\n' else ' ')
                i += 1
        else:
            out.append(c)
            i += 1
    return ''.join(out)


def find_matching_close_brace(code, open_idx):
    depth = 0
    n = len(code)
    for i in range(open_idx, n):
        ch = code[i]
        if ch == '{':
            depth += 1
        elif ch == '}':
            depth -= 1
            if depth == 0:
                return i
    return -1


def find_matching_open_brace(code, close_idx):
    depth = 0
    for i in range(close_idx, -1, -1):
        ch = code[i]
        if ch == '}':
            depth += 1
        elif ch == '{':
            depth -= 1
            if depth == 0:
                return i
    return -1


def extract_method_spans(clean_code):
    """
    Extract approximate C# method/constructor body spans (start_brace, end_brace, method_name)
    from comment-and-string-stripped code.
    """
    # Match method signatures like: [modifiers] ReturnType MethodName(...) {
    sig_re = re.compile(
        r'(?:^|\n)[ \t]*(?:(?:public|private|internal|protected|static|virtual|override|sealed|new|unsafe|extern|partial)\s+)+'
        r'(?:[A-Za-z_][A-Za-z0-9_<>,\[\]\.\?\s]*?\s+)?'
        r'([A-Za-z_][A-Za-z0-9_]*)\s*\([^;{}]*\)\s*(?:where\b[^{;]*)?\{',
        re.MULTILINE,
    )
    spans = []
    for m in sig_re.finditer(clean_code):
        name = m.group(1)
        if name in ('if', 'for', 'foreach', 'while', 'switch', 'catch', 'lock', 'using', 'fixed'):
            continue
        open_idx = m.end() - 1
        close_idx = find_matching_close_brace(clean_code, open_idx)
        if close_idx > open_idx:
            spans.append((open_idx, close_idx, name))
    return spans


def find_enclosing_method(spans, pos):
    best = None
    for start, end, name in spans:
        if start <= pos <= end:
            if best is None or (end - start) < (best[1] - best[0]):
                best = (start, end, name)
    return best


def extract_class_spans(clean_code):
    spans = []
    for m in re.finditer(r'\bclass\s+([A-Za-z_][A-Za-z0-9_]*)\b[^{;]*\{', clean_code):
        open_idx = m.end() - 1
        close_idx = find_matching_close_brace(clean_code, open_idx)
        if close_idx > open_idx:
            spans.append((open_idx, close_idx, m.group(1)))
    return spans


def find_enclosing_class(class_spans, pos):
    best = None
    for start, end, name in class_spans:
        if start <= pos <= end:
            if best is None or (end - start) < (best[1] - best[0]):
                best = (start, end, name)
    return best[2] if best else None


def extract_cleanup_called_classes():
    ws_path = os.path.join(ROOT, WORLD_SERVER_REL)
    raw = read_text(ws_path)
    clean = strip_comments_and_strings(raw, keep_strings=False)
    m = re.search(r'\bvoid\s+CleanupPlayerSession\s*\([^)]*\)\s*\{', clean)
    if not m:
        return set()
    open_idx = m.end() - 1
    close_idx = find_matching_close_brace(clean, open_idx)
    if close_idx < 0:
        return set()
    body = clean[open_idx:close_idx + 1]
    called = set()
    for cm in re.finditer(r'\b([A-Z][A-Za-z0-9_]*)\s*\.\s*[A-Za-z_][A-Za-z0-9_]*\s*\(', body):
        called.add(cm.group(1))
    return called


def audit_rule1_session_cleanup(cs_files):
    """Rule 1: static (Concurrent)?Dictionary<uint, ...> fields not cleaned in WorldServer.CleanupPlayerSession."""
    cleaned_classes = extract_cleanup_called_classes()
    # Field declaration pattern (must end with = or ; after field name, never '(')
    field_re = re.compile(
        r'\bstatic\b[^;{}\(\)\n]*\b(?:Concurrent)?Dictionary\s*<\s*uint\s*,[^;\n]*>\s+([A-Za-z_][A-Za-z0-9_]*)\s*(?:=|;)'
    )
    findings = []
    for abs_path in cs_files:
        rel = to_posix_rel(abs_path)
        if '/DataFiles/' in rel or '/PhoenixData/' in rel:
            continue
        raw = read_text(abs_path)
        clean = strip_comments_and_strings(raw, keep_strings=False)
        class_spans = extract_class_spans(clean)
        raw_lines = raw.splitlines()
        clean_lines = clean.splitlines()
        for idx, cline in enumerate(clean_lines):
            m = field_re.search(cline)
            if not m:
                continue
            field_name = m.group(1)
            line_no = idx + 1
            # Check exemption tags on current line or preceding 2 lines (raw text with comments)
            ctx_start = max(0, idx - 2)
            ctx_blob = '\n'.join(raw_lines[ctx_start:idx + 1])
            if EXEMPT_TAG_RE.search(ctx_blob):
                continue
            # Exclude obvious non-charId dictionary keys (MapId / ItemId / NpcId / etc.)
            if NON_CHARID_HINT_RE.search(field_name) or NON_CHARID_HINT_RE.search(raw_lines[idx]):
                continue
            # Find byte offset of this line to locate enclosing class
            offset = sum(len(l) + 1 for l in clean_lines[:idx])
            cls_name = find_enclosing_class(class_spans, offset)
            if not cls_name:
                continue
            if cls_name == 'WorldServer':
                continue
            if cls_name not in cleaned_classes:
                key = '%s:%s' % (rel, field_name)
                findings.append({
                    'key': key,
                    'file': rel,
                    'line': line_no,
                    'detail': 'class %s static uint-keyed field %s not directly cleaned in WorldServer.CleanupPlayerSession' % (
                        cls_name, field_name),
                })
    return findings


def audit_rule2_missing_client_sync(cs_files):
    """Rule 2: direct .GainExp( without Send8_1 or RebornPetInPlace( without RefreshRebornPetClient in same method."""
    gain_re = re.compile(r'([A-Za-z0-9_.\)]+)\.GainExp\s*\(')
    reborn_re = re.compile(r'\bRebornPetInPlace\s*\(')
    findings = []

    for abs_path in cs_files:
        rel = to_posix_rel(abs_path)
        base = os.path.basename(abs_path)
        raw = read_text(abs_path)
        clean = strip_comments_and_strings(raw, keep_strings=False)
        spans = extract_method_spans(clean)

        # 2a. Player.GainExp(...) calls
        if base not in ('Player.cs', 'PetData.cs'):
            for m in gain_re.finditer(clean):
                recv = m.group(1)
                last_ident = recv.split('.')[-1]
                # Skip PetData.GainExp calls (pet, targetPet, part.Pet, etc.)
                if 'pet' in last_ident.lower():
                    continue
                enc = find_enclosing_method(spans, m.start())
                if enc is None:
                    continue
                start, end, method_name = enc
                body = clean[start:end + 1]
                if not re.search(r'\bSend8_1\s*\(', body):
                    line_no = clean.count('\n', 0, m.start()) + 1
                    key = '%s:%s:GainExp' % (rel, method_name)
                    findings.append({
                        'key': key,
                        'file': rel,
                        'line': line_no,
                        'detail': '%s() calls %s.GainExp(...) without Send8_1(...) in same method (use GainExpAndSync)' % (
                            method_name, recv),
                    })

        # 2b. RebornPetInPlace(...) calls
        if base != 'PetHelper.cs':
            for m in reborn_re.finditer(clean):
                enc = find_enclosing_method(spans, m.start())
                if enc is None:
                    continue
                start, end, method_name = enc
                body = clean[start:end + 1]
                if not re.search(r'\bRefreshRebornPetClient\s*\(', body):
                    line_no = clean.count('\n', 0, m.start()) + 1
                    key = '%s:%s:RebornPetInPlace' % (rel, method_name)
                    findings.append({
                        'key': key,
                        'file': rel,
                        'line': line_no,
                        'detail': '%s() calls RebornPetInPlace(...) without RefreshRebornPetClient(...) in same method' % (
                            method_name,),
                    })

    # Deduplicate by key (keep first occurrence)
    dedup = {}
    for f in findings:
        if f['key'] not in dedup:
            dedup[f['key']] = f
    return list(dedup.values())


def audit_rule3_swallow_exception_critical(cs_files):
    """Rule 3: empty catch { } in ActionCodes / QuestEventEngine.cs / MallBoxHelper.cs wrapping RemoveItem / SavePetsNow / SetGold."""
    empty_catch_re = re.compile(r'\bcatch\s*(?:\([^)]*\))?\s*\{\s*\}')
    risk_re = re.compile(r'\b(RemoveItem|SavePetsNow|SetGold)\s*\(')
    findings = []

    for abs_path in cs_files:
        rel = to_posix_rel(abs_path)
        base = os.path.basename(abs_path)
        if 'ActionCodes/' not in rel and base not in ('QuestEventEngine.cs', 'MallBoxHelper.cs'):
            continue
        raw = read_text(abs_path)
        clean = strip_comments_and_strings(raw, keep_strings=False)
        spans = extract_method_spans(clean)

        for m in empty_catch_re.finditer(clean):
            before = clean[:m.start()].rstrip()
            if not before.endswith('}'):
                continue
            close_idx = len(before) - 1
            open_idx = find_matching_open_brace(clean, close_idx)
            if open_idx < 0:
                continue
            if not re.search(r'\btry$', clean[:open_idx].rstrip()):
                continue
            try_body = clean[open_idx:close_idx + 1]
            risks = sorted(set(risk_re.findall(try_body)))
            if not risks:
                continue
            line_no = clean.count('\n', 0, m.start()) + 1
            enc = find_enclosing_method(spans, m.start())
            method_name = enc[2] if enc else '<top>'
            risks_str = ','.join(risks)
            key = '%s:%s:catch(%s)' % (rel, method_name, risks_str)
            findings.append({
                'key': key,
                'file': rel,
                'line': line_no,
                'detail': '%s() has empty catch { } swallowing critical call(s): %s' % (method_name, risks_str),
            })

    dedup = {}
    for f in findings:
        if f['key'] not in dedup:
            dedup[f['key']] = f
    return list(dedup.values())


def scan_switch_duplicate_cases(clean_code, spans, rel):
    """Find duplicate `case N:` labels within the same switch block (brace-depth aware)."""
    findings = []
    switch_re = re.compile(r'\bswitch\s*\([^;{}]*\)\s*\{')
    case_re = re.compile(r'\bcase\s+(\d+)\s*:')

    for sm in switch_re.finditer(clean_code):
        open_idx = sm.end() - 1
        close_idx = find_matching_close_brace(clean_code, open_idx)
        if close_idx < 0:
            continue
        body = clean_code[open_idx + 1:close_idx]
        # Only inspect `case N:` at depth 0 of THIS switch block (ignore nested switches)
        seen = {}
        depth = 0
        pos = 0
        n = len(body)
        while pos < n:
            ch = body[pos]
            if ch == '{':
                depth += 1
                pos += 1
                continue
            if ch == '}':
                depth -= 1
                pos += 1
                continue
            if depth == 0 and body[pos:pos + 4] == 'case':
                cm = case_re.match(body, pos)
                if cm:
                    val = int(cm.group(1))
                    abs_pos = open_idx + 1 + pos
                    if val in seen:
                        line_no = clean_code.count('\n', 0, abs_pos) + 1
                        enc = find_enclosing_method(spans, abs_pos)
                        method_name = enc[2] if enc else '<top>'
                        key = '%s:%s:switch-case-%d' % (rel, method_name, val)
                        findings.append({
                            'key': key,
                            'file': rel,
                            'line': line_no,
                            'detail': '%s() has duplicate `case %d:` in the same switch block' % (method_name, val),
                        })
                    else:
                        seen[val] = abs_pos
                    pos = cm.end()
                    continue
            pos += 1
    return findings


def audit_rule4_duplicate_ac_sub(cs_files):
    """Rule 4: duplicate AC<N> class/ID across WonderlandPrivateServer or duplicate `case N:` inside an AC*.cs switch."""
    ac_classes = collections.defaultdict(list)
    ac_ids = collections.defaultdict(list)
    findings = []

    class_re = re.compile(r'\bclass\s+(AC\d+)\b')
    id_re = re.compile(r'\boverride\s+int\s+ID\s*\{\s*get\s*\{\s*return\s+(\d+)\s*;\s*\}\s*\}')

    for abs_path in cs_files:
        rel = to_posix_rel(abs_path)
        if not rel.startswith('server_src/WonderlandPrivateServer/'):
            continue
        base = os.path.basename(abs_path)
        if not re.match(r'^AC\d+\.cs$', base, re.IGNORECASE):
            continue
        raw = read_text(abs_path)
        clean = strip_comments_and_strings(raw, keep_strings=False)
        spans = extract_method_spans(clean)

        for cm in class_re.finditer(clean):
            ac_classes[cm.group(1)].append(rel)
        for im in id_re.finditer(clean):
            ac_ids[int(im.group(1))].append(rel)

        findings.extend(scan_switch_duplicate_cases(clean, spans, rel))

    for cls_name, files in sorted(ac_classes.items()):
        if len(files) > 1:
            findings.append({
                'key': 'duplicate-class:%s' % cls_name,
                'file': ', '.join(sorted(files)),
                'line': 0,
                'detail': 'AC class %s is defined in multiple files: %s' % (cls_name, ', '.join(sorted(files))),
            })

    for ac_id, files in sorted(ac_ids.items()):
        if len(files) > 1:
            findings.append({
                'key': 'duplicate-id:AC%d' % ac_id,
                'file': ', '.join(sorted(files)),
                'line': 0,
                'detail': 'AC ID %d is implemented in multiple files: %s' % (ac_id, ', '.join(sorted(files))),
            })

    dedup = {}
    for f in findings:
        if f['key'] not in dedup:
            dedup[f['key']] = f
    return list(dedup.values())


def audit_rule5_battle_stat_sync(cs_files):
    """Rule 5: direct .CurHP/.CurSP mutations in BattleManager.cs without matching battle stat sync."""
    bm_abs = os.path.join(ROOT, BATTLE_MANAGER_REL)
    if not os.path.exists(bm_abs):
        return []

    raw = read_text(bm_abs)
    clean = strip_comments_and_strings(raw, keep_strings=False)
    spans = extract_method_spans(clean)
    raw_lines = raw.splitlines()
    clean_lines = clean.splitlines()

    # Precompute byte offset of each line start in clean
    line_offsets = []
    off = 0
    for cl in clean_lines:
        line_offsets.append(off)
        off += len(cl) + 1

    mut_re = re.compile(r'([A-Za-z0-9_.\(\)\[\]]+)\.(CurHP|CurSP)\s*(?:(?<![=!<>])=(?!=)|\+=|-=|\+\+|--)')
    findings = []

    for idx, cline in enumerate(clean_lines):
        for m in mut_re.finditer(cline):
            recv = m.group(1)
            field = m.group(2)
            abs_pos = line_offsets[idx] + m.start()
            enc = find_enclosing_method(spans, abs_pos)
            if enc is None:
                continue
            start_off, end_off, method_name = enc
            if method_name in BATTLE_STAT_SYNC_EXEMPT_METHODS:
                continue

            # Allow explicit narrow exemption comment on same line or immediately preceding line
            ctx_start = max(0, idx - 1)
            ctx_raw = '\n'.join(raw_lines[ctx_start:idx + 1])
            if NO_BATTLE_SYNC_RE.search(ctx_raw):
                continue

            method_end_line = clean.count('\n', 0, end_off)
            win_end = min(method_end_line + 1, idx + 120)
            window = '\n'.join(clean_lines[idx:win_end])

            last_ident = recv.split('.')[-1].lower()
            is_pet = ('pet' in last_ident)
            is_mob = (not is_pet) and (
                last_ident in ('m', 'mob', 'targetmob', 'mobtarget', 'attackermob', 'ht', 'target')
                or 'mob' in last_ident
            )

            synced = False
            if is_pet:
                if field == 'CurHP':
                    synced = bool(
                        re.search(r'\b(?:SyncBattleActorHp|SyncAllyBattleStats)\s*\(', window)
                        or (re.search(r'\bBroadcastBattleStat\s*\(', window) and re.search(r'\bSendPetStat\s*\(', window))
                    )
                else:
                    synced = bool(
                        re.search(r'\b(?:SyncBattleActorSp|SyncAllyBattleStats)\s*\(', window)
                        or (re.search(r'\bBroadcastBattleStat\s*\(', window) and re.search(r'\bSendPetStat\s*\(', window))
                    )
            elif is_mob:
                if field == 'CurHP':
                    synced = bool(re.search(r'\b(?:SyncMobHp|BroadcastBattleStat)\s*\(', window))
                else:
                    synced = bool(re.search(r'\bBroadcastBattleStat\s*\(', window))
            else:
                if field == 'CurHP':
                    synced = bool(re.search(r'\b(?:SyncBattleActorHp|SyncAllyBattleStats|SyncMobHp|BroadcastBattleStat)\s*\(', window))
                else:
                    synced = bool(re.search(r'\b(?:SyncBattleActorSp|SyncAllyBattleStats|BroadcastBattleStat)\s*\(', window))

            if not synced:
                line_no = idx + 1
                actor_kind = 'pet' if is_pet else ('mob' if is_mob else 'actor')
                key = '%s:%s:%s.%s' % (BATTLE_MANAGER_REL, method_name, recv, field)
                findings.append({
                    'key': key,
                    'file': BATTLE_MANAGER_REL,
                    'line': line_no,
                    'detail': '%s() mutates %s.%s (%s) without matching battle stat sync helper in following logic block' % (
                        method_name, recv, field, actor_kind),
                })

    dedup = {}
    for f in findings:
        if f['key'] not in dedup:
            dedup[f['key']] = f
    return list(dedup.values())


def run_all_rules():
    cs_files = iter_cs_files(SERVER_SRC)
    return {
        'session-cleanup': audit_rule1_session_cleanup(cs_files),
        'missing-client-sync': audit_rule2_missing_client_sync(cs_files),
        'swallow-exception-critical': audit_rule3_swallow_exception_critical(cs_files),
        'duplicate-ac-sub': audit_rule4_duplicate_ac_sub(cs_files),
        'battle-stat-sync': audit_rule5_battle_stat_sync(cs_files),
    }


def build_baseline_payload(results):
    rules_map = {}
    for rule in RULE_ORDER:
        rules_map[rule] = sorted(f['key'] for f in results[rule])
    return {
        'version': 1,
        'description': 'Baseline for tools/audit_arch.py. Only NEW violations outside this baseline fail the check.',
        'rules': rules_map,
    }


def main():
    ap = argparse.ArgumentParser(description='WLO cross-module static architecture auditor.')
    ap.add_argument(
        '--baseline',
        default=None,
        help='Path to baseline JSON file (e.g., tools/audit_arch.baseline.json). Fails only on new violations outside baseline.',
    )
    ap.add_argument(
        '--update-baseline',
        action='store_true',
        help='Write/update the baseline JSON file with current findings and exit 0.',
    )
    args = ap.parse_args()

    results = run_all_rules()

    baseline_arg = args.baseline
    if args.update_baseline:
        target = baseline_arg if baseline_arg else DEFAULT_BASELINE_REL
        target_abs = target if os.path.isabs(target) else os.path.join(ROOT, target)
        payload = build_baseline_payload(results)
        os.makedirs(os.path.dirname(target_abs), exist_ok=True)
        with open(target_abs, 'w', encoding='utf-8', newline='\n') as f:
            json.dump(payload, f, ensure_ascii=False, indent=2)
            f.write('\n')
        total = sum(len(results[r]) for r in RULE_ORDER)
        print('========================================================================')
        print('  WLO Static Architecture Audit -- Baseline Updated')
        print('========================================================================')
        for rule in RULE_ORDER:
            print('  %-28s : %d item(s)' % (rule, len(results[rule])))
            for item in sorted(results[rule], key=lambda x: x['key']):
                loc = '%s:%d' % (item['file'], item['line']) if item['line'] else item['file']
                print('    - %s (%s)' % (item['key'], loc))
        print('Saved baseline (%d total) to %s' % (total, to_posix_rel(target_abs)))
        return 0

    baseline_rules = {}
    baseline_loaded = False
    if baseline_arg:
        b_abs = baseline_arg if os.path.isabs(baseline_arg) else os.path.join(ROOT, baseline_arg)
        if not os.path.exists(b_abs):
            print('ERROR: baseline file not found: %s (run with --update-baseline first)' % baseline_arg)
            return 2
        with open(b_abs, 'r', encoding='utf-8') as f:
            data = json.load(f)
        baseline_rules = data.get('rules', {})
        baseline_loaded = True

    print('========================================================================')
    print('  WLO Cross-Module Static Architecture Audit')
    print('========================================================================')

    new_violations = []
    resolved_items = []
    total_found = 0

    for rule in RULE_ORDER:
        items = sorted(results[rule], key=lambda x: x['key'])
        total_found += len(items)
        base_set = set(baseline_rules.get(rule, [])) if baseline_loaded else set()
        cur_keys = set(x['key'] for x in items)

        rule_new = [x for x in items if x['key'] not in base_set]
        rule_base = [x for x in items if x['key'] in base_set]
        rule_resolved = sorted(base_set - cur_keys)

        status = 'FAIL' if rule_new else 'PASS'
        print('  [%-4s] %-28s | total=%2d  baseline=%2d  new=%2d' % (
            status, rule, len(items), len(rule_base), len(rule_new)))
        for item in rule_new:
            loc = '%s:%d' % (item['file'], item['line']) if item['line'] else item['file']
            print('         [NEW] %s (%s)' % (item['key'], loc))
            print('               %s' % item['detail'])
            new_violations.append((rule, item))
        for k in rule_resolved:
            resolved_items.append((rule, k))

    if resolved_items:
        print('\n--- Resolved Baseline Entries (%d) ---' % len(resolved_items))
        for rule, k in resolved_items:
            print('  [FIXED] [%s] %s (consider running --update-baseline)' % (rule, k))

    print('')
    if new_violations:
        print('AUDIT FAILED: %d new violation(s) beyond baseline.' % len(new_violations))
        return 1
    print('AUDIT PASS: 0 new violations (total tracked=%d).' % total_found)
    return 0


if __name__ == '__main__':
    sys.exit(main())
