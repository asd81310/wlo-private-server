#!/usr/bin/env python3
"""
Patch D:\\Game\\WLO\\client\\aLogin.exe so the Chaos Crystal UI (FUN_0057a9b8 & FUN_00579fb4)
reads BombID (+0xF9, byte stage 0..16) instead of SocketID (+0xEA, ushort) when checking
whether an item can be placed in the Chaos Crystal pot and when submitting AC 23,127.

This enables Plan B dual-layer Chaos Crystal (BombID 1..16) to coexist with normal
diamond socketing (SocketID) without triggering the client-side "已經鑲嵌過了" block.

Patch sites (in-place, zero code cave needed):
  1. FUN_0057a9b8 @ 0x0057ab8a .. 0x0057abcc (66 bytes)
     Original: CMP WORD [EAX+0xEA], 0; JE 0x57abcc; <scan 32-entry table for SocketID>
     Patched:  MOV DL, BYTE [EAX+0xF9]; MOV [ESP], DL; NOP...
  2. FUN_00579fb4 @ 0x0057a1e6 .. 0x0057a22b (69 bytes)
     Original: CMP WORD [EAX+0xEA], 0; JE 0x57a22b; <scan 32-entry table for SocketID>
     Patched:  MOV BL, BYTE [EAX+0xF9]; MOV [ESP], BL; NOP...

Usage:
  python tools/patch_alogin_chaos_coexist.py           # apply patch
  python tools/patch_alogin_chaos_coexist.py --check   # verify current state only
  python tools/patch_alogin_chaos_coexist.py --revert  # restore original bytes
"""

import argparse
import os
import shutil
import sys

CLIENT_EXE = r"D:\Game\WLO\client\aLogin.exe"
BACKUP_EXE = r"D:\Game\WLO\client\aLogin.exe.bak_chaos_coexist"
TEXT_BIAS = 0x400C00

SITES = [
    {
        "name": "FUN_0057a9b8 (drag into Chaos pot)",
        "va": 0x0057AB8A,
        "orig": bytes.fromhex(
            "6683b8ea000000007438b201a11c488b0083c00833c98acb8b2d104f8b008b6d00"
            "8b8c8de8000000668b89ea000000663b087505881424eb094283c00680fa2175d2"
        ),
        "patch_head": bytes.fromhex("8a90f9000000881424"),  # mov dl,[eax+0xf9]; mov [esp],dl
    },
    {
        "name": "FUN_00579fb4 (confirm send AC 23,127)",
        "va": 0x0057A1E6,
        "orig": bytes.fromhex(
            "6683b8ea00000000743bb301a11c488b0083c00833d28a96e90100008b0d104f8b00"
            "8b098b9491e8000000668b92ea000000663b107505881c24eb094383c00680fb2175cf"
        ),
        "patch_head": bytes.fromhex("8a98f9000000881c24"),  # mov bl,[eax+0xf9]; mov [esp],bl
    },
    {
        "name": "FUN_00579fb4 (allow continuous enhance after slot refresh)",
        "va": 0x0057A0F6,
        "orig": bytes.fromhex("3c1b7422"),  # cmp al, 0x1b; je +0x22 -> 0x0057a11c
        "patch_head": bytes.fromhex("3c1beb22"),  # cmp al, 0x1b; jmp +0x22 -> 0x0057a11c
    },
    {
        "name": "FUN_00579fb4 (keep +0x1eb ready flag = 1 after sending AC 23,127)",
        "va": 0x0057A383,
        "orig": bytes.fromhex("c686eb01000000"),  # mov byte [esi+0x1eb], 0
        "patch_head": bytes.fromhex("c686eb01000001"),  # mov byte [esi+0x1eb], 1
    },
    {
        "name": "FUN_00579eb3 (skip '確定使用真混沌結晶強化嗎?' confirm dialog)",
        "va": 0x00579EB3,
        "orig": bytes.fromhex("5368"),  # push ebx; push ... (starts dialog setup)
        "patch_head": bytes.fromhex("eb65"),  # jmp +0x65 -> 0x00579f1a (mov eax,ebx; call FUN_00579fb4)
    },
]


def main():
    parser = argparse.ArgumentParser()
    parser.add_argument("--check", action="store_true", help="Only check current bytes")
    parser.add_argument("--revert", action="store_true", help="Revert patch to original bytes")
    args = parser.parse_args()

    if not os.path.exists(CLIENT_EXE):
        print("ERROR: client exe not found:", CLIENT_EXE)
        sys.exit(1)

    data = bytearray(open(CLIENT_EXE, "rb").read())

    # Build full padded patch byte arrays and verify every site
    states = []
    for s in SITES:
        fo = s["va"] - TEXT_BIAS
        orig = s["orig"]
        patch = s["patch_head"] + b"\x90" * (len(orig) - len(s["patch_head"]))
        assert len(patch) == len(orig)
        cur = bytes(data[fo:fo + len(orig)])
        if cur == orig:
            st = "ORIG"
        elif cur == patch:
            st = "PATCHED"
        else:
            st = "UNKNOWN"
        states.append((s, fo, orig, patch, st))
        print(f"[{st}] {s['name']} @ VA 0x{s['va']:08x} (fo 0x{fo:x}, {len(orig)} bytes)")

    if args.check:
        sys.exit(0)

    if any(st == "UNKNOWN" for _, _, _, _, st in states):
        print("ERROR: Unknown bytes detected; refusing to modify aLogin.exe.")
        sys.exit(2)

    if args.revert:
        if all(st == "ORIG" for _, _, _, _, st in states):
            print("Already original; nothing to revert.")
            return
        for s, fo, orig, patch, st in states:
            data[fo:fo + len(orig)] = orig
        open(CLIENT_EXE, "wb").write(data)
        print("Reverted aLogin.exe to original Chaos Crystal checks.")
        return

    if all(st == "PATCHED" for _, _, _, _, st in states):
        print("Already patched; nothing to do.")
        return

    if not os.path.exists(BACKUP_EXE):
        shutil.copy2(CLIENT_EXE, BACKUP_EXE)
        print("Backup saved to:", BACKUP_EXE)

    for s, fo, orig, patch, st in states:
        data[fo:fo + len(orig)] = patch
    open(CLIENT_EXE, "wb").write(data)
    print("Successfully patched aLogin.exe for dual-layer Chaos Crystal (BombID + SocketID).")


if __name__ == "__main__":
    main()
