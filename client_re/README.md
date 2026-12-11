# `client_re/` — Reverse-Engineered `aLogin.exe` Protocol Reference

Lightweight text-only representation of the WLO client (`aLogin.exe`) protocol handlers, exported via Ghidra (`tools/re.ps1` / `InspectWlo.java`) so agents and reviewers can inspect Client ↔ Server parity without needing the ~3 GB binary `client/` directory.

- `ac_table.txt` — Full client Action Code (`AC`) jump table (RECV at `0x006d1a75`, SEND at `0x006b6261`).
- `ac_handlers/AC##.txt` — Depth-0 Ghidra decompilation of RECV + SEND branches for 31 ACs matching `server_src/`.

For deeper callee functions (`FUN_00xxxxxx`), run `tools/re.ps1 decompile 0x...` locally against the Ghidra project. For verified offsets and struct layouts, see `docs/02_opcode-index.md` and `docs/04_client-structs-and-eve.md`.
