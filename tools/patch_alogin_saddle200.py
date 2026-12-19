#!/usr/bin/env python3
"""
Patch D:\\Game\\WLO\\client\\aLogin.exe hardcoded saddle enhancement cap from +80 (0x50) to +200 (0xC8).

Target instruction (verified in aLogin.exe @ 0x007468fb, inside 34477 馬鞍強化丸 click handler):
  007468fb: 80 78 1C 50    CMP BYTE PTR [EAX + 0x1C], 0x50  (80)
  007468ff: 72 1F          JB  +0x1F (unsigned comparison)

Patched to:
  007468fb: 80 78 1C C8    CMP BYTE PTR [EAX + 0x1C], 0xC8  (200)
  007468ff: 72 1F          JB  +0x1F
"""

import os
import shutil
import sys

CLIENT_EXE = r"D:\Game\WLO\client\aLogin.exe"
BACKUP_EXE = r"D:\Game\WLO\client\aLogin.exe.bak_saddle80"
TEXT_BIAS = 0x400c00
VA_CMP = 0x007468fb
FO_CMP = VA_CMP - TEXT_BIAS

ORIG = b"\x80\x78\x1c\x50\x72\x1f"
PATCHED = b"\x80\x78\x1c\xc8\x72\x1f"


def main():
    if not os.path.exists(CLIENT_EXE):
        print("ERROR: client exe not found:", CLIENT_EXE)
        sys.exit(1)

    data = bytearray(open(CLIENT_EXE, "rb").read())
    cur = bytes(data[FO_CMP:FO_CMP + 6])
    if cur == PATCHED:
        print("aLogin.exe already patched for +200 saddle cap.")
        return
    if cur != ORIG:
        print(f"ERROR: unexpected bytes at {hex(VA_CMP)}: {cur.hex()} (expected {ORIG.hex()})")
        sys.exit(1)

    if not os.path.exists(BACKUP_EXE):
        shutil.copy2(CLIENT_EXE, BACKUP_EXE)
        print("Backed up to:", BACKUP_EXE)

    data[FO_CMP:FO_CMP + 6] = PATCHED
    with open(CLIENT_EXE, "wb") as f:
        f.write(data)
    print(f"SUCCESS: Patched {CLIENT_EXE} @ {hex(VA_CMP)} (saddle cap 80 -> 200)")


if __name__ == "__main__":
    main()
