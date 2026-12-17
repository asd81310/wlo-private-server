// Exports the complete aLogin.exe C->S AC 23 (0x17) SEND matrix:
//   1. All non-default SEND AC 23 jump-table entries (0x006bc0aa, sub 0..185) + pseudo-disasm
//   2. All xrefs to FUN_006b6200 (central packet sender) filtered for AC 23 (EDX/DL == 0x17)
//      with decoded subcode (ECX/CL), callsite VA, containing function
//   3. Decompilation of FUN_007cbef8 item-use helpers & all AC 23 caller functions
//
// Outputs structured JSON + raw decomp text for Python matrix builder.
//@category WLO

import java.io.PrintWriter;
import java.nio.charset.StandardCharsets;
import java.nio.file.Files;
import java.nio.file.Path;
import java.nio.file.Paths;
import java.util.ArrayList;
import java.util.Collections;
import java.util.LinkedHashMap;
import java.util.LinkedHashSet;
import java.util.List;
import java.util.Map;
import java.util.Set;
import java.util.TreeMap;

import ghidra.app.decompiler.DecompInterface;
import ghidra.app.decompiler.DecompileResults;
import ghidra.app.script.GhidraScript;
import ghidra.app.util.PseudoDisassembler;
import ghidra.app.util.PseudoInstruction;
import ghidra.program.model.address.Address;
import ghidra.program.model.lang.OperandType;
import ghidra.program.model.lang.Register;
import ghidra.program.model.listing.Function;
import ghidra.program.model.listing.Instruction;
import ghidra.program.model.mem.Memory;
import ghidra.program.model.scalar.Scalar;
import ghidra.program.model.symbol.Reference;
import ghidra.program.model.symbol.ReferenceIterator;

public class ExportAc23Matrix extends GhidraScript {

    private static final long SEND_FN      = 0x006b6200L;
    private static final long AC23_SEND_JT = 0x006bc0aaL;
    private static final long SEND_DEFAULT = 0x006d15cdL;
    private static final int  AC23_MAX_SUB = 186;

    // Known item-use dispatchers & helper classifiers called from FUN_007cbef8 / equip UI
    private static final long[] EXTRA_ITEM_FUNCS = new long[] {
        0x007cbef8L,
        0x00746836L,
        0x007e90d8L, 0x007e9390L, 0x007e948cL, 0x007e9778L, 0x007e9dc8L,
        0x007e5be0L, 0x007e88d4L, 0x007e7eecL, 0x007e9abcL,
        0x0052fed4L, 0x00530aa4L, 0x005a5360L, 0x005a9590L,
        0x005e6d9cL, 0x005eabdcL, 0x005ed1a0L, 0x005f7b60L,
        0x00601c7cL, 0x006025e8L, 0x00835d80L, 0x00571e9cL
    };

    private DecompInterface decomp;

    private static String jsonEsc(String s) {
        if (s == null) return "";
        StringBuilder sb = new StringBuilder(s.length() + 16);
        for (int i = 0; i < s.length(); i++) {
            char c = s.charAt(i);
            switch (c) {
                case '\\': sb.append("\\\\"); break;
                case '"':  sb.append("\\\""); break;
                case '\r': sb.append("\\r"); break;
                case '\n': sb.append("\\n"); break;
                case '\t': sb.append("\\t"); break;
                default:
                    if (c < 0x20) sb.append(String.format("\\u%04x", (int) c));
                    else sb.append(c);
            }
        }
        return sb.toString();
    }

    private static String hex(long v) {
        return String.format("0x%08x", v);
    }

    /** Walk backward up to 24 instructions to recover constant EDX/DL (ac) and ECX/CL (sub). */
    private int[] recoverAcSub(Instruction callIns) {
        int ac = -1;
        int sub = -1;
        Instruction cur = callIns.getPrevious();
        for (int step = 0; step < 28 && cur != null; step++, cur = cur.getPrevious()) {
            String mn = cur.getMnemonicString().toUpperCase();
            if (mn.equals("CALL") || mn.equals("RET") || mn.equals("JMP")) break;
            if (cur.getNumOperands() >= 2 && (mn.equals("MOV") || mn.equals("XOR"))) {
                Object[] op0 = cur.getOpObjects(0);
                Object[] op1 = cur.getOpObjects(1);
                if (op0.length == 1 && op0[0] instanceof Register) {
                    String r0 = ((Register) op0[0]).getName().toUpperCase();
                    int val = -1;
                    if (mn.equals("XOR") && op1.length == 1 && op1[0] instanceof Register &&
                        ((Register) op1[0]).getName().equalsIgnoreCase(r0)) {
                        val = 0;
                    } else if (mn.equals("MOV") && op1.length == 1 && op1[0] instanceof Scalar) {
                        val = (int) (((Scalar) op1[0]).getUnsignedValue() & 0xFFL);
                    }
                    if (val >= 0) {
                        if (ac < 0 && (r0.equals("DL") || r0.equals("EDX") || r0.equals("DX"))) {
                            ac = val;
                        } else if (sub < 0 && (r0.equals("CL") || r0.equals("ECX") || r0.equals("CX"))) {
                            sub = val;
                        }
                    }
                }
            }
            if (ac >= 0 && sub >= 0) break;
        }
        return new int[] { ac, sub };
    }

    private Function ensureFunc(Address a) {
        Function f = getFunctionAt(a);
        if (f != null) return f;
        f = getFunctionContaining(a);
        if (f != null) return f;
        try {
            disassemble(a);
            return createFunction(a, "RE_" + a.toString());
        } catch (Exception e) {
            return null;
        }
    }

    private String decompileFunc(Function f) {
        if (f == null) return "";
        try {
            DecompileResults res = decomp.decompileFunction(f, 45, monitor);
            if (res != null && res.decompileCompleted() && res.getDecompiledFunction() != null) {
                return res.getDecompiledFunction().getC();
            }
        } catch (Exception ignored) { }
        return "";
    }

    @Override
    public void run() throws Exception {
        String[] args = getScriptArgs();
        Path outJson = Paths.get(args.length > 0 ? args[0] : "ghidra_out/re/ac23_raw_extract.json");
        Files.createDirectories(outJson.toAbsolutePath().getParent());

        decomp = new DecompInterface();
        if (!decomp.openProgram(currentProgram)) {
            throw new RuntimeException("DecompInterface.openProgram failed");
        }

        Memory mem = currentProgram.getMemory();
        PseudoDisassembler pdis = new PseudoDisassembler(currentProgram);

        // 1. Read all 186 SEND AC 23 jump table entries + sorted boundaries
        Map<Integer, Long> jtTargets = new TreeMap<>();
        Set<Long> uniqueTargets = new LinkedHashSet<>();
        for (int sub = 0; sub < AC23_MAX_SUB; sub++) {
            long target = Integer.toUnsignedLong(mem.getInt(toAddr(AC23_SEND_JT + sub * 4L)));
            if (target != SEND_DEFAULT && target != 0) {
                jtTargets.put(sub, target);
                uniqueTargets.add(target);
            }
        }
        List<Long> sortedTargets = new ArrayList<>(uniqueTargets);
        Collections.sort(sortedTargets);

        // Pseudo-disassemble each active SEND AC 23 case to extract wire format clues
        Map<Integer, List<String>> jtAsm = new TreeMap<>();
        for (Map.Entry<Integer, Long> e : jtTargets.entrySet()) {
            int sub = e.getKey();
            long start = e.getValue();
            long endBound = start + 0x180;
            for (long t : sortedTargets) {
                if (t > start) { endBound = Math.min(endBound, t); break; }
            }
            List<String> lines = new ArrayList<>();
            Address cur = toAddr(start);
            for (int i = 0; i < 65 && cur != null && cur.getOffset() < endBound; i++) {
                try {
                    PseudoInstruction pi = pdis.disassemble(cur);
                    if (pi == null) break;
                    String s = pi.toString();
                    lines.add(String.format("%s: %s", cur.toString(), s));
                    if (s.startsWith("JMP 0x006d15cd") || s.startsWith("RET")) break;
                    cur = cur.add(pi.getLength());
                } catch (Exception ex) {
                    break;
                }
            }
            jtAsm.put(sub, lines);
        }

        // 2. Scan ALL xrefs to FUN_006b6200 across the entire binary
        Address sendAddr = toAddr(SEND_FN);
        ReferenceIterator refs = currentProgram.getReferenceManager().getReferencesTo(sendAddr);
        Map<Integer, List<Map<String, String>>> ac23CallersBySub = new TreeMap<>();
        List<Map<String, String>> unresolvedCallers = new ArrayList<>();
        Set<Long> funcsToDecompile = new LinkedHashSet<>();

        for (long fva : EXTRA_ITEM_FUNCS) funcsToDecompile.add(fva);

        int totalSendXrefs = 0;
        int totalAc23Xrefs = 0;
        while (refs.hasNext() && !monitor.isCancelled()) {
            Reference ref = refs.next();
            totalSendXrefs++;
            Address from = ref.getFromAddress();
            Instruction ins = getInstructionAt(from);
            if (ins == null) continue;
            int[] acSub = recoverAcSub(ins);
            int ac = acSub[0];
            int sub = acSub[1];
            Function fn = getFunctionContaining(from);
            String fnName = (fn != null) ? fn.getName() : "(no_func)";
            long fnEntry = (fn != null) ? fn.getEntryPoint().getOffset() : from.getOffset();

            if (ac == 23) {
                totalAc23Xrefs++;
                Map<String, String> rec = new LinkedHashMap<>();
                rec.put("callsite", hex(from.getOffset()));
                rec.put("func_name", fnName);
                rec.put("func_va", hex(fnEntry));
                rec.put("sub", Integer.toString(sub));
                List<Map<String, String>> list = ac23CallersBySub.get(sub);
                if (list == null) {
                    list = new ArrayList<>();
                    ac23CallersBySub.put(sub, list);
                }
                list.add(rec);
                if (fn != null) {
                    funcsToDecompile.add(fn.getEntryPoint().getOffset());
                }
            } else if (ac < 0) {
                // Unknown AC at compile time (maybe register/var) - track if inside item range
                Map<String, String> rec = new LinkedHashMap<>();
                rec.put("callsite", hex(from.getOffset()));
                rec.put("func_name", fnName);
                rec.put("func_va", hex(fnEntry));
                rec.put("sub", Integer.toString(sub));
                unresolvedCallers.add(rec);
            }
        }

        // Also scan all direct callers of key item UI functions & FUN_007cbef8 to capture bag/equip dispatch roots
        for (long targetVa : new long[] { 0x007cbef8L, 0x00751ab4L, 0x007e9abcL, 0x007e88d4L, 0x007e7eecL }) {
            ReferenceIterator r2 = currentProgram.getReferenceManager().getReferencesTo(toAddr(targetVa));
            while (r2.hasNext()) {
                Reference ref = r2.next();
                Function fn = getFunctionContaining(ref.getFromAddress());
                if (fn != null) funcsToDecompile.add(fn.getEntryPoint().getOffset());
            }
        }

        // Also collect ALL ItemDat classifier callees (0x007e4000..0x007eb000) referenced from FUN_00751ab4 and FUN_007cbef8
        for (long rootVa : new long[] { 0x00751ab4L, 0x007cbef8L }) {
            Function rootFn = ensureFunc(toAddr(rootVa));
            if (rootFn != null) {
                ghidra.program.model.listing.InstructionIterator ii =
                    currentProgram.getListing().getInstructions(rootFn.getBody(), true);
                while (ii.hasNext()) {
                    Instruction ci = ii.next();
                    Reference[] rarr = ci.getReferencesFrom();
                    for (Reference rr : rarr) {
                        if (rr.getReferenceType().isCall()) {
                            long dst = rr.getToAddress().getOffset();
                            if ((dst >= 0x007e4000L && dst <= 0x007eb000L) ||
                                (dst >= 0x00520000L && dst <= 0x00610000L)) {
                                funcsToDecompile.add(dst);
                            }
                        }
                    }
                }
            }
        }

        // 3. Decompile all collected functions (limit size < 16000 bytes to avoid timeouts)
        Map<String, Map<String, String>> decompiledFuncs = new LinkedHashMap<>();
        for (long fva : funcsToDecompile) {
            if (monitor.isCancelled()) break;
            Function fn = ensureFunc(toAddr(fva));
            if (fn == null) continue;
            long entry = fn.getEntryPoint().getOffset();
            String key = hex(entry);
            if (decompiledFuncs.containsKey(key)) continue;
            if (fn.getBody().getNumAddresses() > 20000) continue;
            String c = decompileFunc(fn);
            Map<String, String> info = new LinkedHashMap<>();
            info.put("name", fn.getName());
            info.put("va", key);
            info.put("size", Long.toString(fn.getBody().getNumAddresses()));
            info.put("c", c);
            decompiledFuncs.put(key, info);
        }

        // 4. Write JSON output
        try (PrintWriter pw = new PrintWriter(Files.newBufferedWriter(outJson, StandardCharsets.UTF_8))) {
            pw.println("{");
            pw.println("  \"total_send_xrefs\": " + totalSendXrefs + ",");
            pw.println("  \"total_ac23_xrefs\": " + totalAc23Xrefs + ",");

            // jt_entries
            pw.println("  \"jt_entries\": {");
            int idx = 0;
            for (Map.Entry<Integer, Long> e : jtTargets.entrySet()) {
                int sub = e.getKey();
                List<String> asm = jtAsm.get(sub);
                pw.print("    \"" + sub + "\": {\"va\": \"" + hex(e.getValue()) + "\", \"asm\": [");
                for (int i = 0; i < asm.size(); i++) {
                    if (i > 0) pw.print(", ");
                    pw.print("\"" + jsonEsc(asm.get(i)) + "\"");
                }
                pw.print("]}");
                if (++idx < jtTargets.size()) pw.println(",");
                else pw.println();
            }
            pw.println("  },");

            // callers_by_sub
            pw.println("  \"callers_by_sub\": {");
            idx = 0;
            for (Map.Entry<Integer, List<Map<String, String>>> e : ac23CallersBySub.entrySet()) {
                pw.print("    \"" + e.getKey() + "\": [");
                List<Map<String, String>> list = e.getValue();
                for (int i = 0; i < list.size(); i++) {
                    Map<String, String> r = list.get(i);
                    if (i > 0) pw.print(", ");
                    pw.print("{\"callsite\": \"" + r.get("callsite") + "\", \"func_name\": \"" + jsonEsc(r.get("func_name")) + "\", \"func_va\": \"" + r.get("func_va") + "\"}");
                }
                pw.print("]");
                if (++idx < ac23CallersBySub.size()) pw.println(",");
                else pw.println();
            }
            pw.println("  },");

            // unresolved_count
            pw.println("  \"unresolved_send_xrefs\": " + unresolvedCallers.size() + ",");

            // decompiled_funcs
            pw.println("  \"decompiled_funcs\": {");
            idx = 0;
            for (Map.Entry<String, Map<String, String>> e : decompiledFuncs.entrySet()) {
                Map<String, String> info = e.getValue();
                pw.print("    \"" + e.getKey() + "\": {\"name\": \"" + jsonEsc(info.get("name")) + "\", \"size\": " + info.get("size") + ", \"c\": \"" + jsonEsc(info.get("c")) + "\"}");
                if (++idx < decompiledFuncs.size()) pw.println(",");
                else pw.println();
            }
            pw.println("  }");
            pw.println("}");
        } finally {
            decomp.dispose();
        }
        println("ExportAc23Matrix: done. sendXrefs=" + totalSendXrefs + " ac23Xrefs=" + totalAc23Xrefs +
                " jtSubs=" + jtTargets.size() + " funcsDecompiled=" + decompiledFuncs.size() + " -> " + outJson);
    }
}
