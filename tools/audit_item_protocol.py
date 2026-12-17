#!/usr/bin/env python3
"""
WLO Item & AC 23 Protocol Coverage Auditor (Layer 2 Gate).

Cross-checks:
  1. client_re/ac23_client_send_matrix.json (aLogin.exe SEND AC 23 truth table)
  2. server/data/Item.dat (all released items, types, special_status)
  3. server_src/data/mall.csv + AC71.cs prize pools + MallBoxHelper.cs reward pools
  4. Server handlers: AC23.cs, Inventory.cs, EquipManager.cs, AC62.cs, AC65.cs,
     MallBoxHelper.cs, EquipmentPassiveHelper.cs, BattleManager.cs

Catches the exact "client sends dedicated C->S AC 23,sub (or AC 62/65) that server
does not handle" bug class BEFORE live testing (e.g., 34477 AC 23,136, Type=26 AC 23,120,
34198 AC 23,105, 34022/34160 AC 23,94/92, etc.).

Usage:
  python tools/audit_item_protocol.py
  python tools/audit_item_protocol.py --mall-only
  python tools/audit_item_protocol.py --fail-on-mall-gap
  python tools/audit_item_protocol.py --json out.json
"""
import argparse
import collections
import json
import os
import re
import sys

ROOT = os.path.abspath(os.path.join(os.path.dirname(__file__), '..'))
sys.path.insert(0, os.path.join(ROOT, 'tools'))
import wlo_inspect as w


def read_text(rel_path):
    p = os.path.join(ROOT, rel_path)
    if not os.path.exists(p):
        return ''
    with open(p, 'r', encoding='utf-8', errors='replace') as f:
        return f.read()


def scan_switch_cases(rel_path, func_anchor=None):
    txt = read_text(rel_path)
    if func_anchor:
        m = re.search(func_anchor, txt)
        if m:
            txt = txt[m.start():m.start() + 18000]
    cases = set()
    for m in re.finditer(r'\bcase\s+(\d+)\s*:', txt):
        v = int(m.group(1))
        if 0 <= v <= 255:
            cases.add(v)
    return cases


def scan_server_handlers():
    ac23_cases = scan_switch_cases(
        r'server_src\WonderlandPrivateServer\Wonderland_Private_Server.ActionCodes\AC23.cs')
    inv_cases = scan_switch_cases(
        r'server_src\wlo.pserver.core\Game.Code\Inventory.cs', r'ProcessSocket\s*\(')
    eq_cases = scan_switch_cases(
        r'server_src\wlo.pserver.core\Game.Code\EquipManager.cs', r'ProcessSocket\s*\(')
    ac62_cases = scan_switch_cases(
        r'server_src\WonderlandPrivateServer\Wonderland_Private_Server.ActionCodes\AC62.cs')
    ac65_cases = scan_switch_cases(
        r'server_src\WonderlandPrivateServer\Wonderland_Private_Server.ActionCodes\AC65.cs')

    handled_by_ac = {
        23: ac23_cases | inv_cases | eq_cases,
        62: ac62_cases,
        65: ac65_cases,
    }

    eph = read_text(r'server_src\WonderlandPrivateServer\DataFiles\EquipmentPassiveHelper.cs')
    eph_specs = set(int(x) for x in re.findall(r'const byte Sub\w+\s*=\s*(\d+)', eph))
    eph_ids = set(int(x) for x in re.findall(r'\b(\d{5})\b', eph))

    mbh = read_text(r'server_src\WonderlandPrivateServer\Server\MallBoxHelper.cs')
    mbh_specs = set(int(x) for x in re.findall(r'SpecialStatus\s*==\s*(\d+)', mbh))
    mbh_ids = set(int(x) for x in re.findall(r'\b(\d{5})\b', mbh))

    ac23_txt = read_text(r'server_src\WonderlandPrivateServer\Wonderland_Private_Server.ActionCodes\AC23.cs')
    ac23_ids = set(int(x) for x in re.findall(r'\b(\d{5})\b', ac23_txt))

    bm_txt = read_text(r'server_src\WonderlandPrivateServer\Server\BattleManager.cs')
    bm_ids = set(int(x) for x in re.findall(r'\b(\d{5})\b', bm_txt))

    inv_txt = read_text(r'server_src\wlo.pserver.core\Game.Code\Inventory.cs')
    inv_ids = set(int(x) for x in re.findall(r'\b(\d{5})\b', inv_txt))

    return {
        'handled_by_ac': handled_by_ac,
        'ac23_direct': ac23_cases,
        'inv_cases': inv_cases,
        'eq_cases': eq_cases,
        'eph_specs': eph_specs,
        'mbh_specs': mbh_specs,
        'all_item_refs': eph_ids | mbh_ids | ac23_ids | bm_ids | inv_ids,
        'mbh_ids': mbh_ids,
    }


def load_obtainable_sources(items):
    mall_ids = []
    mall_txt = read_text(r'server_src\data\mall.csv')
    for line in mall_txt.splitlines():
        m = re.match(r'^(\d+),', line.strip())
        if m:
            iid = int(m.group(1))
            if iid in items and iid not in mall_ids:
                mall_ids.append(iid)

    ac71_txt = read_text(r'server_src\WonderlandPrivateServer\Wonderland_Private_Server.ActionCodes\AC71.cs')
    ac71_ids = sorted(set(int(x) for x in re.findall(r'\b(\d{5})\b', ac71_txt) if int(x) in items))

    mbh_txt = read_text(r'server_src\WonderlandPrivateServer\Server\MallBoxHelper.cs')
    # Reward tables in MallBoxHelper are typically in the top ~750 lines
    mbh_pool_ids = sorted(set(int(x) for x in re.findall(r'\b(\d{5})\b', '\n'.join(mbh_txt.splitlines()[:760])) if int(x) in items))

    return {
        'mall': mall_ids,
        'ac71': ac71_ids,
        'box_pools': mbh_pool_ids,
    }


def match_item_routes(it, routes):
    matched = []
    for r in routes:
        m = r.get('match', {})
        hit = False
        if it['id'] in m.get('item_ids', []):
            hit = True
        if it['type'] in m.get('types', []):
            hit = True
        if it['special_status'] != 0 and it['special_status'] in m.get('special_statuses', []):
            hit = True
        if hit:
            matched.append(r)
    return matched


def main():
    ap = argparse.ArgumentParser(description='Audit WLO item & AC 23 client/server protocol coverage.')
    ap.add_argument('--mall-only', action='store_true', help='Only print mall/obtainable item gaps')
    ap.add_argument('--fail-on-mall-gap', action='store_true', help='Exit with code 1 if any mall.csv item hits an unhandled client (AC,sub)')
    ap.add_argument('--json', dest='json_out', help='Write machine-readable JSON report to path')
    args = ap.parse_args()

    matrix_path = os.path.join(ROOT, 'client_re', 'ac23_client_send_matrix.json')
    if not os.path.exists(matrix_path):
        print('ERROR: missing %s (run tools/ghidra_scripts/ExportAc23Matrix.java + tools/build_ac23_matrix.py)' % matrix_path)
        sys.exit(2)

    with open(matrix_path, 'r', encoding='utf-8') as f:
        matrix = json.load(f)

    items = w.load_items(os.path.join(ROOT, 'server', 'data'))
    srv = scan_server_handlers()
    sources = load_obtainable_sources(items)
    routes = matrix['item_dispatch_routes']

    # 1. Route-level audit: which verified item dispatch routes send an unhandled (AC, sub)?
    route_gaps = []
    route_ok = []
    for r in routes:
        missing = []
        for pkt in r['client_sends']:
            ac, sub = pkt['ac'], pkt['sub']
            if sub not in srv['handled_by_ac'].get(ac, set()):
                missing.append((ac, sub))
        # Count released Item.dat items and mall.csv items affected by this route
        affected_all = [it for it in items.values() if not it['is_unreleased'] and match_item_routes(it, [r])]
        affected_mall = [items[iid] for iid in sources['mall'] if match_item_routes(items[iid], [r])]
        affected_ac71 = [items[iid] for iid in sources['ac71'] if match_item_routes(items[iid], [r])]
        rec = {
            'id': r['id'],
            'source_func': r['source_func'],
            'client_sends': r['client_sends'],
            'missing_handlers': [{'ac': ac, 'sub': sub} for ac, sub in missing],
            'affected_released_count': len(affected_all),
            'affected_mall_items': [{'id': x['id'], 'name': x['name']} for x in affected_mall],
            'affected_ac71_items': [{'id': x['id'], 'name': x['name']} for x in affected_ac71],
            'sample_released': [{'id': x['id'], 'name': x['name']} for x in affected_all[:5]],
            'notes': r['notes'],
        }
        if missing:
            route_gaps.append(rec)
        else:
            route_ok.append(rec)

    # 2. Item-level audit for mall.csv (and AC71 / box pools)
    mall_protocol_gaps = []
    for iid in sources['mall']:
        it = items[iid]
        matched = match_item_routes(it, routes)
        missing_pkts = []
        for r in matched:
            for pkt in r['client_sends']:
                ac, sub = pkt['ac'], pkt['sub']
                if sub not in srv['handled_by_ac'].get(ac, set()):
                    missing_pkts.append({'ac': ac, 'sub': sub, 'route': r['id']})
        if missing_pkts:
            mall_protocol_gaps.append({
                'id': iid, 'name': it['name'], 'type': it['type'],
                'special_status': it['special_status'], 'missing': missing_pkts,
            })

    # 3. Released Item.dat special_status audit
    by_spec = collections.defaultdict(list)
    for it in items.values():
        if not it['is_unreleased'] and it['special_status'] != 0:
            by_spec[it['special_status']].append(it)
    mall_set = set(sources['mall'])
    ac71_set = set(sources['ac71'])
    untracked_specs = []
    for sp in sorted(by_spec.keys()):
        lst = by_spec[sp]
        in_eph = sp in srv['eph_specs']
        in_mbh = sp in srv['mbh_specs']
        in_route = any(sp in r.get('match', {}).get('special_statuses', []) for r in routes)
        some_id_ref = any(x['id'] in srv['all_item_refs'] for x in lst)
        mall_hits = [x for x in lst if x['id'] in mall_set]
        ac71_hits = [x for x in lst if x['id'] in ac71_set]
        if not in_eph and not in_mbh and not in_route:
            untracked_specs.append({
                'special_status': sp,
                'hex': '0x%02x' % sp,
                'count': len(lst),
                'types': sorted(set(x['type'] for x in lst)),
                'wear_ats': sorted(set(x['wear_at'] for x in lst)),
                'some_id_ref': some_id_ref,
                'mall_count': len(mall_hits),
                'ac71_count': len(ac71_hits),
                'samples': [{'id': x['id'], 'name': x['name']} for x in (mall_hits or lst)[:4]],
            })

    # Print report
    print('========================================================================')
    print('  WLO Item & AC 23 Client/Server Protocol Coverage Audit')
    print('========================================================================')
    print('Client SEND AC 23 active JT subcodes : %d' % matrix['meta']['active_ac23_jt_subcodes'])
    print('Server handled AC 23 subcodes        : %d (AC23=%d, Inv=%d, Eq=%d)' % (
        len(srv['handled_by_ac'][23]), len(srv['ac23_direct']), len(srv['inv_cases']), len(srv['eq_cases'])))
    print('Verified item dispatch routes        : %d total (%d OK, %d WITH UNHANDLED SUBCODES)' % (
        len(routes), len(route_ok), len(route_gaps)))
    print('Mall.csv items checked               : %d (%d hit unhandled client (AC,sub)!)' % (
        len(sources['mall']), len(mall_protocol_gaps)))

    print('\n--- [CRITICAL] Unhandled Client Item-Dispatch Routes (%d) ---' % len(route_gaps))
    for g in route_gaps:
        miss = ', '.join('AC %d,%d' % (x['ac'], x['sub']) for x in g['missing_handlers'])
        mall_s = ', '.join('%d:%s' % (x['id'], x['name']) for x in g['affected_mall_items'][:5])
        samp_s = ', '.join('%d:%s' % (x['id'], x['name']) for x in g['sample_released'][:4])
        print('  [GAP] %-36s | missing=[%s] | released=%3d mall=%2d ac71=%2d' % (
            g['id'], miss, g['affected_released_count'], len(g['affected_mall_items']), len(g['affected_ac71_items'])))
        if mall_s:
            print('        mall  : %s' % mall_s)
        elif samp_s:
            print('        sample: %s' % samp_s)

    print('\n--- [MALL.CSV] Items Hitting Unhandled Client (AC, sub) (%d) ---' % len(mall_protocol_gaps))
    for mg in mall_protocol_gaps:
        miss = ', '.join('AC %d,%d (%s)' % (x['ac'], x['sub'], x['route']) for x in mg['missing'])
        print('  [MALL-GAP] %5d %-16s type=%2d spec=%3d -> %s' % (
            mg['id'], mg['name'], mg['type'], mg['special_status'], miss))

    if not args.mall_only:
        print('\n--- [OK] Verified Handled Client Item-Dispatch Routes (%d) ---' % len(route_ok))
        for ok in route_ok:
            pkts = ', '.join('AC %d,%d' % (x['ac'], x['sub']) for x in ok['client_sends'])
            print('  [OK ] %-36s | sends=[%s] | released=%3d mall=%2d' % (
                ok['id'], pkts, ok['affected_released_count'], len(ok['affected_mall_items'])))

        print('\n--- [ITEM.DAT] Untracked special_status Values (%d / %d released) ---' % (
            len(untracked_specs), len(by_spec)))
        for us in untracked_specs:
            if us['mall_count'] > 0 or us['ac71_count'] > 0 or not us['some_id_ref']:
                samp = ', '.join('%d:%s' % (x['id'], x['name']) for x in us['samples'])
                tag = 'ID-REF' if us['some_id_ref'] else 'ZERO-REF'
                print('  spec=%3d (%s) cnt=%3d mall=%2d ac71=%2d type=%s wear=%s [%s] | %s' % (
                    us['special_status'], us['hex'], us['count'], us['mall_count'], us['ac71_count'],
                    us['types'], us['wear_ats'], tag, samp))

    if args.json_out:
        report = {
            'summary': {
                'client_ac23_subs': matrix['meta']['active_ac23_jt_subcodes'],
                'server_ac23_subs': len(srv['handled_by_ac'][23]),
                'routes_total': len(routes),
                'routes_ok': len(route_ok),
                'routes_gap': len(route_gaps),
                'mall_checked': len(sources['mall']),
                'mall_protocol_gaps': len(mall_protocol_gaps),
                'untracked_special_statuses': len(untracked_specs),
            },
            'route_gaps': route_gaps,
            'mall_protocol_gaps': mall_protocol_gaps,
            'untracked_special_statuses': untracked_specs,
        }
        with open(args.json_out, 'w', encoding='utf-8', newline='\n') as f:
            json.dump(report, f, ensure_ascii=False, indent=2)
        print('\nSaved JSON report to %s' % args.json_out)

    if args.fail_on_mall_gap and mall_protocol_gaps:
        sys.exit(1)


if __name__ == '__main__':
    main()
