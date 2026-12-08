---
trigger: always_on
description: Core WLO workspace workflow, docs-first lookup, C# 5 build constraints, regression testing, and git hygiene.
---

# WLO Core Development Workflow

## 1. Docs-First Lookup (Before Broad Search)
Before searching broadly across `server_src/` or running Ghidra / reverse-engineering tools, consult the project index docs first:
- `docs/01_architecture-map.md` — Directory layout, GameLoop, packet dispatcher, DB layer
- `docs/02_opcode-index.md` — Action Code (`AC`) routing table (direction, client VA, server handler)
- `docs/03_module-map.md` — Domain module file map (login, map/NPC, quest, battle, pet, craft, party/trade)
- `docs/04_client-structs-and-eve.md` — `aLogin.exe` key VAs, struct offsets, `eve.Emg` format
- `docs/05_dev-and-test-playbook.md` — Build, MariaDB startup, regression suites, logs, and local tools

## 2. Build & Language Constraints
- **Strict C# 5 (`/langversion:5`)**: Never use C# 6+ syntax (`?.`, `$"..."`, expression-bodied members, `nameof`, pattern matching, etc.) in `server_src/`.
- **Stop Server Before Build**: Ensure `Wonderland Private Server.exe` is stopped before deploying to avoid file locks.
- **Build & Deploy Command**:
  ```powershell
  powershell -ExecutionPolicy Bypass -File D:\Game\WLO\server_src\build.ps1 -Deploy
  ```

## 3. Regression Testing & DLL Hygiene
- Start MariaDB (`3306`) as a background daemon before running DB-backed tests.
- **Never copy server DLLs** (`wlo.pserver.core.dll`, `PhoenixData.dll`, `Wonderland Private Server.exe`, `RCLibrary.dll`, `MySql.Data.dll`) into test `scratch\` directories. Always resolve them from `D:\Game\WLO\server\` via `AppDomain.CurrentDomain.AssemblyResolve` (with a `[ThreadStatic]` re-entrancy guard), and ensure standalone test executables have a matching `.exe.config` redirecting `MySql.Data` to `8.0.33.0`.
- After modifying `server_src/`, verify with the 6 regression suites (`TestPhase3B`, `TestPhase3C`, `TestPhase3D`, `TestPhase3E`, `TestPhase3F`, `TestPhase4`) and add a new regression test for any newly fixed bug.

## 4. Living Documentation & Git Hygiene
- Whenever a new opcode, packet format, client VA/struct offset, or `eve.Emg` rule is verified, update `docs/02_opcode-index.md` and/or `docs/04_client-structs-and-eve.md`.
- Never commit runtime logs, MariaDB data, temporary scratch files, or unrelated untracked files (e.g., `TEST_CHECKLIST.md`). Always check `git diff --cached --name-only` before committing.
