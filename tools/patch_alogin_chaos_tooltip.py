#!/usr/bin/env python3
"""
Patch D:\\Game\\WLO\\client\\aLogin.exe equipment tooltip renderer (FUN_0066b818)
to display the Plan B Chaos Crystal stage (BombID 1..16) as an extra line right after
"鑲入: <寶石名稱>" and before "造型: <縫紉名稱>".

Example line shown in tooltip:
  混沌: 晨星結晶(1/16,+6)
  ...
  混沌: 恆彩結晶(16/16,+96)

Hook site (verified in FUN_0066b818):
  0066dea6: 80 7D 85 00    CMP  BYTE PTR [EBP - 0x7B], 0   ; if (local_7f != 0)
  0066deaa: 74 61          JE   0x0066df0d                 ; skip 造型 line
  0066deac: 8B 45 F8       MOV  EAX, [EBP - 0x08]          ; resume 造型 block

Code cave placed in existing .autopw section at offset +0x900 (VA 0x00c92900, 1792B free).
Uses 16 immortal Delphi AnsiString literals (refcount = -1) so there is zero heap
allocation and zero refcount leak.

Usage:
  python tools/patch_alogin_chaos_tooltip.py           # apply patch
  python tools/patch_alogin_chaos_tooltip.py --check   # check current state
  python tools/patch_alogin_chaos_tooltip.py --revert  # restore original bytes
"""

import argparse
import os
import shutil
import struct
import sys

CLIENT_EXE = r"D:\Game\WLO\client\aLogin.exe"
BACKUP_EXE = r"D:\Game\WLO\client\aLogin.exe.bak_chaos_tooltip"

TEXT_BIAS = 0x400C00
VA_HOOK = 0x0066DEA8
FO_HOOK = VA_HOOK - TEXT_BIAS
VA_JE_DST = 0x0066DF0F
VA_RESUME = 0x0066DEAE
ORIG_HOOK = bytes.fromhex("807d85007461")  # 6 bytes

CAVE_OFFSET_IN_AUTOPW = 0x900
CAVE_TOTAL_SIZE = 0x700  # 1792 bytes (0x900..0x1000)

STAGE_NAMES = [
    # 1..16: 混沌結晶 (+6..+96)
    "晨星", "逆天", "橘彩", "綠森",
    "蒼紫", "凝彩", "黑風", "紫氣",
    "白羽", "青蘭", "紫光", "夜影",
    "綠彩", "黃彩", "藍彩", "恆彩",
    # 17..32: 極限魔導石 (+102..+192)
    "魔晨", "魔逆", "魔橘", "魔綠",
    "魔蒼", "魔凝", "魔黑", "魔紫",
    "魔白", "魔青", "魔光", "魔夜",
    "魔綠彩", "魔黃", "魔藍", "魔恆",
]


def find_autopw_section(data):
    pe = struct.unpack_from("<I", data, 0x3C)[0]
    nsec = struct.unpack_from("<H", data, pe + 6)[0]
    opthdr = struct.unpack_from("<H", data, pe + 20)[0]
    imgbase = struct.unpack_from("<I", data, pe + 52)[0]
    sec_off = pe + 24 + opthdr
    for i in range(nsec):
        name, vsz, rva, rsz, raw = struct.unpack_from("<8sIIII", data, sec_off + i * 40)
        if name.rstrip(b"\x00") == b".autopw":
            return imgbase + rva, raw, rsz
    return None


def rel32(src_va, dst_va, insn_len=5):
    return struct.pack("<i", dst_va - (src_va + insn_len))


def build_cave(cave_va):
    table_off = 0x60
    str_off = table_off + len(STAGE_NAMES) * 4
    table_va = cave_va + table_off

    buf = bytearray(CAVE_TOTAL_SIZE)
    cur_off = str_off
    ptrs = []
    for idx, name in enumerate(STAGE_NAMES):
        stage = idx + 1
        bonus = stage * 6
        if stage <= 16:
            text = "混沌: %s(%d/16,+%d)" % (name, stage, bonus)
        else:
            text = "極限: %s(%d/16,+%d)" % (name, stage - 16, bonus)
        raw = text.encode("big5")
        # Delphi AnsiString header: [refcount = -1][length = len(raw)][bytes][null]
        struct.pack_into("<iI", buf, cur_off, -1, len(raw))
        data_off = cur_off + 8
        buf[data_off:data_off + len(raw)] = raw
        buf[data_off + len(raw)] = 0
        ptrs.append(cave_va + data_off)
        cur_off = (data_off + len(raw) + 1 + 3) & ~3

    assert cur_off <= CAVE_TOTAL_SIZE, "Strings overflow cave: %d > %d" % (cur_off, CAVE_TOTAL_SIZE)

    for idx, p in enumerate(ptrs):
        struct.pack_into("<I", buf, table_off + idx * 4, p)

    # Assemble cave code at offset 0
    code = bytearray()
    code += b"\x60"                                          # PUSHAD
    code += b"\x8b\x5d\xf8"                                  # MOV  EBX, [EBP - 0x08]  (param_2)
    code += b"\x85\xdb"                                      # TEST EBX, EBX
    jz_pos = len(code)
    code += b"\x74\x00"                                      # JZ   skip
    code += b"\x0f\xb6\xb3\xf9\x00\x00\x00"                  # MOVZX ESI, BYTE [EBX + 0xF9] (BombID)
    code += b"\x83\xfe\x01"                                  # CMP  ESI, 1
    jb_pos = len(code)
    code += b"\x72\x00"                                      # JB   skip
    code += b"\x83\xfe\x20"                                  # CMP  ESI, 32
    ja_pos = len(code)
    code += b"\x77\x00"                                      # JA   skip
    code += b"\x4e"                                          # DEC  ESI
    code += b"\x8b\x14\xb5" + struct.pack("<I", table_va)    # MOV  EDX, [table_va + ESI*4]
    code += b"\x8b\x45\xfc"                                  # MOV  EAX, [EBP - 0x04]  (param_1)
    code += b"\x8b\x80\x30\x01\x00\x00"                      # MOV  EAX, [EAX + 0x130] (TStrings)
    code += b"\x85\xc0"                                      # TEST EAX, EAX
    jz2_pos = len(code)
    code += b"\x74\x00"                                      # JZ   skip
    code += b"\x8b\x08"                                      # MOV  ECX, [EAX]         (vtable)
    code += b"\xff\x51\x34"                                  # CALL [ECX + 0x34]       (AddLine)

    skip_off = len(code)
    code[jz_pos + 1] = skip_off - (jz_pos + 2)
    code[jb_pos + 1] = skip_off - (jb_pos + 2)
    code[ja_pos + 1] = skip_off - (ja_pos + 2)
    code[jz2_pos + 1] = skip_off - (jz2_pos + 2)

    code += b"\x61"                                          # POPAD
    code += b"\x80\x7d\x85\x00"                              # CMP  BYTE [EBP - 0x7B], 0
    je_va = cave_va + len(code)
    code += b"\x0f\x84" + rel32(je_va, VA_JE_DST, 6)         # JE   0x0066DF0D
    jmp_va = cave_va + len(code)
    code += b"\xe9" + rel32(jmp_va, VA_RESUME, 5)            # JMP  0x0066DEAC

    assert len(code) <= table_off, "Cave code too large: %d > %d" % (len(code), table_off)
    buf[0:len(code)] = code
    return bytes(buf), cur_off, len(code)


def main():
    parser = argparse.ArgumentParser()
    parser.add_argument("--check", action="store_true", help="Only check current state")
    parser.add_argument("--revert", action="store_true", help="Revert patch back to original bytes")
    args = parser.parse_args()

    if not os.path.exists(CLIENT_EXE):
        print("ERROR: client exe not found:", CLIENT_EXE)
        sys.exit(1)

    data = bytearray(open(CLIENT_EXE, "rb").read())
    sec = find_autopw_section(data)
    if sec is None:
        print("ERROR: .autopw section not found in aLogin.exe")
        sys.exit(1)

    sec_va, sec_raw, sec_rsz = sec
    if CAVE_OFFSET_IN_AUTOPW + CAVE_TOTAL_SIZE > sec_rsz:
        print("ERROR: .autopw section too small for cave")
        sys.exit(1)

    cave_va = sec_va + CAVE_OFFSET_IN_AUTOPW
    cave_fo = sec_raw + CAVE_OFFSET_IN_AUTOPW
    cave_bytes, used_bytes, code_bytes = build_cave(cave_va)
    hook_patch = b"\xe9" + rel32(VA_HOOK, cave_va, 5) + b"\x90"  # 6 bytes

    cur_hook = bytes(data[FO_HOOK:FO_HOOK + 6])
    cur_cave = bytes(data[cave_fo:cave_fo + CAVE_TOTAL_SIZE])

    if cur_hook == ORIG_HOOK:
        state = "ORIG"
    elif cur_hook == hook_patch:
        state = "PATCHED"
    else:
        state = "UNKNOWN"

    print("[%s] FUN_0066b818 tooltip hook @ VA 0x%08x -> cave 0x%08x (code=%dB, total=%dB)" % (
        state, VA_HOOK, cave_va, code_bytes, used_bytes))

    if args.check:
        sys.exit(0)

    if state == "UNKNOWN":
        print("ERROR: Unknown bytes at hook site; refusing to patch.")
        sys.exit(2)

    if args.revert:
        if state == "ORIG":
            print("Already original; nothing to revert.")
            return
        data[FO_HOOK:FO_HOOK + 6] = ORIG_HOOK
        data[cave_fo:cave_fo + CAVE_TOTAL_SIZE] = b"\x00" * CAVE_TOTAL_SIZE
        open(CLIENT_EXE, "wb").write(data)
        print("Reverted Chaos Crystal tooltip patch.")
        return

    if state == "PATCHED" and cur_cave == cave_bytes:
        print("Already patched with identical cave; nothing to do.")
        return

    if state == "ORIG" and any(b != 0 for b in cur_cave):
        print("ERROR: .autopw cave region is not zero-filled; refusing to overwrite.")
        sys.exit(3)

    if not os.path.exists(BACKUP_EXE):
        shutil.copy2(CLIENT_EXE, BACKUP_EXE)
        print("Backup saved to:", BACKUP_EXE)

    data[cave_fo:cave_fo + CAVE_TOTAL_SIZE] = cave_bytes
    data[FO_HOOK:FO_HOOK + 6] = hook_patch
    open(CLIENT_EXE, "wb").write(data)
    print("Successfully patched aLogin.exe tooltip to display Chaos Crystal BombID stage 1..16.")


if __name__ == "__main__":
    main()
