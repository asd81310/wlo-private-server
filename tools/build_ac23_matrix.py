#!/usr/bin/env python3
"""
Builds the version-controlled client_re/ac23_client_send_matrix.json truth table
from Ghidra's ghidra_out/re/ac23_raw_extract.json + server/data/Item.dat.

Re-run whenever ExportAc23Matrix.java is refreshed against aLogin.exe.
"""
import json
import os
import re
import sys

ROOT = os.path.abspath(os.path.join(os.path.dirname(__file__), '..'))
sys.path.insert(0, os.path.join(ROOT, 'tools'))
import wlo_inspect as w


def parse_item_ids(code, valid_ids):
    ids = set()
    for m in re.finditer(r'(-?0x[0-9a-fA-F]+|\b\d{4,5}\b)', code):
        s = m.group(1)
        v = int(s, 16) if 'x' in s.lower() else int(s)
        if v < 0:
            v &= 0xFFFF
        if 10000 <= v <= 65000 and v in valid_ids:
            ids.add(v)
    return sorted(ids)


def parse_char_or_int(tok):
    tok = tok.strip()
    if tok.startswith("'") and tok.endswith("'"):
        inner = tok[1:-1]
        if inner.startswith('\\x'):
            return int(inner[2:], 16)
        if inner == '\\\\':
            return ord('\\')
        if len(inner) == 1:
            return ord(inner)
        return None
    v = int(tok, 16) if 'x' in tok.lower() else int(tok)
    return v & 0xFF


def extract_classifier_rules(raw, items):
    rules = {}
    for va, info in sorted(raw['decompiled_funcs'].items()):
        vint = int(va, 16)
        if not (0x007e4000 <= vint <= 0x007eb000):
            continue
        c = info['c']
        item_ids = parse_item_ids(c, items)
        types = sorted(set(
            x for x in (
                parse_char_or_int(m.group(1))
                for m in re.finditer(r'\+ 0x13[^;\n]{0,40}?==\s*(-?0x[0-9a-fA-F]+|\d+|\'[^\']+\')', c)
            ) if x is not None
        ))
        specs = sorted(set(
            x for x in (
                parse_char_or_int(m.group(1))
                for m in re.finditer(r'\+ 0x33[^;\n]{0,40}?==\s*(-?0x[0-9a-fA-F]+|\d+|\'[^\']+\')', c)
            ) if x is not None
        ))
        if item_ids or types or specs:
            rules[info['name']] = {
                'va': va,
                'item_ids': item_ids,
                'types': types,
                'special_statuses': specs,
                'sample_names': [items[i]['name'] for i in item_ids[:6]],
            }
    return rules


def extract_dispatch_routes(raw, items, classifiers):
    """
    Verified client item-use dispatch rules from FUN_00751ab4 (bag double-click),
    FUN_007cbef8 (item-use router), and RE_00746836 (pet equip-tab click).
    Dynamically populates exact ItemID lists from decompiled code + classifiers.
    """
    c75 = raw['decompiled_funcs'].get('0x00751ab4', {}).get('c', '')
    c75_lines = c75.splitlines()

    def ids_in_lines(start, end):
        return parse_item_ids('\n'.join(c75_lines[start - 1:end]), items)

    routes = [
        {
            'id': 'bag_type26_luckybag_ac23_120',
            'source_func': 'FUN_00751ab4',
            'classifier': 'FUN_007e81cc',
            'match': {'types': [26]},
            'client_sends': [{'ac': 23, 'sub': 120}],
            'notes': 'All Type=26 lucky bags/gift boxes double-clicked in bag send C->S AC 23, 120 (0x78) with bagSlot',
        },
        {
            'id': 'bag_type41_luckybag_ac23_128',
            'source_func': 'FUN_00751ab4',
            'classifier': 'FUN_007e9bf8',
            'match': {'types': [41], 'item_ids': ids_in_lines(232, 249)},
            'client_sends': [{'ac': 23, 'sub': 128}],
            'notes': 'Type=41 lucky bags + hardcoded 2008+ boxes send C->S AC 23, 128 (0x80)',
        },
        {
            'id': 'bag_legacy_boxes_ac23_75',
            'source_func': 'FUN_00751ab4',
            'match': {'item_ids': sorted(set(ids_in_lines(176, 228) + [34028]))},
            'client_sends': [{'ac': 23, 'sub': 75}],
            'notes': 'Legacy hardcoded boxes (34080..34268) + 34028 playground ticket send C->S AC 23, 75 (0x4b)',
        },
        {
            'id': 'bag_candy_bag_ac23_74',
            'source_func': 'FUN_00751ab4',
            'match': {'item_ids': [34078]},
            'client_sends': [{'ac': 23, 'sub': 74}],
            'notes': '34078 candy bag sends C->S AC 23, 74 (0x4a)',
        },
        {
            'id': 'bag_spec105_ac23_76',
            'source_func': 'FUN_00751ab4',
            'classifier': 'FUN_007e60f4',
            'match': {'special_statuses': [105]},
            'client_sends': [{'ac': 23, 'sub': 76}],
            'notes': 'special_status=105 (0x69) items send C->S AC 23, 76 (0x4c)',
        },
        {
            'id': 'bag_type40_choice_card_ac23_133',
            'source_func': 'FUN_00751ab4',
            'classifier': 'FUN_007e8984',
            'match': {'types': [40]},
            'client_sends': [{'ac': 23, 'sub': 133}],
            'notes': 'Type=40 choice/exchange cards open UI FUN_005e1f8c -> C->S AC 23, 133 (0x85)',
        },
        {
            'id': 'bag_spec146_ticket_ac23_96',
            'source_func': 'FUN_007cbef8',
            'match': {'special_statuses': [146]},
            'client_sends': [{'ac': 23, 'sub': 96}],
            'notes': 'special_status=146 (0x92) exchange/pet tickets send C->S AC 23, 96 (0x60)',
        },
        {
            'id': 'bag_spec66_transform_riceball_ac23_114',
            'source_func': 'FUN_007cbef8',
            'match': {'special_statuses': [66]},
            'client_sends': [{'ac': 23, 'sub': 114}],
            'notes': 'special_status=66 (0x42) transform riceballs -> FUN_00571e9c -> C->S AC 23, 114 (0x72)',
        },
        {
            'id': 'bag_spec130_repair_tool_ac23_84',
            'source_func': 'FUN_007cbef8',
            'match': {'special_statuses': [130]},
            'client_sends': [{'ac': 23, 'sub': 84}],
            'notes': 'special_status=130 (0x82) repair tools (34104/34105) -> FUN_005a5360 -> C->S AC 23, 84 (0x54)',
        },
        {
            'id': 'bag_pliers_ac23_86',
            'source_func': 'FUN_007cbef8',
            'match': {'item_ids': [34152, 34155]},
            'client_sends': [{'ac': 23, 'sub': 86}],
            'notes': '34152/34155 pliers -> FUN_005e6d9c -> C->S AC 23, 86 (0x56)',
        },
        {
            'id': 'bag_battle_delay_clock_ac23_107',
            'source_func': 'FUN_007cbef8',
            'match': {'item_ids': [34166]},
            'client_sends': [{'ac': 23, 'sub': 107}],
            'notes': '34166 delay clock in battle -> C->S AC 23, 107 (0x6b)',
        },
        {
            'id': 'bag_space_capsule_ac23_125',
            'source_func': 'FUN_007cbef8',
            'match': {'item_ids': [34270]},
            'client_sends': [{'ac': 23, 'sub': 125}],
            'notes': '34270 vehicle capsule -> FUN_00601c7c -> C->S AC 23, 125 (0x7d)',
        },
        {
            'id': 'bag_furniture_capsule_ac23_137',
            'source_func': 'FUN_007cbef8',
            'match': {'item_ids': [34556]},
            'client_sends': [{'ac': 23, 'sub': 137}],
            'notes': '34556 light furniture capsule -> FUN_006025e8 -> C->S AC 23, 137 (0x89)',
        },
        {
            'id': 'bag_potential_pills_ac23_126_130',
            'source_func': 'FUN_00751ab4',
            'match': {'item_ids': [34269, 34289, 34350, 34351]},
            'client_sends': [{'ac': 23, 'sub': 126}, {'ac': 23, 'sub': 130}],
            'notes': 'Potential pills (34269/34289/34350 -> 23,126; 34351 return pill -> 23,130)',
        },
        {
            'id': 'bag_pet_rebirth_pills_ac23_135',
            'source_func': 'FUN_007cbef8',
            'match': {'special_statuses': [152, 173]},
            'client_sends': [{'ac': 23, 'sub': 135}],
            'notes': 'special_status=152/173 (0x98/0xad) companion rebirth pills -> C->S AC 23, 135 (0x87)',
        },
        {
            'id': 'equip_saddle_enhance_pill_ac23_136',
            'source_func': 'RE_00746836',
            'match': {'special_statuses': [153], 'item_ids': [34477]},
            'client_sends': [{'ac': 23, 'sub': 136}],
            'notes': '34477 (spec=153/0x99) double-clicked in pet equip tab -> C->S AC 23, 136 (0x88)',
        },
        {
            'id': 'bag_tent_color_clay_ac23_94_92_93',
            'source_func': 'FUN_007cbef8',
            'match': {'item_ids': [34022, 34160, 34455]},
            'client_sends': [{'ac': 23, 'sub': 94}, {'ac': 23, 'sub': 92}, {'ac': 23, 'sub': 93}],
            'notes': '34022 palette / 34160 clay / 34455 skin -> FUN_005ed1a0 sends AC 23,94; confirm sends AC 23,92 / 23,93',
        },
        {
            'id': 'bag_tent_skins_ac65_12',
            'source_func': 'FUN_007cbef8',
            'classifier': 'FUN_007e9dc8',
            'match': {'item_ids': classifiers.get('FUN_007e9dc8', {}).get('item_ids', [])},
            'client_sends': [{'ac': 65, 'sub': 12}],
            'notes': '20 tent-skin items classified by FUN_007e9dc8 send C->S AC 65, 12 (0x41, 0x0c)',
        },
        {
            'id': 'bag_dog_bone_ac23_91',
            'source_func': 'FUN_007cbef8',
            'match': {'item_ids': [34017]},
            'client_sends': [{'ac': 23, 'sub': 91}],
            'notes': '34017 dog bone -> FUN_005eabdc / FUN_005ead88 -> C->S AC 23, 91 (0x5b)',
        },
        {
            'id': 'bag_fuel_tank_ac23_134',
            'source_func': 'FUN_00751ab4',
            'match': {'item_ids': [34399]},
            'client_sends': [{'ac': 23, 'sub': 134}],
            'notes': '34399 fuel storage tank -> FUN_005e3ce0 / FUN_005e3fb8 -> C->S AC 23, 134 (0x86)',
        },
        {
            'id': 'bag_gift_box_pack_ac62_34_ac23_112',
            'source_func': 'FUN_00751ab4',
            'classifier': 'FUN_007e6de4',
            'match': {'item_ids': [34059, 34194, 34200, 34515, 34516]},
            'client_sends': [{'ac': 62, 'sub': 34}, {'ac': 23, 'sub': 112}],
            'notes': '34059/34194/34515 -> AC 62,34; 34194/34200/34515/34516 pack box UI FUN_005d2314 -> C->S AC 23,112 (0x70 @ 0x005d2b97)',
        },
        {
            'id': 'bag_restore_box_ac23_105',
            'source_func': 'FUN_00751ab4',
            'match': {'item_ids': [34198, 34631]},
            'client_sends': [{'ac': 23, 'sub': 105}],
            'notes': '34198 restore box (FUN_005d3124 -> 0x005d3612) & 34631 (FUN_005d3c38 -> 0x005d451a) send C->S AC 23, 105 (0x69)',
        },
        {
            'id': 'bag_sew_needle_weapon_mold_ui',
            'source_func': 'FUN_00751ab4',
            'match': {'item_ids': [34167, 34170]},
            'client_sends': [{'ac': 23, 'sub': 14}],
            'notes': '34167 sewing kit & 34170 weapon mold open UI FUN_005d04d4 (verify confirm subcode if non-14)',
        },
        {
            'id': 'bag_warp_scroll_34163_ac23_89',
            'source_func': 'FUN_007cbef8',
            'match': {'item_ids': [34163]},
            'client_sends': [{'ac': 23, 'sub': 89}],
            'notes': '34163 teleport scroll (mode 1 -> FUN_005f7b60 -> C->S AC 23,89 @ 0x005f8210)',
        },
        {
            'id': 'bag_bamboo_copter_ac23_109',
            'source_func': 'FUN_007cbef8',
            'classifier': 'FUN_007e9778',
            'match': {'item_ids': [34169, 34332]},
            'client_sends': [{'ac': 23, 'sub': 109}],
            'notes': '34169/34332 bamboo copter (mode 2 -> FUN_005f7b60 -> C->S AC 23,109 @ 0x005f8d30)',
        },
        {
            'id': 'bag_alt_use_ac23_82',
            'source_func': 'FUN_007cbef8',
            'match': {'special_statuses': []},
            'client_sends': [{'ac': 23, 'sub': 82}],
            'notes': 'FUN_007cbef8 param_4!=0 alternate/hotkey use path sends C->S AC 23, 82 (0x52) instead of 23, 15',
        },
        {
            'id': 'bag_type17_26_misc_ac23_181',
            'source_func': 'FUN_00751ab4',
            'match': {'item_ids': []},
            'client_sends': [{'ac': 23, 'sub': 181}],
            'notes': 'FUN_00751ab4 L843 sends C->S AC 23, 181 (0xb5) after FUN_007c6520 check',
        },
        {
            'id': 'bag_super_bag_ac62_50',
            'source_func': 'FUN_00751ab4',
            'classifier': 'FUN_007e8d98',
            'match': {'item_ids': [34106]},
            'client_sends': [{'ac': 62, 'sub': 50}],
            'notes': '34106 super handbag -> C->S AC 62, 50 (0x3e, 0x32)',
        },
        {
            'id': 'bag_stat_reset_scrolls_ac23_83_85',
            'source_func': 'FUN_007cbef8',
            'classifier': 'FUN_007e9314',
            'match': {'item_ids': [34089, 34122, 34137, 34139, 34514]},
            'client_sends': [{'ac': 23, 'sub': 83}, {'ac': 23, 'sub': 85}],
            'notes': 'Stat reset/reallocation scrolls (34089/34122/34137/34139/34514) classified by FUN_007e9314 -> C->S AC 23, 83 / 85',
        },
        {
            'id': 'bag_satellite_locator_ac74',
            'source_func': 'FUN_007cbef8',
            'classifier': 'FUN_007e9390',
            'match': {'item_ids': [34006, 34195, 34373]},
            'client_sends': [{'ac': 74, 'sub': 1}, {'ac': 74, 'sub': 4}],
            'notes': 'Satellite locators (34006/34195/34373) classified by FUN_007e9390 -> UI 0x0052fed4 -> C->S AC 74, 1 / 4',
        },
        {
            'id': 'bag_stat_boost_pills_ac184',
            'source_func': 'FUN_007cbef8',
            'classifier': 'FUN_007e9d34',
            'match': {'item_ids': [34445, 34446, 34447, 34448, 34449, 34450]},
            'client_sends': [{'ac': 184, 'sub': 1}],
            'notes': 'Stat boost pills (34445..34450) classified by FUN_007e9d34 -> UI 0x00548a58 -> C->S AC 184, 1',
        },
    ]
    return routes


def main():
    raw_path = os.path.join(ROOT, 'ghidra_out', 're', 'ac23_raw_extract.json')
    out_path = os.path.join(ROOT, 'client_re', 'ac23_client_send_matrix.json')

    with open(raw_path, 'r', encoding='utf-8') as f:
        raw = json.load(f)
    items = w.load_items(os.path.join(ROOT, 'server', 'data'))

    classifiers = extract_classifier_rules(raw, items)
    routes = extract_dispatch_routes(raw, items, classifiers)

    # Compact SEND AC 23 subcode table
    subcodes = {}
    all_subs = sorted(set(int(k) for k in raw['jt_entries'].keys()) | set(int(k) for k in raw['callers_by_sub'].keys()))
    for sub in all_subs:
        sk = str(sub)
        jt = raw['jt_entries'].get(sk)
        callers = raw['callers_by_sub'].get(sk, [])
        subcodes[sk] = {
            'sub': sub,
            'hex': '0x%02x' % sub,
            'jt_va': jt['va'] if jt else None,
            'caller_count': len(callers),
            'caller_funcs': sorted(set(c['func_name'] for c in callers)),
            'callsites': [c['callsite'] for c in callers[:8]],
        }

    matrix = {
        'meta': {
            'binary': 'aLogin.exe',
            'send_dispatcher_va': '0x006b6200',
            'ac23_send_jt_va': '0x006bc0aa',
            'total_send_xrefs': raw['total_send_xrefs'],
            'total_ac23_xrefs': raw['total_ac23_xrefs'],
            'unresolved_send_xrefs': raw['unresolved_send_xrefs'],
            'active_ac23_jt_subcodes': len(raw['jt_entries']),
            'generated_by': 'tools/ghidra_scripts/ExportAc23Matrix.java + tools/build_ac23_matrix.py',
        },
        'send_ac23_subcodes': subcodes,
        'item_classifiers': classifiers,
        'item_dispatch_routes': routes,
    }

    os.makedirs(os.path.dirname(out_path), exist_ok=True)
    with open(out_path, 'w', encoding='utf-8', newline='\n') as f:
        json.dump(matrix, f, ensure_ascii=False, indent=2)
    print('Wrote %s (subcodes=%d, classifiers=%d, routes=%d)' % (
        out_path, len(subcodes), len(classifiers), len(routes)))


if __name__ == '__main__':
    main()
