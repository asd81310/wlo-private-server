---
trigger: model_decision
description: Debugging procedure and scenario-to-tool matrix for WLO server/client bugs, packet/opcode mismatches, aLogin.exe reverse engineering, memory struct inspection, and eve.Emg/.dat binary analysis.
---

# WLO Debugging Playbook & Tool Selection

## 1. Standard Debugging Order (Narrow Scope First)
Follow this order to avoid aimless searching:
1. **Locate via Index**: Check `docs/02_opcode-index.md`, `docs/03_module-map.md`, and `docs/04_client-structs-and-eve.md` to jump straight to the relevant handler, client VA, or `eve.Emg` record.
2. **Verify Runtime Evidence**: Inspect the targeted log in `D:\Game\WLO\server\Logs\` before hypothesizing:
   - `_ac_dispatch.log` — All incoming client Action Codes
   - `_unhandled.log` / `_packet_firstseen.log` — Unhandled AC/subcodes and first-seen raw hex (`PacketTrace`); enable per-player C→S + S→C hex trace via `D:\Game\WLO\server\trace.cfg` → `_packet_trace.log`
   - `_ac20_debug.log` — NPC clicks, cooldown skips, warps, `Teleport`
   - `_quest_debug.log` — Quest branches, flags, `GiveItem`, `PropState`, `AutoPropBreak`, `dp == 4` battle callbacks
   - `_battle_debug.log` — Battle start, skills, combo, drops, level-up, battle end
   - `_pet_debug.log` — Pet join/deploy/capture and `charpets` persistence
   - `_ac23_debug.log` / `_ac32_debug.log` / `_ac09_debug.log` — Inventory/craft, emotes, character create/delete
   - `_writeplayer_debug.log` / `_loadfinal_debug.log` — Character load/save
3. **Trace Server Handler & Data**: Read the single target handler in `server_src/` and check the corresponding `eve.Emg` / `.dat` record.
4. **Escalate to Client RE Only When Needed**: Only invoke Ghidra, Frida, or x32dbg when the root cause involves client-side parsing, rendering, state flags, or an undocumented opcode.

## 2. Stop-and-Confirm Rule (Avoid Rabbit-Hole Reproduction)
- If logs and initial code/tool investigation (e.g., server logs, DB queries, Ghidra) cannot reproduce or pinpoint the bug scenario after a couple of focused passes, **stop digging deeper** instead of endlessly chasing speculative code paths or trying to force a reproduction.
- Step back and ask the user to re-test and confirm the exact reproduction steps / real scenario, or capture fresh matching server logs / screenshots first (the issue may be low-frequency, intermittent, or specific to a rare sequence). Only resume deep investigation once reproducible evidence or clear logs are available.

## 3. Scenario-to-Tool Matrix
`aLogin.exe` is a **32-bit (x86)** executable — always use the 32-bit tool variants.

| Scenario | Primary Tool | Path / Command |
| :--- | :--- | :--- |
| Server handler / quest / battle logic bug | Server Logs + Index Docs | `D:\Game\WLO\server\Logs\` (`_unhandled.log`, `_packet_trace.log`) + `docs/02_opcode-index.md` |
| Static `.dat` / `eve.Emg` lookup (item, npc, mark, recipe, map) | `wlo_inspect.py` | `python D:\Game\WLO\tools\wlo_inspect.py <item\|npc\|mark\|recipe\|eve> ...` |
| Packet wire bytes, live send/recv trace, XOR verification | Frida / Wireshark | `D:\Game\WLO\tools\frida_trace.py` / `C:\Program Files\Wireshark\Wireshark.exe` |
| Client opcode handler, static decompilation, `aLogin.exe` logic | `re.ps1` (Ghidra 12.2) | `powershell -ExecutionPolicy Bypass -File D:\Game\WLO\tools\re.ps1 ac <N>` (or `decompile` / `pseudo` / `xref`) |
| Live breakpoints, UI click flow, register/branch verification | x32dbg | `D:\Tools\x64dbg\release\x32\x32dbg.exe` |
| Live memory struct layout & field offset discovery | ReClass.NET (x86) | `D:\Tools\ReClass.NET\x86\ReClass.NET.exe` |
| Binary `.dat` / `eve.Emg` / raw packet structure inspection | ImHex | `C:\Program Files\ImHex\imhex-gui.exe` |
| Unknown external `.exe` / `.dll` packer or compiler check | Detect It Easy | `D:\Tools\DIE\die.exe` |

## 4. Verification & Pitfall Checks
- **Packet Byte Verification**: Prefer deterministic unit/regression tests (`CreateTestPlayer` with `is_sending = true`, dequeuing `Client3.m_OutgoingPackets` via reflection) over manual in-game clicking alone.
- **State Sync Consistency**: For map/prop/NPC/quest issues, verify both initial map-entry sync (`GenericMap.SendMapInfo`) and live interaction updates (e.g., `AC 22, 1` prop state sync, `w0`/`w1` condition checks).
- **Document Findings**: Record any newly discovered opcode, VA, struct offset, or `eve.Emg` quirk in `docs/02_opcode-index.md` or `docs/04_client-structs-and-eve.md` before finishing.
