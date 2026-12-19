#!/usr/bin/env python3
"""
Patch D:\\Game\\WLO\\client\\aLogin.exe to increase movement speed when riding a pet/animal
(player+0x20a4 == 1) by +50% (1.5x, configurable via --mult).

Verified disassembly in FUN_00804078 (character movement tick):
  008041db: DD 83 E0 1E 00 00   FLD  QWORD PTR [EBX + 0x1EE0]  ; base walk speed (px/ms)
  008041e1: DC 44 24 28         FADD QWORD PTR [ESP + 0x28]    ; + vehicle/terrain bonus
  008041e5: DC 4C 24 20         FMUL QWORD PTR [ESP + 0x20]    ; * deltaMs

Patch places a 32-byte code cave in the existing .autopw section at VA 0x00c92800
(raw offset 0x51f000, unused zero-filled tail of .autopw):
  00c92800: DD 83 E0 1E 00 00         FLD  QWORD PTR [EBX + 0x1EE0]
  00c92806: DC 44 24 28               FADD QWORD PTR [ESP + 0x28]
  00c9280a: 80 BB A4 20 00 00 01      CMP  BYTE PTR [EBX + 0x20A4], 1
  00c92811: 75 06                     JNE  0x00c92819
  00c92813: DC 0D 20 28 C9 00         FMUL QWORD PTR [0x00c92820]  ; * 1.5
  00c92819: E9 C7 19 B7 FF            JMP  0x008041e5
  00c92820: <double mult>

Usage:
  python tools/patch_alogin_petmount_speed.py             # apply 1.5x (+50%)
  python tools/patch_alogin_petmount_speed.py --mult 1.8  # apply custom multiplier
  python tools/patch_alogin_petmount_speed.py --revert    # restore original bytes
"""

import argparse
import os
import shutil
import struct
import sys

CLIENT_EXE = r"D:\Game\WLO\client\aLogin.exe"
BACKUP_EXE = r"D:\Game\WLO\client\aLogin.exe.bak_petmount_speed"

TEXT_BIAS = 0x400C00
VA_HOOK = 0x008041DB
FO_HOOK = VA_HOOK - TEXT_BIAS
VA_RETURN = 0x008041E5

ORIG_HOOK = bytes.fromhex("dd83e01e0000dc442428")  # 10 bytes
CAVE_OFFSET_IN_AUTOPW = 0x800
CAVE_TOTAL_SIZE = 0x30  # code + 8-byte double constant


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


def rel32(src_va, dst_va):
    return struct.pack("<i", dst_va - (src_va + 5))


def build_cave(cave_va, mult):
    const_va = cave_va + 0x20
    code = bytearray()
    code += bytes.fromhex("dd83e01e0000")          # FLD  QWORD PTR [EBX + 0x1EE0]
    code += bytes.fromhex("dc442428")              # FADD QWORD PTR [ESP + 0x28]
    code += bytes.fromhex("80bba420000001")        # CMP  BYTE PTR [EBX + 0x20A4], 1
    code += bytes.fromhex("7506")                  # JNE  +6 (skip FMUL)
    code += b"\xdc\x0d" + struct.pack("<I", const_va)  # FMUL QWORD PTR [const_va]
    jmp_va = cave_va + len(code)
    code += b"\xe9" + rel32(jmp_va, VA_RETURN)     # JMP  0x008041E5
    assert len(code) <= 0x20, f"Cave code too large: {len(code)}"
    buf = bytearray(CAVE_TOTAL_SIZE)
    buf[0:len(code)] = code
    buf[0x20:0x28] = struct.pack("<d", float(mult))
    return bytes(buf)


def main():
    parser = argparse.ArgumentParser()
    parser.add_argument("--mult", type=float, default=1.5, help="Pet mount speed multiplier (default: 1.5 = +50%)")
    parser.add_argument("--revert", action="store_true", help="Revert patch back to original bytes")
    args = parser.parse_args()

    if not os.path.exists(CLIENT_EXE):
        print("ERROR: client exe not found:", CLIENT_EXE)
        sys.exit(1)

    data = bytearray(open(CLIENT_EXE, "rb").read())
    sec = find_autopw_section(data)
    if sec is None:
        print("ERROR: .autopw section not found in aLogin.exe (run patch_alogin_autopass.py first)")
        sys.exit(1)

    sec_va, sec_raw, sec_rsz = sec
    if CAVE_OFFSET_IN_AUTOPW + CAVE_TOTAL_SIZE > sec_rsz:
        print("ERROR: .autopw section too small for cave")
        sys.exit(1)

    cave_va = sec_va + CAVE_OFFSET_IN_AUTOPW
    cave_fo = sec_raw + CAVE_OFFSET_IN_AUTOPW
    patched_hook = b"\xe9" + rel32(VA_HOOK, cave_va) + b"\x90" * 5
    cur_hook = bytes(data[FO_HOOK:FO_HOOK + 10])

    if args.revert:
        if cur_hook == ORIG_HOOK:
            print("aLogin.exe is already unpatched.")
            return
        if cur_hook != patched_hook:
            print(f"ERROR: unexpected hook bytes at {hex(VA_HOOK)}: {cur_hook.hex()}")
            sys.exit(1)
        data[FO_HOOK:FO_HOOK + 10] = ORIG_HOOK
        data[cave_fo:cave_fo + CAVE_TOTAL_SIZE] = b"\x00" * CAVE_TOTAL_SIZE
        with open(CLIENT_EXE, "wb") as f:
            f.write(data)
        print("SUCCESS: Reverted pet mount speed patch in", CLIENT_EXE)
        return

    if args.mult <= 0.1 or args.mult > 5.0:
        print("ERROR: --mult must be between 0.1 and 5.0")
        sys.exit(1)

    if cur_hook == ORIG_HOOK:
        cur_cave = bytes(data[cave_fo:cave_fo + CAVE_TOTAL_SIZE])
        if any(b != 0 for b in cur_cave):
            print(f"ERROR: target cave at {hex(cave_va)} is not zero-filled")
            sys.exit(1)
        if not os.path.exists(BACKUP_EXE):
            shutil.copy2(CLIENT_EXE, BACKUP_EXE)
            print("Backed up to:", BACKUP_EXE)
    elif cur_hook != patched_hook:
        print(f"ERROR: unexpected bytes at {hex(VA_HOOK)}: {cur_hook.hex()}")
        sys.exit(1)

    data[FO_HOOK:FO_HOOK + 10] = patched_hook
    data[cave_fo:cave_fo + CAVE_TOTAL_SIZE] = build_cave(cave_va, args.mult)
    with open(CLIENT_EXE, "wb") as f:
        f.write(data)
    pct = int(round((args.mult - 1.0) * 100))
    print(f"SUCCESS: Patched {CLIENT_EXE} @ {hex(VA_HOOK)} -> {hex(cave_va)} (pet mount speed = {args.mult:.2f}x / {pct:+d}%)")


if __name__ == "__main__":
    main()
