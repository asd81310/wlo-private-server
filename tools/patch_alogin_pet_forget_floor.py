#!/usr/bin/env python3
"""Patch aLogin.exe pet forget-scroll base stat floor check.

Replaces the 5 client-side checks (STR/CON/INT/WIS/AGI):
    minAllowed = (Npc.dat[pet.NpcID].Stat / 2) + PotentialCumulative[pet.Potential]
with:
    minAllowed = 1 + PotentialCumulative[pet.Potential]

Matches server-side MallBoxHelper stat floor logic so 31xxx mall/reborn pets
whose Npc.dat records store Lv.100 templates (e.g. Snow Woman 31148) can use
pet forget scrolls at lower levels.

Usage:
    python tools/patch_alogin_pet_forget_floor.py          # apply patch
    python tools/patch_alogin_pet_forget_floor.py --check  # inspect status
    python tools/patch_alogin_pet_forget_floor.py --revert # restore original bytes
"""

import os
import shutil
import sys

EXE_PATH = r"D:\Game\WLO\client\aLogin.exe"
BACKUP_PATH = r"D:\Game\WLO\client\aLogin.exe.bak_pet_forget_floor"

NEXT6 = bytes.fromhex("8b15a0568b00")
PATCH_BYTES = bytes.fromhex("b801000000") + (b"\x90" * 13)  # mov eax, 1; 13x nop

SITES = [
    ("STR", 0x00755326, 0x354726, bytes.fromhex("6bc0458b0dd4468b008b090fb7444132d1e8")),
    ("CON", 0x007553CF, 0x3547CF, bytes.fromhex("6bc0458b0dd4468b008b090fb7444134d1e8")),
    ("INT", 0x00755478, 0x354878, bytes.fromhex("6bc0458b0dd4468b008b090fb7444136d1e8")),
    ("WIS", 0x00755521, 0x354921, bytes.fromhex("6bc0458b0dd4468b008b090fb7444138d1e8")),
    ("AGI", 0x007555CA, 0x3549CA, bytes.fromhex("6bc0458b0dd4468b008b090fb744413ad1e8")),
]


def inspect_data(data):
    statuses = []
    for name, va, fo, orig in SITES:
        cur = data[fo:fo + len(orig)]
        nxt = data[fo + len(orig):fo + len(orig) + len(NEXT6)]
        if nxt != NEXT6:
            raise RuntimeError(
                "Unexpected trailing bytes at %s VA 0x%08x (fo 0x%06x): %s (expected %s)"
                % (name, va, fo, nxt.hex(), NEXT6.hex())
            )
        if cur == PATCH_BYTES:
            statuses.append((name, va, fo, "PATCHED"))
        elif cur == orig:
            statuses.append((name, va, fo, "ORIG"))
        else:
            raise RuntimeError(
                "Unexpected bytes at %s VA 0x%08x (fo 0x%06x): %s"
                % (name, va, fo, cur.hex())
            )
    return statuses


def main():
    mode = "apply"
    if "--check" in sys.argv:
        mode = "check"
    elif "--revert" in sys.argv:
        mode = "revert"

    with open(EXE_PATH, "rb") as f:
        data = bytearray(f.read())

    statuses = inspect_data(data)

    if mode == "check":
        for name, va, fo, st in statuses:
            print("[%s] %s pet forget floor @ VA 0x%08x (fo 0x%06x, %d bytes)" % (st, name, va, fo, len(PATCH_BYTES)))
        return

    if mode == "revert":
        changed = 0
        for (name, va, fo, orig), (_, _, _, st) in zip(SITES, statuses):
            if st == "PATCHED":
                data[fo:fo + len(orig)] = orig
                changed += 1
        if changed > 0:
            with open(EXE_PATH, "wb") as f:
                f.write(data)
        print("Reverted %d site(s) in %s" % (changed, EXE_PATH))
        return

    # apply mode
    need_patch = [s for s in statuses if s[3] == "ORIG"]
    if not need_patch:
        print("All %d sites are already [PATCHED]." % len(SITES))
        return

    if not os.path.exists(BACKUP_PATH):
        shutil.copy2(EXE_PATH, BACKUP_PATH)
        print("Backed up original to %s" % BACKUP_PATH)

    changed = 0
    for (name, va, fo, orig), (_, _, _, st) in zip(SITES, statuses):
        if st == "ORIG":
            data[fo:fo + len(orig)] = PATCH_BYTES
            print("[PATCHED] %s pet forget floor @ VA 0x%08x (fo 0x%06x, %d bytes)" % (name, va, fo, len(PATCH_BYTES)))
            changed += 1
        else:
            print("[ALREADY] %s pet forget floor @ VA 0x%08x (fo 0x%06x)" % (name, va, fo))

    with open(EXE_PATH, "wb") as f:
        f.write(data)
    print("Done: patched %d site(s) in %s" % (changed, EXE_PATH))


if __name__ == "__main__":
    main()
