// Exports ALL FUN_006b6200 (client C->S packet sender) callsites across aLogin.exe
// grouped by (AC, Sub), plus full SEND-handler jump-table / case disassembly for
// target UI ACs (default: 15, 57, 62, 65, 71).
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
import java.util.TreeSet;
import java.util.regex.Matcher;
import java.util.regex.Pattern;

import ghidra.app.script.GhidraScript;
import ghidra.app.util.PseudoDisassembler;
import ghidra.app.util.PseudoInstruction;
import ghidra.program.model.address.Address;
import ghidra.program.model.lang.Register;
import ghidra.program.model.listing.Function;
import ghidra.program.model.listing.Instruction;
import ghidra.program.model.mem.Memory;
import ghidra.program.model.mem.MemoryBlock;
import ghidra.program.model.scalar.Scalar;
import ghidra.program.model.symbol.Reference;
import ghidra.program.model.symbol.ReferenceIterator;

public class ExportUiSendAudit extends GhidraScript {

    private static final long SEND_FN      = 0x006b6200L;
    private static final long SEND_IDX     = 0x006b6261L;
    private static final long SEND_JT      = 0x006b6329L;
    private static final long SEND_DEFAULT = 0x006d15cdL;

    private static final int[] TARGET_ACS  = new int[] { 15, 57, 62, 65, 71 };

    private static final Pattern JT_JMP_PAT = Pattern.compile(
            "JMP\\s+dword\\s+ptr\\s+\\[(?:[A-Za-z]+\\*(?:0x)?4\\s*\\+\\s*0x([0-9a-fA-F]+)|0x([0-9a-fA-F]+)\\s*\\+\\s*[A-Za-z]+\\*(?:0x)?4)\\]");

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

    private long tableTarget(long idxBase, long jtBase, int ac) throws Exception {
        Memory mem = currentProgram.getMemory();
        int idx = mem.getByte(toAddr(idxBase + ac)) & 0xFF;
        return Integer.toUnsignedLong(mem.getInt(toAddr(jtBase + idx * 4L)));
    }

    private boolean isExecutableAddr(long val) {
        if (val < 0x00401000L || val > 0x00900000L) return false;
        MemoryBlock blk = currentProgram.getMemory().getBlock(toAddr(val));
        return blk != null && blk.isExecute();
    }

    /** Walk backward up to 28 instructions to recover constant EDX/DL (ac) and ECX/CL (sub). */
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

    @Override
    public void run() throws Exception {
        String[] args = getScriptArgs();
        Path outJson = Paths.get(args.length > 0 ? args[0] : "ghidra_out/re/ui_send_audit.json");
        Files.createDirectories(outJson.toAbsolutePath().getParent());

        Memory mem = currentProgram.getMemory();
        PseudoDisassembler pdis = new PseudoDisassembler(currentProgram);

        // 1. Scan ALL FUN_006b6200 xrefs across entire aLogin.exe
        Map<Integer, Map<Integer, List<Map<String, String>>>> allCallers = new TreeMap<>();
        int totalXrefs = 0;
        int unresolvedAc = 0;

        ReferenceIterator refs = currentProgram.getReferenceManager().getReferencesTo(toAddr(SEND_FN));
        while (refs.hasNext() && !monitor.isCancelled()) {
            Reference ref = refs.next();
            totalXrefs++;
            Address from = ref.getFromAddress();
            Instruction ins = getInstructionAt(from);
            if (ins == null) continue;
            int[] acSub = recoverAcSub(ins);
            int ac = acSub[0];
            int sub = acSub[1];
            if (ac < 0) unresolvedAc++;

            Function fn = getFunctionContaining(from);
            String fnName = (fn != null) ? fn.getName() : "(no_func)";
            long fnEntry = (fn != null) ? fn.getEntryPoint().getOffset() : from.getOffset();

            Map<Integer, List<Map<String, String>>> bySub = allCallers.get(ac);
            if (bySub == null) {
                bySub = new TreeMap<>();
                allCallers.put(ac, bySub);
            }
            List<Map<String, String>> list = bySub.get(sub);
            if (list == null) {
                list = new ArrayList<>();
                bySub.put(sub, list);
            }
            Map<String, String> rec = new LinkedHashMap<>();
            rec.put("callsite", hex(from.getOffset()));
            rec.put("func_name", fnName);
            rec.put("func_va", hex(fnEntry));
            list.add(rec);
        }

        // 2. Compute sorted outer SEND branch targets so we know ceilings for each AC branch
        TreeSet<Long> outerTargets = new TreeSet<>();
        for (int ac = 0; ac <= 0xC7; ac++) {
            long t = tableTarget(SEND_IDX, SEND_JT, ac);
            if (t != SEND_DEFAULT) outerTargets.add(t);
        }
        outerTargets.add(SEND_DEFAULT);

        // 3. For each target AC, pseudo-disassemble its SEND dispatcher and dump any sub jump-table
        Map<Integer, Map<String, Object>> sendBranches = new TreeMap<>();
        for (int ac : TARGET_ACS) {
            long entry = tableTarget(SEND_IDX, SEND_JT, ac);
            Long ceilObj = outerTargets.higher(entry);
            long ceiling = (ceilObj != null) ? ceilObj : (entry + 0x2000);

            Map<String, Object> info = new LinkedHashMap<>();
            info.put("entry", hex(entry));
            info.put("ceiling", hex(ceiling));

            List<String> headAsm = new ArrayList<>();
            List<Long> jtAddrs = new ArrayList<>();
            Map<Integer, Long> jtSubs = new TreeMap<>();
            Map<Integer, List<String>> subAsm = new TreeMap<>();

            if (entry != SEND_DEFAULT) {
                Address cur = toAddr(entry);
                // Scan header up to 180 instructions (or ceiling) to find sub-dispatch CMP/JT
                for (int i = 0; i < 180 && cur != null && cur.getOffset() < ceiling; i++) {
                    PseudoInstruction pi = null;
                    try { pi = pdis.disassemble(cur); } catch (Exception ex) { break; }
                    if (pi == null) break;
                    String s = pi.toString();
                    headAsm.add(String.format("%s: %s", cur.toString(), s));
                    Matcher jm = JT_JMP_PAT.matcher(s);
                    if (jm.find()) {
                        String hx = jm.group(1) != null ? jm.group(1) : jm.group(2);
                        jtAddrs.add(Long.parseUnsignedLong(hx, 16));
                    }
                    cur = cur.add(pi.getLength());
                }

                // If a jump table was found, read consecutive executable targets (max 256)
                // Also detect byte-index table if preceded by MOVZX reg, byte ptr [reg + IDX_BASE]
                if (!jtAddrs.isEmpty()) {
                    long jtBase = jtAddrs.get(0);
                    info.put("jt_base", hex(jtBase));
                    // Check if header has a byte index table (MOVZX ..., byte ptr [reg + 0x...])
                    long idxBase = -1;
                    int maxSub = 0;
                    Pattern idxPat = Pattern.compile("byte ptr \\[.*?\\+\\s*0x([0-9a-fA-F]{6,8})\\]");
                    Pattern cmpPat = Pattern.compile("CMP\\s+(?:ECX|CL|EAX|AL|EBX|BL|EDX|DL),0x([0-9a-fA-F]+)");
                    for (String line : headAsm) {
                        Matcher cm = cmpPat.matcher(line);
                        if (cm.find() && maxSub == 0) {
                            int v = Integer.parseInt(cm.group(1), 16);
                            if (v > 0 && v < 256) maxSub = v + 1;
                        }
                        Matcher im = idxPat.matcher(line);
                        if (im.find() && idxBase < 0) {
                            long cand = Long.parseUnsignedLong(im.group(1), 16);
                            if (cand >= 0x006b0000L && cand <= 0x006e0000L && mem.contains(toAddr(cand))) {
                                idxBase = cand;
                            }
                        }
                    }
                    if (idxBase > 0 && maxSub > 0 && mem.contains(toAddr(idxBase + maxSub))) {
                        info.put("idx_base", hex(idxBase));
                        info.put("max_sub", maxSub);
                        for (int sub = 0; sub < maxSub; sub++) {
                            int ix = mem.getByte(toAddr(idxBase + sub)) & 0xFF;
                            if (!mem.contains(toAddr(jtBase + ix * 4L))) continue;
                            long tgt = Integer.toUnsignedLong(mem.getInt(toAddr(jtBase + ix * 4L)));
                            if (tgt != SEND_DEFAULT && isExecutableAddr(tgt)) {
                                jtSubs.put(sub, tgt);
                            }
                        }
                    } else if (mem.contains(toAddr(jtBase))) {
                        int limit = (maxSub > 0) ? maxSub : 128;
                        for (int sub = 0; sub < limit; sub++) {
                            if (!mem.contains(toAddr(jtBase + sub * 4L))) break;
                            long tgt = Integer.toUnsignedLong(mem.getInt(toAddr(jtBase + sub * 4L)));
                            if (!isExecutableAddr(tgt)) break;
                            if (tgt != SEND_DEFAULT) {
                                jtSubs.put(sub, tgt);
                            }
                        }
                    }

                    // Pseudo-disasm each active sub target
                    TreeSet<Long> uniq = new TreeSet<>(jtSubs.values());
                    uniq.add(ceiling);
                    for (Map.Entry<Integer, Long> se : jtSubs.entrySet()) {
                        int sub = se.getKey();
                        long st = se.getValue();
                        Long hi = uniq.higher(st);
                        long endB = (hi != null) ? Math.min(hi, st + 0x180) : (st + 0x180);
                        List<String> lines = new ArrayList<>();
                        Address sc = toAddr(st);
                        for (int k = 0; k < 55 && sc != null && sc.getOffset() < endB; k++) {
                            PseudoInstruction pi = null;
                            try { pi = pdis.disassemble(sc); } catch (Exception ex) { break; }
                            if (pi == null) break;
                            String ss = pi.toString();
                            lines.add(String.format("%s: %s", sc.toString(), ss));
                            if (ss.startsWith("JMP 0x006d15cd") || ss.startsWith("RET")) break;
                            sc = sc.add(pi.getLength());
                        }
                        subAsm.put(sub, lines);
                    }
                }
            }
            info.put("head_asm", headAsm);
            info.put("jt_subs", jtSubs);
            info.put("sub_asm", subAsm);
            sendBranches.put(ac, info);
        }

        // 4. Write JSON
        try (PrintWriter pw = new PrintWriter(Files.newBufferedWriter(outJson, StandardCharsets.UTF_8))) {
            pw.println("{");
            pw.println("  \"total_send_xrefs\": " + totalXrefs + ",");
            pw.println("  \"unresolved_ac_xrefs\": " + unresolvedAc + ",");

            // all_callers
            pw.println("  \"all_callers\": {");
            int ai = 0;
            for (Map.Entry<Integer, Map<Integer, List<Map<String, String>>>> ae : allCallers.entrySet()) {
                pw.println("    \"" + ae.getKey() + "\": {");
                int si = 0;
                Map<Integer, List<Map<String, String>>> bySub = ae.getValue();
                for (Map.Entry<Integer, List<Map<String, String>>> se : bySub.entrySet()) {
                    pw.print("      \"" + se.getKey() + "\": [");
                    List<Map<String, String>> list = se.getValue();
                    for (int i = 0; i < list.size(); i++) {
                        Map<String, String> r = list.get(i);
                        if (i > 0) pw.print(", ");
                        pw.print("{\"callsite\": \"" + r.get("callsite") + "\", \"func_name\": \"" + jsonEsc(r.get("func_name")) + "\", \"func_va\": \"" + r.get("func_va") + "\"}");
                    }
                    pw.print("]");
                    if (++si < bySub.size()) pw.println(",");
                    else pw.println();
                }
                pw.print("    }");
                if (++ai < allCallers.size()) pw.println(",");
                else pw.println();
            }
            pw.println("  },");

            // target_send_branches
            pw.println("  \"target_send_branches\": {");
            ai = 0;
            for (Map.Entry<Integer, Map<String, Object>> be : sendBranches.entrySet()) {
                Map<String, Object> info = be.getValue();
                pw.println("    \"" + be.getKey() + "\": {");
                pw.println("      \"entry\": \"" + info.get("entry") + "\",");
                pw.println("      \"ceiling\": \"" + info.get("ceiling") + "\",");
                if (info.containsKey("jt_base")) {
                    pw.println("      \"jt_base\": \"" + info.get("jt_base") + "\",");
                }
                if (info.containsKey("idx_base")) {
                    pw.println("      \"idx_base\": \"" + info.get("idx_base") + "\",");
                    pw.println("      \"max_sub\": " + info.get("max_sub") + ",");
                }
                @SuppressWarnings("unchecked")
                List<String> headAsm = (List<String>) info.get("head_asm");
                pw.print("      \"head_asm\": [");
                for (int i = 0; i < headAsm.size(); i++) {
                    if (i > 0) pw.print(", ");
                    pw.print("\"" + jsonEsc(headAsm.get(i)) + "\"");
                }
                pw.println("],");
                @SuppressWarnings("unchecked")
                Map<Integer, Long> jtSubs = (Map<Integer, Long>) info.get("jt_subs");
                @SuppressWarnings("unchecked")
                Map<Integer, List<String>> subAsm = (Map<Integer, List<String>>) info.get("sub_asm");
                pw.println("      \"jt_subs\": {");
                int si = 0;
                for (Map.Entry<Integer, Long> se : jtSubs.entrySet()) {
                    List<String> lines = subAsm.get(se.getKey());
                    pw.print("        \"" + se.getKey() + "\": {\"va\": \"" + hex(se.getValue()) + "\", \"asm\": [");
                    for (int i = 0; i < lines.size(); i++) {
                        if (i > 0) pw.print(", ");
                        pw.print("\"" + jsonEsc(lines.get(i)) + "\"");
                    }
                    pw.print("]}");
                    if (++si < jtSubs.size()) pw.println(",");
                    else pw.println();
                }
                pw.println("      }");
                pw.print("    }");
                if (++ai < sendBranches.size()) pw.println(",");
                else pw.println();
            }
            pw.println("  }");
            pw.println("}");
        }
        println("ExportUiSendAudit: done. totalXrefs=" + totalXrefs + " unresolvedAc=" + unresolvedAc + " -> " + outJson);
    }
}
