#!/usr/bin/env python3
"""
WLO S->C Packet vs aLogin.exe RECV Truth-Table Auditor.

Cross-checks EVERY Server->Client packet emitted in server_src/
(Tools.FromFormat and SendPacket.Pack8/16/32/Array chains) against
client_re/sc_recv_matrix.json (extracted directly from aLogin.exe RECV table).

Catches:
  1. [DEAD-AC]   Server emits an AC that aLogin.exe RECV ignores completely.
  2. [DEAD-SUB]  Server emits (AC, sub) that falls through to RECV_DEFAULT (0x006e3362).
  3. [SHORT-PKT] Server emits fewer payload bytes than aLogin.exe RECV reads
                 (the exact bug class of AC 65,12 3B vs 4B and AC 23,24 27B vs 28B).

Usage:
  python tools/audit_sc_packets.py
  python tools/audit_sc_packets.py --ac 65
  python tools/audit_sc_packets.py --json out.json
"""
import argparse
import collections
import json
import os
import re
import sys

ROOT = os.path.abspath(os.path.join(os.path.dirname(__file__), '..'))
MATRIX_PATH = os.path.join(ROOT, 'client_re', 'sc_recv_matrix.json')
SCAN_DIRS = [
    os.path.join(ROOT, 'server_src', 'wlo.pserver.core'),
    os.path.join(ROOT, 'server_src', 'WonderlandPrivateServer'),
]

FMT_SIZES = {
    'b': 1, 'B': 1,
    'w': 2, 'W': 2,
    'd': 4, 'D': 4,
    'q': 8, 'Q': 8,
}


def strip_comments(code):
    # Preserve line count by replacing comments with spaces/newlines
    def repl(m):
        s = m.group(0)
        return '\n' * s.count('\n')
    code = re.sub(r'//[^\n]*', '', code)
    code = re.sub(r'/\*.*?\*/', repl, code, flags=re.S)
    return code


def parse_int_literal(expr):
    expr = expr.strip()
    # Strip simple casts like (byte)12, (ushort)1, (uint)0
    expr = re.sub(r'^\(\s*(?:byte|sbyte|short|ushort|int|uint|long|ulong)\s*\)\s*', '', expr)
    if re.match(r'^0[xX][0-9a-fA-F]+[uUlL]*$', expr):
        return int(expr.rstrip('uUlL'), 16)
    if re.match(r'^\d+[uUlL]*$', expr):
        return int(expr.rstrip('uUlL'), 10)
    return None


def split_top_level_args(arg_str):
    args = []
    cur = []
    depth = 0
    in_str = False
    esc = False
    for ch in arg_str:
        if in_str:
            cur.append(ch)
            if esc:
                esc = False
            elif ch == '\\':
                esc = True
            elif ch == '"':
                in_str = False
        else:
            if ch == '"':
                in_str = True
                cur.append(ch)
            elif ch in '([{':
                depth += 1
                cur.append(ch)
            elif ch in ')]}':
                depth -= 1
                cur.append(ch)
            elif ch == ',' and depth == 0:
                args.append(''.join(cur).strip())
                cur = []
            else:
                cur.append(ch)
    if cur:
        args.append(''.join(cur).strip())
    return args


def scan_from_format(rel_path, code):
    findings = []
    pat = re.compile(r'Tools\.FromFormat\s*\(\s*"([^"]+)"\s*,')
    for m in pat.finditer(code):
        fmt = m.group(1)
        start = m.end()
        # Find matching ')'
        depth = 1
        i = start
        in_str = False
        esc = False
        while i < len(code) and depth > 0:
            ch = code[i]
            if in_str:
                if esc:
                    esc = False
                elif ch == '\\':
                    esc = True
                elif ch == '"':
                    in_str = False
            else:
                if ch == '"':
                    in_str = True
                elif ch == '(':
                    depth += 1
                elif ch == ')':
                    depth -= 1
            i += 1
        arg_str = code[start:i - 1]
        args = split_top_level_args(arg_str)
        if not args or not fmt:
            continue
        if fmt[0] not in ('b', 'B'):
            continue
        ac = parse_int_literal(args[0])
        if ac is None or not (0 <= ac <= 199):
            continue
        sub = None
        if len(fmt) >= 2 and fmt[1] in ('b', 'B') and len(args) >= 2:
            sub = parse_int_literal(args[1])

        # Compute payload bytes AFTER AC byte (including sub byte)
        payload_bytes = 0
        is_var = False
        for ch in fmt[1:]:
            if ch in FMT_SIZES:
                payload_bytes += FMT_SIZES[ch]
            else:
                is_var = True
        line_no = code[:m.start()].count('\n') + 1
        findings.append({
            'file': rel_path,
            'line': line_no,
            'kind': 'FromFormat',
            'ac': ac,
            'sub': sub,
            'payload_bytes': payload_bytes,
            'is_var': is_var,
            'detail': 'FromFormat("%s", %s)' % (fmt, ', '.join(args[:4])),
        })
    return findings


def scan_send_packet_blocks(rel_path, code):
    findings = []
    # Match `SendPacket var = new SendPacket(...)` or `var = new SendPacket(...)`
    pat = re.compile(r'\b(?:SendPacket\s+)?([A-Za-z_]\w*)\s*=\s*new\s+SendPacket\s*\([^)]*\)\s*;')
    for m in pat.finditer(code):
        var = m.group(1)
        line_no = code[:m.start()].count('\n') + 1
        # Scan forward up to next ~60 lines or until `.Send(var)` / `return var` / closing brace of small scope
        tail = code[m.end():m.end() + 2500]
        # Stop at next SendPacket allocation of same var or return/Send(var)
        end_m = re.search(
            r'(?:\breturn\s+' + re.escape(var) + r'\b|\.\s*(?:Send|Broadcast)\s*\(\s*' + re.escape(var) + r'\b|\b' + re.escape(var) + r'\s*=\s*new\s+SendPacket\b)',
            tail)
        block = tail[:end_m.start()] if end_m else tail[:1200]

        pack_pat = re.compile(r'\b' + re.escape(var) + r'\.(Pack\w+)\s*\(([^;]*)\)\s*;')
        packs = list(pack_pat.finditer(block))
        if not packs:
            continue
        first_fn, first_arg = packs[0].group(1), packs[0].group(2)
        if first_fn != 'Pack8':
            continue
        ac = parse_int_literal(first_arg)
        if ac is None or not (0 <= ac <= 199):
            continue
        sub = None
        if len(packs) >= 2 and packs[1].group(1) == 'Pack8':
            sub = parse_int_literal(packs[1].group(2))

        # Check if control flow (if/for/foreach/while/switch) exists inside block after sub
        is_var = bool(re.search(r'\b(?:for|foreach|while|if|switch)\s*\(', block))
        payload_bytes = 0
        for pm in packs[1:]:
            pfn = pm.group(1)
            parg = pm.group(2).strip()
            if pfn in ('Pack8', 'PackBool'):
                payload_bytes += 1
            elif pfn == 'Pack16':
                payload_bytes += 2
            elif pfn == 'Pack32':
                payload_bytes += 4
            elif pfn == 'Pack64':
                payload_bytes += 8
            elif pfn == 'PackArray':
                am = re.match(r'^new\s+byte\s*\[\s*(\d+)\s*\]$', parg)
                if am:
                    payload_bytes += int(am.group(1))
                else:
                    is_var = True
            else:
                is_var = True

        findings.append({
            'file': rel_path,
            'line': line_no,
            'kind': 'SendPacket',
            'ac': ac,
            'sub': sub,
            'payload_bytes': payload_bytes,
            'is_var': is_var,
            'detail': '%s: %d Pack calls (var=%s)' % (var, len(packs), is_var),
        })
    return findings


def main():
    ap = argparse.ArgumentParser()
    ap.add_argument('--ac', type=int, default=None, help='Filter to a specific AC')
    ap.add_argument('--json', dest='json_out', default=None, help='Write detailed JSON report')
    args = ap.parse_args()

    if not os.path.exists(MATRIX_PATH):
        print('ERROR: %s not found. Run ExportScRecvMatrix.java first.' % MATRIX_PATH)
        sys.exit(2)

    with open(MATRIX_PATH, 'r', encoding='utf-8') as f:
        matrix = json.load(f)
    acs = matrix['acs']

    all_sends = []
    for base in SCAN_DIRS:
        for dirpath, _, filenames in os.walk(base):
            for fn in filenames:
                if not fn.endswith('.cs'):
                    continue
                full = os.path.join(dirpath, fn)
                rel = os.path.relpath(full, ROOT).replace('\\', '/')
                with open(full, 'r', encoding='utf-8', errors='replace') as f:
                    raw = f.read()
                clean = strip_comments(raw)
                all_sends.extend(scan_from_format(rel, clean))
                all_sends.extend(scan_send_packet_blocks(rel, clean))

    if args.ac is not None:
        all_sends = [s for s in all_sends if s['ac'] == args.ac]

    dead_ac = []
    dead_sub = []
    short_pkt = []
    ok_count = 0
    unverified_delegate = 0

    for s in all_sends:
        ac_k = str(s['ac'])
        if ac_k not in acs:
            dead_ac.append(s)
            continue
        ac_info = acs[ac_k]
        disp = ac_info['dispatch']
        sub = s['sub']
        if disp == 'jt':
            if sub is None:
                ok_count += 1
                continue
            sub_k = str(sub)
            subs = ac_info['subs']
            if sub_k not in subs:
                dead_sub.append(s)
                continue
            si = subs[sub_k]
            min_b = si['min_bytes']
            if not s['is_var'] and not si.get('has_loop', False) and s['payload_bytes'] < min_b:
                rec = dict(s)
                rec['client_min_bytes'] = min_b
                rec['client_va'] = si['va']
                rec['client_fields'] = si.get('fields', [])
                rec['client_callee'] = si.get('callee_name') or si.get('callee')
                short_pkt.append(rec)
            else:
                ok_count += 1
        elif disp == 'delegate':
            dc = ac_info.get('delegate_cases', [])
            if sub is not None and dc and sub not in dc:
                rec = dict(s)
                rec['delegate_va'] = ac_info.get('delegate_va')
                dead_sub.append(rec)
            else:
                unverified_delegate += 1
        else:
            ok_count += 1

    print('=' * 74)
    print('  WLO Server->Client (S->C) Packet vs aLogin.exe RECV Audit')
    print('=' * 74)
    print('aLogin.exe RECV active ACs   : %d (total JT subs: %d)' % (matrix['active_acs'], matrix['total_jt_subs']))
    print('Server S->C send sites found : %d' % len(all_sends))
    print('  OK / verified              : %d (delegate-AC: %d)' % (ok_count, unverified_delegate))
    print('  [DEAD-AC]                  : %d' % len(dead_ac))
    print('  [DEAD-SUB]                 : %d' % len(dead_sub))
    print('  [SHORT-PKT]                : %d' % len(short_pkt))

    if dead_ac:
        print('\n--- [DEAD-AC] Server emits AC ignored by aLogin.exe (%d) ---' % len(dead_ac))
        for r in sorted(dead_ac, key=lambda x: (x['ac'], x['file'], x['line'])):
            print('  AC %3d,%-4s | %s:%d | %s' % (r['ac'], str(r['sub']), r['file'], r['line'], r['detail']))

    if dead_sub:
        print('\n--- [DEAD-SUB] Server emits (AC, sub) not in aLogin.exe RECV (%d) ---' % len(dead_sub))
        for r in sorted(dead_sub, key=lambda x: (x['ac'], x['sub'] or -1, x['file'], x['line'])):
            print('  AC %3d,%-4d | %s:%d | %s' % (r['ac'], r['sub'], r['file'], r['line'], r['detail']))

    if short_pkt:
        print('\n--- [SHORT-PKT] Server payload shorter than aLogin.exe RECV min_bytes (%d) ---' % len(short_pkt))
        for r in sorted(short_pkt, key=lambda x: (x['ac'], x['sub'] or -1, x['file'], x['line'])):
            print('  AC %3d,%-4d | sent=%2dB < client_min=%2dB | %s:%d | fields=%s callee=%s' % (
                r['ac'], r['sub'], r['payload_bytes'], r['client_min_bytes'],
                r['file'], r['line'], r['client_fields'], r['client_callee']))

    if args.json_out:
        with open(args.json_out, 'w', encoding='utf-8') as f:
            json.dump({
                'total_sends': len(all_sends),
                'dead_ac': dead_ac,
                'dead_sub': dead_sub,
                'short_pkt': short_pkt,
            }, f, ensure_ascii=False, indent=2)
        print('\nSaved JSON report -> %s' % args.json_out)


if __name__ == '__main__':
    main()
