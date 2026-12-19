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
- **Test sources live in version-controlled `tests/`** (`tests/Phase3B..3F/`, `tests/Phase4/` split by domain: Party/Trade/Battle/Quest/World/Tent/Account, shared helpers in `tests/common/TestEnv.cs`). Never put regression tests in conversation `scratch\`.
- **One-command loop**: `powershell -ExecutionPolicy Bypass -File D:\Game\WLO\tools\dev.ps1` (stop server → build/deploy → ensure MariaDB → compile + run all suites → PASS/FAIL summary). Useful flags: `-SkipBuild`, `-BuildOnly`, `-Suite 3E,4`, `-TestFilter Tent` (Phase4 method-name substring).
- After modifying `server_src/`, verify with the 6 regression suites (`TestPhase3B`–`TestPhase3F`, `TestPhase4`) via `dev.ps1` and add a new regression test for any newly fixed bug. Phase4 tests are `public static void T##_<Domain>_<N>(Phase4Ctx c)` in `tests/Phase4/<Domain>Tests.cs`; each test gets fresh Players/DB rows from `Phase4Ctx.Reset()`, so never depend on state left by another test.

## 4. Living Documentation & Git Hygiene
- Whenever a new opcode, packet format, client VA/struct offset, or `eve.Emg` rule is verified, update `docs/02_opcode-index.md` and/or `docs/04_client-structs-and-eve.md`.
- Never commit runtime logs, MariaDB data, temporary scratch files, or unrelated untracked files (e.g., `TEST_CHECKLIST.md`). Always check `git diff --cached --name-only` before committing.

## 5. Debugging Escalation & Stop-and-Confirm
- If a bug cannot be reproduced or narrowed down from logs and initial tool/code checks after focused passes, **stop digging deeper** instead of endlessly chasing speculative scenarios. Ask the user to re-test and confirm the exact reproduction steps or capture matching logs first (see `.agents/rules/wlo-debug-and-tools.md`).

## 6. Post-Fix Escape Analysis & Blind-Spot Re-Scan
- **After fixing any new bug** (especially live-tested or user-reported bugs), always perform a brief **Escape Analysis** before closing out:
  1. **Why wasn't this bug caught by earlier audits / regression tests?** (e.g., data-table vs. hardcoded `switch` drift, player/pet formula asymmetry, packet send-order or hardcoded placeholder fields, multi-entry opcode divergence, missing client unlock packets, persistence/sync gaps).
  2. **Does this reveal an unchecked audit dimension or sibling blind spot?** Check if other modules could harbor the exact same class of bug.
  3. **Feed back into audit coverage**: Record the blind-spot pattern and, whenever a genuinely new unchecked dimension is exposed, proactively offer/produce a focused **Gemini Task re-scan Prompt** targeting that specific blind-spot class across the whole codebase.

## 7. Pre-Patch Architecture Check（修 bug 前先檢視架構，禁止無腦 patch）
- 修任何 bug、**動手 patch 之前**，除了第 6 節的全域盲區掃描外，必須先評估「當前功能的架構／資料模型是否本身不合理」：
  1. **是否為同類 bug 的第 N 次？**（例如寵物槽位緊縮／客戶端不同步、馬鞍強化、封包漏接線）若同一功能反覆出 bug，視為架構訊號，不可再疊一層 patch。
  2. **伺服器模型是否與客戶端（`aLogin.exe`）實際模型一致？**（槽位語意、封包是否覆寫或新增、狀態機生命週期）模型不一致時，優先調整模型，而非在各呼叫端補同步。
  3. **修補是否需要散落多處補同一段邏輯（如多個呼叫端都要補 Resync／Send）？** 若是，應收斂成單一入口／Helper，而不是逐點補。
  4. **是否能用測試／稽核腳本讓同類問題自動被抓到？**
- 評估結論須在回覆中**簡短說明**：(a) 小 patch 即可（並說明為何架構沒問題），或 (b) 建議重構（說明範圍與風險；中大型重構依 Gemini-Task-First 規則出 Prompt，緊急止血 patch 須明確標註為暫時性並同時提出重構方案）。
