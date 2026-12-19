#!/usr/bin/env python3
"""
Patch D:\\Game\\WLO\\client\\aLogin.exe so that:
  1. On successful login (AC 63,2 @ 0x006e13ed), saves (username, password) into
     .\\user\\AccountPass.ini under [Pass] via kernel32!WritePrivateProfileStringA.
  2. On selecting a remembered account in the LoginForm dropdown (FUN_0086423c @ 0x0086426a),
     looks up the password in .\\user\\AccountPass.ini via kernel32!GetPrivateProfileStringA
     and fills LoginForm's Password EditBox (LoginForm+0x158) via FUN_008517bc.

Creates a backup at client\\aLogin.exe.bak_autopass before modifying client\\aLogin.exe.
"""

import os
import shutil
import struct
import sys

CLIENT_EXE = r"D:\Game\WLO\client\aLogin.exe"
BACKUP_EXE = r"D:\Game\WLO\client\aLogin.exe.bak_autopass"

# Verified VAs in aLogin.exe (ImageBase = 0x00400000, .text VA = file_offset + 0x400c00)
TEXT_BIAS = 0x400c00
VA_HOOK1_CALL = 0x006e13ed  # E8 DE 3C 11 00 -> CALL 0x007f50d0 (SaveAccountList)
VA_SAVE_ACCLIST = 0x007f50d0
VA_HOOK2_CALL = 0x0086426a  # E8 4D D5 FE FF -> CALL 0x008517bc (SetEditText)
VA_SET_EDITTEXT = 0x008517bc

VA_LOGINFORM_PPTR = 0x008b47e4
IAT_GETPROCADDR = 0x00c26230
IAT_GETMODHANDLE = 0x00c26234


def p32(v):
    return struct.pack("<I", v & 0xFFFFFFFF)


def rel32(src_va, dst_va):
    return struct.pack("<i", dst_va - (src_va + 5))


def build_section_payload(sec_va):
    """Assemble .autopw section (0x1000 bytes) at virtual address sec_va."""
    buf = bytearray(0x1000)

    # Data strings at +0x300
    va_k32 = sec_va + 0x300
    va_write_ini = sec_va + 0x310
    va_get_ini = sec_va + 0x330
    va_section = sec_va + 0x350
    va_ini_path = sec_va + 0x360
    va_empty = sec_va + 0x380
    va_pass_hdr = sec_va + 0x400
    va_pass_chars = sec_va + 0x408  # Delphi AnsiString literal pointer

    def put_cstr(va, s):
        off = va - sec_va
        b = s.encode("ascii") + b"\x00"
        buf[off:off + len(b)] = b

    put_cstr(va_k32, "kernel32.dll")
    put_cstr(va_write_ini, "WritePrivateProfileStringA")
    put_cstr(va_get_ini, "GetPrivateProfileStringA")
    put_cstr(va_section, "Pass")
    put_cstr(va_ini_path, r".\user\AccountPass.ini")
    put_cstr(va_empty, "")
    buf[va_pass_hdr - sec_va:va_pass_hdr - sec_va + 8] = struct.pack("<iI", -1, 0)

    # ------------------------------------------------------------------
    # Hook 1: Save password on successful login (sec_va + 0x000)
    # Entry: EAX = userEditBox (called in place of CALL 0x007f50d0)
    # ------------------------------------------------------------------
    va_hook1 = sec_va + 0x000
    code1 = bytearray()
    jumps1 = []  # list of (offset_of_rel8, target_label)

    def emit1(b):
        code1.extend(b)

    def jz1():
        emit1(b"\x74\x00")
        jumps1.append(len(code1) - 1)

    emit1(b"\x60")                              # PUSHAD
    emit1(b"\xa1" + p32(VA_LOGINFORM_PPTR))     # MOV EAX, [0x008b47e4]
    emit1(b"\x85\xc0"); jz1()                   # TEST EAX, EAX; JZ done
    emit1(b"\x8b\x00")                          # MOV EAX, [EAX]
    emit1(b"\x85\xc0"); jz1()                   # TEST EAX, EAX; JZ done
    emit1(b"\x8b\xb0" + p32(0x148))             # MOV ESI, [EAX+0x148] (userEditBox)
    emit1(b"\x8b\xb8" + p32(0x158))             # MOV EDI, [EAX+0x158] (passEditBox)
    emit1(b"\x85\xf6"); jz1()                   # TEST ESI, ESI; JZ done
    emit1(b"\x85\xff"); jz1()                   # TEST EDI, EDI; JZ done
    emit1(b"\x8b\xb6" + p32(0x1a0))             # MOV ESI, [ESI+0x1a0] (userStr)
    emit1(b"\x8b\xbf" + p32(0x1a0))             # MOV EDI, [EDI+0x1a0] (passStr)
    emit1(b"\x85\xf6"); jz1()                   # TEST ESI, ESI; JZ done
    emit1(b"\x85\xff"); jz1()                   # TEST EDI, EDI; JZ done
    emit1(b"\x80\x3e\x00"); jz1()               # CMP BYTE PTR [ESI], 0; JZ done
    emit1(b"\x80\x3f\x00"); jz1()               # CMP BYTE PTR [EDI], 0; JZ done
    emit1(b"\x68" + p32(va_k32))                # PUSH "kernel32.dll"
    emit1(b"\xff\x15" + p32(IAT_GETMODHANDLE))  # CALL [GetModuleHandleA]
    emit1(b"\x85\xc0"); jz1()                   # TEST EAX, EAX; JZ done
    emit1(b"\x68" + p32(va_write_ini))          # PUSH "WritePrivateProfileStringA"
    emit1(b"\x50")                              # PUSH EAX
    emit1(b"\xff\x15" + p32(IAT_GETPROCADDR))   # CALL [GetProcAddress]
    emit1(b"\x85\xc0"); jz1()                   # TEST EAX, EAX; JZ done
    emit1(b"\x68" + p32(va_ini_path))           # PUSH ".\user\AccountPass.ini"
    emit1(b"\x57")                              # PUSH EDI (passStr)
    emit1(b"\x56")                              # PUSH ESI (userStr)
    emit1(b"\x68" + p32(va_section))            # PUSH "Pass"
    emit1(b"\xff\xd0")                          # CALL EAX

    done1_off = len(code1)
    for jpos in jumps1:
        disp = done1_off - (jpos + 1)
        assert -128 <= disp <= 127, f"Hook1 rel8 overflow: {disp}"
        code1[jpos] = disp & 0xFF

    emit1(b"\x61")                              # POPAD
    jmp_va = va_hook1 + len(code1)
    emit1(b"\xe9" + rel32(jmp_va, VA_SAVE_ACCLIST))  # JMP SaveAccountList
    assert len(code1) < 0x100
    buf[0x000:len(code1)] = code1

    # ------------------------------------------------------------------
    # Hook 2: Auto-fill password on dropdown select (sec_va + 0x100)
    # Entry: EAX = editBox, EDX = selectedUserStr (replaces CALL 0x008517bc)
    # ------------------------------------------------------------------
    va_hook2 = sec_va + 0x100
    code2 = bytearray()
    jumps2_done = []

    def emit2(b):
        code2.extend(b)

    def jz2_done():
        emit2(b"\x0f\x84\x00\x00\x00\x00")
        jumps2_done.append(len(code2) - 4)

    def jnz2_done():
        emit2(b"\x0f\x85\x00\x00\x00\x00")
        jumps2_done.append(len(code2) - 4)

    emit2(b"\x60")                              # PUSHAD (EAX=+28, EDX=+20)
    call_orig_va = va_hook2 + len(code2)
    emit2(b"\xe8" + rel32(call_orig_va, VA_SET_EDITTEXT))  # CALL SetEditText(editBox, userStr)
    emit2(b"\x8b\x5c\x24\x1c")                  # MOV EBX, [ESP+0x1c] (editBox)
    emit2(b"\x8b\x74\x24\x14")                  # MOV ESI, [ESP+0x14] (userStr)
    emit2(b"\x85\xf6"); jz2_done()              # TEST ESI, ESI; JZ done2
    emit2(b"\x80\x3e\x00"); jz2_done()          # CMP BYTE PTR [ESI], 0; JZ done2
    emit2(b"\xa1" + p32(VA_LOGINFORM_PPTR))     # MOV EAX, [0x008b47e4]
    emit2(b"\x85\xc0"); jz2_done()              # TEST EAX, EAX; JZ done2
    emit2(b"\x8b\x00")                          # MOV EAX, [EAX]
    emit2(b"\x85\xc0"); jz2_done()              # TEST EAX, EAX; JZ done2
    emit2(b"\x39\x98" + p32(0x148)); jnz2_done()  # CMP [EAX+0x148], EBX; JNZ done2
    emit2(b"\x8b\xb8" + p32(0x158))             # MOV EDI, [EAX+0x158] (passEditBox)
    emit2(b"\x85\xff"); jz2_done()              # TEST EDI, EDI; JZ done2
    emit2(b"\x68" + p32(va_k32))                # PUSH "kernel32.dll"
    emit2(b"\xff\x15" + p32(IAT_GETMODHANDLE))  # CALL [GetModuleHandleA]
    emit2(b"\x85\xc0"); jz2_done()              # TEST EAX, EAX; JZ done2
    emit2(b"\x68" + p32(va_get_ini))            # PUSH "GetPrivateProfileStringA"
    emit2(b"\x50")                              # PUSH EAX
    emit2(b"\xff\x15" + p32(IAT_GETPROCADDR))   # CALL [GetProcAddress]
    emit2(b"\x85\xc0"); jz2_done()              # TEST EAX, EAX; JZ done2
    emit2(b"\x68" + p32(va_ini_path))           # PUSH ".\user\AccountPass.ini"
    emit2(b"\x6a\x40")                          # PUSH 64
    emit2(b"\x68" + p32(va_pass_chars))         # PUSH passBufChars
    emit2(b"\x68" + p32(va_empty))              # PUSH ""
    emit2(b"\x56")                              # PUSH ESI (userStr)
    emit2(b"\x68" + p32(va_section))            # PUSH "Pass"
    emit2(b"\xff\xd0")                          # CALL EAX -> len in EAX
    emit2(b"\x85\xc0")                          # TEST EAX, EAX
    emit2(b"\x74\x00")                          # JZ clear_pass
    jz_clear_pos = len(code2) - 1

    # Found password: set Delphi AnsiString header (-1, len) and fill passEditBox
    emit2(b"\xc7\x05" + p32(va_pass_hdr) + p32(0xFFFFFFFF))  # MOV DWORD PTR [va_pass_hdr], -1
    emit2(b"\xa3" + p32(va_pass_hdr + 4))       # MOV [va_pass_hdr+4], EAX
    emit2(b"\xba" + p32(va_pass_chars))         # MOV EDX, va_pass_chars
    emit2(b"\xeb\x00")                          # JMP set_pass
    jmp_set_pos = len(code2) - 1

    clear_off = len(code2)
    code2[jz_clear_pos] = (clear_off - (jz_clear_pos + 1)) & 0xFF
    emit2(b"\x31\xd2")                          # XOR EDX, EDX (clear passEditBox)

    set_off = len(code2)
    code2[jmp_set_pos] = (set_off - (jmp_set_pos + 1)) & 0xFF
    emit2(b"\x89\xf8")                          # MOV EAX, EDI (passEditBox)
    call_set2_va = va_hook2 + len(code2)
    emit2(b"\xe8" + rel32(call_set2_va, VA_SET_EDITTEXT))  # CALL SetEditText(passEditBox, EDX)

    done2_off = len(code2)
    for jpos in jumps2_done:
        disp = done2_off - (jpos + 4)
        code2[jpos:jpos + 4] = struct.pack("<i", disp)

    emit2(b"\x61")                              # POPAD
    emit2(b"\xc3")                              # RET
    assert len(code2) < 0x100
    buf[0x100:0x100 + len(code2)] = code2

    return bytes(buf), va_hook1, va_hook2


def main():
    if not os.path.exists(CLIENT_EXE):
        print("ERROR: client exe not found:", CLIENT_EXE)
        sys.exit(1)

    data = bytearray(open(CLIENT_EXE, "rb").read())
    pe = struct.unpack_from("<I", data, 0x3c)[0]
    nsect = struct.unpack_from("<H", data, pe + 6)[0]
    opt = struct.unpack_from("<H", data, pe + 20)[0]
    imgbase = struct.unpack_from("<I", data, pe + 52)[0]
    sect_off = pe + 24 + opt

    # Check if already patched
    for i in range(nsect):
        name = data[sect_off + i * 40:sect_off + i * 40 + 8].rstrip(b"\x00")
        if name == b".autopw":
            print("aLogin.exe already has .autopw section; restore from backup to re-patch.")
            sys.exit(0)

    # Verify exact original call bytes at Hook 1 and Hook 2
    fo1 = VA_HOOK1_CALL - TEXT_BIAS
    fo2 = VA_HOOK2_CALL - TEXT_BIAS
    orig1 = bytes(data[fo1:fo1 + 5])
    orig2 = bytes(data[fo2:fo2 + 5])
    exp1 = b"\xe8" + rel32(VA_HOOK1_CALL, VA_SAVE_ACCLIST)
    exp2 = b"\xe8" + rel32(VA_HOOK2_CALL, VA_SET_EDITTEXT)
    if orig1 != exp1:
        print(f"ERROR: unexpected bytes at Hook1 {hex(VA_HOOK1_CALL)}: {orig1.hex()} != {exp1.hex()}")
        sys.exit(1)
    if orig2 != exp2:
        print(f"ERROR: unexpected bytes at Hook2 {hex(VA_HOOK2_CALL)}: {orig2.hex()} != {exp2.hex()}")
        sys.exit(1)

    # Create backup
    if not os.path.exists(BACKUP_EXE):
        shutil.copy2(CLIENT_EXE, BACKUP_EXE)
        print("Backed up to:", BACKUP_EXE)

    # Compute new section layout (aligned to 0x1000 VA / 0x200 file)
    last_s = sect_off + (nsect - 1) * 40
    last_vs, last_va, last_rs, last_rp = struct.unpack_from("<IIII", data, last_s + 8)
    new_rva = (last_va + last_vs + 0xFFF) & ~0xFFF
    new_rptr = (len(data) + 0x1FF) & ~0x1FF
    if new_rptr > len(data):
        data.extend(b"\x00" * (new_rptr - len(data)))

    new_va = imgbase + new_rva
    payload, va_hook1, va_hook2 = build_section_payload(new_va)

    # Append section header
    hdr_pos = sect_off + nsect * 40
    size_of_headers = struct.unpack_from("<I", data, pe + 24 + 60)[0]
    assert hdr_pos + 40 <= size_of_headers, "No space in PE header table!"

    sec_hdr = struct.pack(
        "<8sIIIIIIHHI",
        b".autopw\x00",
        0x1000,      # VirtualSize
        new_rva,     # VirtualAddress
        0x1000,      # SizeOfRawData
        new_rptr,    # PointerToRawData
        0, 0, 0, 0,
        0xE0000060,  # CODE | INITIALIZED_DATA | EXECUTE | READ | WRITE
    )
    data[hdr_pos:hdr_pos + 40] = sec_hdr
    struct.pack_into("<H", data, pe + 6, nsect + 1)
    struct.pack_into("<I", data, pe + 24 + 56, new_rva + 0x1000)  # SizeOfImage

    # Append section bytes
    data.extend(payload)

    # Patch Hook 1 & Hook 2 CALL targets
    data[fo1:fo1 + 5] = b"\xe8" + rel32(VA_HOOK1_CALL, va_hook1)
    data[fo2:fo2 + 5] = b"\xe8" + rel32(VA_HOOK2_CALL, va_hook2)

    with open(CLIENT_EXE, "wb") as f:
        f.write(data)

    print(f"SUCCESS: Patched {CLIENT_EXE}")
    print(f"  .autopw section: VA={hex(new_va)}, RVA={hex(new_rva)}, RawPtr={hex(new_rptr)}, Size=0x1000")
    print(f"  Hook1 (SavePass @ {hex(VA_HOOK1_CALL)}) -> {hex(va_hook1)}")
    print(f"  Hook2 (FillPass @ {hex(VA_HOOK2_CALL)}) -> {hex(va_hook2)}")
    print(f"  Password store  : client\\user\\AccountPass.ini ([Pass] username=password)")


if __name__ == "__main__":
    main()
