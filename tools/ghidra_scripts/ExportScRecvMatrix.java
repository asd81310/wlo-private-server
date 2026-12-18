// Exports the complete aLogin.exe S->C RECV dispatch & wire-format truth table:
//   For every active AC (0..199) in RECV_IDX (0x006d1a75) / RECV_JT (0x006d1b3d):
//     - Outer RECV entry VA & ceiling
//     - Inner sub-code jump table (direct JT or byte-index + JT), or delegate function cases
//     - For every active (AC, sub):
//         * target VA
//         * decoded FUN_00504f14 field sequence (CL=0:1B, CL=2:2B, CL=3:4B, CL=5:8B)
//         * decoded FUN_0040432c(pkt, start1Based, len) fixed slice reads
//         * max direct [pkt + offset] read if inline
//         * computed min_payload_bytes (bytes AFTER AC byte, including sub byte)
//         * first non-runtime callee VA (if delegates to a helper function)
//
// Outputs JSON to client_re/sc_recv_matrix.json (or arg[0]).
//@category WLO

import java.io.PrintWriter;
import java.nio.charset.StandardCharsets;
import java.nio.file.Files;
import java.nio.file.Path;
import java.nio.file.Paths;
import java.util.ArrayList;
import java.util.LinkedHashMap;
import java.util.LinkedHashSet;
import java.util.List;
import java.util.Map;
import java.util.Set;
import java.util.TreeMap;
import java.util.TreeSet;
import java.util.regex.Matcher;
import java.util.regex.Pattern;

import ghidra.app.decompiler.DecompInterface;
import ghidra.app.decompiler.DecompileResults;
import ghidra.app.script.GhidraScript;
import ghidra.app.util.PseudoDisassembler;
import ghidra.app.util.PseudoInstruction;
import ghidra.program.model.address.Address;
import ghidra.program.model.listing.Function;
import ghidra.program.model.mem.Memory;
import ghidra.program.model.mem.MemoryBlock;

public class ExportScRecvMatrix extends GhidraScript {

    private static final long RECV_IDX     = 0x006d1a75L;
    private static final long RECV_JT      = 0x006d1b3dL;
    private static final long RECV_DEFAULT = 0x006e3362L;

    private static final Pattern JT_JMP_PAT = Pattern.compile(
            "JMP\\s+dword\\s+ptr\\s+\\[(?:[A-Za-z]+\\*(?:0x)?4\\s*\\+\\s*0x([0-9a-fA-F]+)|0x([0-9a-fA-F]+)\\s*\\+\\s*[A-Za-z]+\\*(?:0x)?4)\\]");
    private static final Pattern IDX_PAT = Pattern.compile("byte ptr \\[.*?\\+\\s*0x([0-9a-fA-F]{6,8})\\]");
    private static final Pattern CMP_PAT = Pattern.compile("CMP\\s+(?:EAX|AL|EBX|BL|ECX|CL|EDX|DL),0x([0-9a-fA-F]+)");
    private static final Pattern CALL_PAT = Pattern.compile("^CALL\\s+0x([0-9a-fA-F]+)$");
    private static final Pattern CASE_PAT = Pattern.compile("\\bcase\\s+(0x[0-9a-fA-F]+|\\d+)\\s*:");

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

    private boolean isExecutableAddr(long val) {
        if (val < 0x00401000L || val > 0x00900000L) return false;
        MemoryBlock blk = currentProgram.getMemory().getBlock(toAddr(val));
        return blk != null && blk.isExecute();
    }

    private boolean isRuntimeHelper(long va) {
        // Delphi string/memory helpers (0x00400000..0x00412000) & packet unpack helpers (0x00504800..0x00505100)
        return (va >= 0x00400000L && va < 0x00412000L) || (va >= 0x00504800L && va < 0x00505100L);
    }

    private long tableTarget(Memory mem, long idxBase, long jtBase, int ac) throws Exception {
        int idx = mem.getByte(toAddr(idxBase + ac)) & 0xFF;
        return Integer.toUnsignedLong(mem.getInt(toAddr(jtBase + idx * 4L)));
    }

    private Function ensureFunc(Address a) {
        Function f = getFunctionAt(a);
        if (f != null) return f;
        f = getFunctionContaining(a);
        if (f != null && f.getEntryPoint().equals(a)) return f;
        try {
            disassemble(a);
            return createFunction(a, "RE_" + a.toString());
        } catch (Exception e) {
            return getFunctionAt(a);
        }
    }

    /** Analyze inline pseudo-disassembly of a RECV sub-case to extract wire reads and delegate callee. */
    private Map<String, Object> analyzeSubCase(List<String> asm) {
        Map<String, Object> info = new LinkedHashMap<>();
        List<String> fields = new ArrayList<>(); // e.g., "b", "w", "d", "f8", "slice(2,4)"
        int minBytes = 1; // at least the sub byte itself (payload index 0)
        int sequential504f14Bytes = 1;
        boolean hasLoop = false;
        long firstCallee = 0;
        String lastCl = null;
        int lastEdxImm = -1;
        int lastEcxImm = -1;

        for (int i = 0; i < asm.size(); i++) {
            String line = asm.get(i);
            int colon = line.indexOf(": ");
            String ins = (colon >= 0) ? line.substring(colon + 2).trim() : line.trim();

            if (ins.startsWith("XOR ECX,ECX") || ins.startsWith("XOR CL,CL")) {
                lastCl = "0";
                lastEcxImm = 0;
            } else if (ins.startsWith("MOV CL,0x")) {
                lastCl = ins.substring(9).trim();
                try { lastEcxImm = Integer.parseInt(lastCl, 16); } catch (Exception ignored) {}
            } else if (ins.startsWith("MOV ECX,0x")) {
                try { lastEcxImm = Integer.parseInt(ins.substring(10).trim(), 16); } catch (Exception ignored) {}
            } else if (ins.startsWith("MOV EDX,0x")) {
                try { lastEdxImm = Integer.parseInt(ins.substring(10).trim(), 16); } catch (Exception ignored) {}
            } else if (ins.startsWith("JNZ ") || ins.startsWith("JL ") || ins.startsWith("JB ")) {
                // Backward branch indicates loop (variable length packet)
                String tgtHex = ins.substring(ins.indexOf("0x") + 2).trim();
                try {
                    long tgt = Long.parseUnsignedLong(tgtHex, 16);
                    long cur = Long.parseUnsignedLong(line.substring(0, colon).trim(), 16);
                    if (tgt < cur) hasLoop = true;
                } catch (Exception ignored) {}
            }

            Matcher cm = CALL_PAT.matcher(ins);
            if (cm.find()) {
                long dst = Long.parseUnsignedLong(cm.group(1), 16);
                if (dst == 0x00504f14L) {
                    // FUN_00504f14(this, pkt, CL=type): 0=1B, 2=2B, 3=4B, 5=8B
                    int sz = 1;
                    String tag = "u8";
                    if ("2".equals(lastCl)) { sz = 2; tag = "u16"; }
                    else if ("3".equals(lastCl)) { sz = 4; tag = "u32"; }
                    else if ("5".equals(lastCl)) { sz = 8; tag = "f64"; }
                    else if ("1".equals(lastCl)) { sz = 1; tag = "s8"; }
                    else if ("4".equals(lastCl)) { sz = 4; tag = "s32"; }
                    fields.add(tag);
                    sequential504f14Bytes += sz;
                    if (sequential504f14Bytes > minBytes) minBytes = sequential504f14Bytes;
                } else if (dst == 0x0040432cL) {
                    // Delphi Copy(pkt, 1-based start = EDX, len = ECX)
                    if (lastEdxImm >= 1 && lastEdxImm <= 256 && lastEcxImm >= 1 && lastEcxImm <= 256) {
                        fields.add("copy(" + lastEdxImm + "," + lastEcxImm + ")");
                        int endByte = (lastEdxImm - 1) + lastEcxImm;
                        if (endByte > minBytes) minBytes = endByte;
                    }
                    lastEdxImm = -1;
                    lastEcxImm = -1;
                } else if (!isRuntimeHelper(dst) && firstCallee == 0) {
                    firstCallee = dst;
                }
            }
        }

        info.put("min_bytes", minBytes); // bytes in payload starting at sub (so wire total = 4(hdr) + 1(AC) + min_bytes)
        info.put("fields", fields);
        info.put("has_loop", hasLoop);
        if (firstCallee != 0) info.put("callee", hex(firstCallee));
        info.put("insn_count", asm.size());
        return info;
    }

    /** Also inspect a direct callee function (short decompile) for [param_2 + N] byte reads or Copy/504f14 calls. */
    private void enrichFromCallee(DecompInterface decomp, long calleeVa, Map<String, Object> info) {
        Function fn = ensureFunc(toAddr(calleeVa));
        if (fn == null || fn.getBody().getNumAddresses() > 4000) return;
        try {
            DecompileResults res = decomp.decompileFunction(fn, 20, monitor);
            if (res == null || !res.decompileCompleted() || res.getDecompiledFunction() == null) return;
            String c = res.getDecompiledFunction().getC();
            info.put("callee_name", fn.getName());
            // Check direct byte reads *(byte/char *)(param_2 + N) or *(ushort/short *)(param_2 + N)
            int maxDirect = 0;
            Matcher m1 = Pattern.compile("\\*\\((?:byte|char|undefined1)\\s*\\*\\)\\((?:param_2|local_\\w+)\\s*\\+\\s*(0x[0-9a-fA-F]+|\\d+)\\)").matcher(c);
            while (m1.find()) {
                int off = decodeInt(m1.group(1));
                if (off >= 1 && off <= 64 && off + 1 > maxDirect) maxDirect = off + 1;
            }
            Matcher m2 = Pattern.compile("\\*\\((?:ushort|short|undefined2)\\s*\\*\\)\\((?:param_2|local_\\w+)\\s*\\+\\s*(0x[0-9a-fA-F]+|\\d+)\\)").matcher(c);
            while (m2.find()) {
                int off = decodeInt(m2.group(1));
                if (off >= 1 && off <= 64 && off + 2 > maxDirect) maxDirect = off + 2;
            }
            // Check FUN_0040432c(param_2, start, len)
            Matcher m3 = Pattern.compile("FUN_0040432c\\([^,]+,\\s*(0x[0-9a-fA-F]+|\\d+),\\s*(0x[0-9a-fA-F]+|\\d+)").matcher(c);
            while (m3.find()) {
                int st = decodeInt(m3.group(1));
                int ln = decodeInt(m3.group(2));
                if (st >= 1 && st <= 128 && ln >= 1 && ln <= 128 && (st - 1 + ln) > maxDirect) {
                    maxDirect = (st - 1 + ln);
                }
            }
            if (maxDirect > 0) {
                info.put("callee_max_offset", maxDirect);
                int curMin = (Integer) info.get("min_bytes");
                if (curMin <= 1 && maxDirect > curMin) {
                    info.put("min_bytes", maxDirect);
                }
            }
        } catch (Exception ignored) {}
    }

    private int decodeInt(String s) {
        if (s.startsWith("0x") || s.startsWith("0X")) return Integer.parseInt(s.substring(2), 16);
        return Integer.parseInt(s);
    }

    @Override
    public void run() throws Exception {
        String[] args = getScriptArgs();
        Path outJson = Paths.get(args.length > 0 ? args[0] : "client_re/sc_recv_matrix.json");
        Files.createDirectories(outJson.toAbsolutePath().getParent());

        Memory mem = currentProgram.getMemory();
        PseudoDisassembler pdis = new PseudoDisassembler(currentProgram);
        DecompInterface decomp = new DecompInterface();
        if (!decomp.openProgram(currentProgram)) {
            throw new RuntimeException("DecompInterface.openProgram failed");
        }

        // 1. Collect all outer RECV targets
        Map<Integer, Long> acEntries = new TreeMap<>();
        TreeSet<Long> sortedOuter = new TreeSet<>();
        for (int ac = 0; ac <= 0xC7; ac++) {
            long t = tableTarget(mem, RECV_IDX, RECV_JT, ac);
            if (t != RECV_DEFAULT && isExecutableAddr(t)) {
                acEntries.put(ac, t);
                sortedOuter.add(t);
            }
        }
        sortedOuter.add(RECV_DEFAULT);

        // 2. For each active AC, inspect its sub-dispatch
        Map<Integer, Map<String, Object>> matrix = new TreeMap<>();
        int totalSubs = 0;

        for (Map.Entry<Integer, Long> ae : acEntries.entrySet()) {
            if (monitor.isCancelled()) break;
            int ac = ae.getKey();
            long entry = ae.getValue();
            Long ceilObj = sortedOuter.higher(entry);
            long ceiling = (ceilObj != null) ? ceilObj : (entry + 0x2000);

            Map<String, Object> acInfo = new LinkedHashMap<>();
            acInfo.put("entry", hex(entry));
            acInfo.put("ceiling", hex(ceiling));

            // Pseudo-disasm header (up to 60 insns) to detect jump table OR direct function delegation
            List<String> headAsm = new ArrayList<>();
            long jtBase = -1;
            long idxBase = -1;
            int maxSub = -1;
            long directDelegate = 0;
            Address cur = toAddr(entry);
            for (int i = 0; i < 65 && cur != null && cur.getOffset() < ceiling; i++) {
                PseudoInstruction pi = null;
                try { pi = pdis.disassemble(cur); } catch (Exception ex) { break; }
                if (pi == null) break;
                String s = pi.toString();
                headAsm.add(String.format("%s: %s", cur.toString(), s));

                if (maxSub < 0) {
                    Matcher cm = CMP_PAT.matcher(s);
                    if (cm.find()) {
                        int v = Integer.parseInt(cm.group(1), 16);
                        if (v > 0 && v <= 255) maxSub = v + 1;
                    }
                }
                if (idxBase < 0) {
                    Matcher im = IDX_PAT.matcher(s);
                    if (im.find()) {
                        long cand = Long.parseUnsignedLong(im.group(1), 16);
                        if (cand >= 0x006d0000L && cand <= 0x006e4000L && mem.contains(toAddr(cand))) {
                            idxBase = cand;
                        }
                    }
                }
                if (jtBase < 0) {
                    Matcher jm = JT_JMP_PAT.matcher(s);
                    if (jm.find()) {
                        String hx = jm.group(1) != null ? jm.group(1) : jm.group(2);
                        jtBase = Long.parseUnsignedLong(hx, 16);
                        break;
                    }
                }
                Matcher callm = CALL_PAT.matcher(s.trim());
                if (callm.find() && directDelegate == 0) {
                    long dst = Long.parseUnsignedLong(callm.group(1), 16);
                    if (!isRuntimeHelper(dst)) directDelegate = dst;
                }
                if (s.startsWith("JMP 0x006e3362") || s.startsWith("RET")) break;
                cur = cur.add(pi.getLength());
            }

            Map<Integer, Map<String, Object>> subs = new TreeMap<>();
            if (jtBase > 0 && mem.contains(toAddr(jtBase))) {
                acInfo.put("dispatch", "jt");
                acInfo.put("jt_base", hex(jtBase));
                if (maxSub > 0) acInfo.put("max_sub", maxSub);
                Map<Integer, Long> subTargets = new TreeMap<>();
                if (idxBase > 0 && maxSub > 0 && mem.contains(toAddr(idxBase + maxSub))) {
                    acInfo.put("idx_base", hex(idxBase));
                    for (int sub = 0; sub < maxSub; sub++) {
                        int ix = mem.getByte(toAddr(idxBase + sub)) & 0xFF;
                        if (!mem.contains(toAddr(jtBase + ix * 4L))) continue;
                        long tgt = Integer.toUnsignedLong(mem.getInt(toAddr(jtBase + ix * 4L)));
                        if (tgt != RECV_DEFAULT && isExecutableAddr(tgt)) {
                            subTargets.put(sub, tgt);
                        }
                    }
                } else {
                    int limit = (maxSub > 0) ? maxSub : 128;
                    for (int sub = 0; sub < limit; sub++) {
                        if (!mem.contains(toAddr(jtBase + sub * 4L))) break;
                        long tgt = Integer.toUnsignedLong(mem.getInt(toAddr(jtBase + sub * 4L)));
                        if (!isExecutableAddr(tgt)) break;
                        if (tgt != RECV_DEFAULT) {
                            subTargets.put(sub, tgt);
                        }
                    }
                }

                TreeSet<Long> uniq = new TreeSet<>(subTargets.values());
                uniq.add(ceiling);
                for (Map.Entry<Integer, Long> se : subTargets.entrySet()) {
                    int sub = se.getKey();
                    long st = se.getValue();
                    Long hi = uniq.higher(st);
                    long endB = (hi != null) ? Math.min(hi, st + 0x350) : (st + 0x350);
                    List<String> lines = new ArrayList<>();
                    Address sc = toAddr(st);
                    for (int k = 0; k < 140 && sc != null && sc.getOffset() < endB; k++) {
                        PseudoInstruction pi = null;
                        try { pi = pdis.disassemble(sc); } catch (Exception ex) { break; }
                        if (pi == null) break;
                        String ss = pi.toString();
                        lines.add(String.format("%s: %s", sc.toString(), ss));
                        if (ss.startsWith("JMP 0x006e3362") || ss.startsWith("RET")) break;
                        sc = sc.add(pi.getLength());
                    }
                    Map<String, Object> sinfo = analyzeSubCase(lines);
                    sinfo.put("va", hex(st));
                    // If inline case is tiny and delegates to a callee, enrich min_bytes from callee
                    if (sinfo.containsKey("callee") && ((Integer) sinfo.get("min_bytes")) <= 1) {
                        long cva = Long.parseUnsignedLong(((String) sinfo.get("callee")).substring(2), 16);
                        enrichFromCallee(decomp, cva, sinfo);
                    }
                    subs.put(sub, sinfo);
                    totalSubs++;
                }
            } else if (directDelegate != 0) {
                acInfo.put("dispatch", "delegate");
                acInfo.put("delegate_va", hex(directDelegate));
                Function dfn = ensureFunc(toAddr(directDelegate));
                if (dfn != null && dfn.getBody().getNumAddresses() <= 20000) {
                    acInfo.put("delegate_name", dfn.getName());
                    try {
                        DecompileResults res = decomp.decompileFunction(dfn, 45, monitor);
                        if (res != null && res.decompileCompleted() && res.getDecompiledFunction() != null) {
                            String c = res.getDecompiledFunction().getC();
                            TreeSet<Integer> cases = new TreeSet<>();
                            Matcher cm = CASE_PAT.matcher(c);
                            while (cm.find()) {
                                String g = cm.group(1);
                                if ("0xbad1abe1bad1abe1".equalsIgnoreCase(g)) continue;
                                try {
                                    int v = decodeInt(g);
                                    if (v >= 0 && v <= 255) cases.add(v);
                                } catch (Exception ignored) {}
                            }
                            // Also catch `if (bVar == N)` / `else if (bVar == 0xNN)` in functions like AC 62
                            Matcher im = Pattern.compile("==\\s*(0x[0-9a-fA-F]+|\\d+)\\b").matcher(c);
                            while (im.find()) {
                                try {
                                    int v = decodeInt(im.group(1));
                                    if (v >= 1 && v <= 90) cases.add(v);
                                } catch (Exception ignored) {}
                            }
                            acInfo.put("delegate_cases", new ArrayList<>(cases));
                        }
                    } catch (Exception ignored) {}
                }
            } else {
                acInfo.put("dispatch", "inline");
                Map<String, Object> sinfo = analyzeSubCase(headAsm);
                acInfo.put("inline_info", sinfo);
            }

            acInfo.put("subs", subs);
            matrix.put(ac, acInfo);
        }

        decomp.dispose();

        // 3. Write compact JSON
        try (PrintWriter pw = new PrintWriter(Files.newBufferedWriter(outJson, StandardCharsets.UTF_8))) {
            pw.println("{");
            pw.println("  \"active_acs\": " + matrix.size() + ",");
            pw.println("  \"total_jt_subs\": " + totalSubs + ",");
            pw.println("  \"acs\": {");
            int ai = 0;
            for (Map.Entry<Integer, Map<String, Object>> ae : matrix.entrySet()) {
                Map<String, Object> acInfo = ae.getValue();
                pw.println("    \"" + ae.getKey() + "\": {");
                pw.println("      \"entry\": \"" + acInfo.get("entry") + "\",");
                pw.println("      \"dispatch\": \"" + acInfo.get("dispatch") + "\",");
                if (acInfo.containsKey("max_sub")) {
                    pw.println("      \"max_sub\": " + acInfo.get("max_sub") + ",");
                }
                if (acInfo.containsKey("delegate_va")) {
                    pw.println("      \"delegate_va\": \"" + acInfo.get("delegate_va") + "\",");
                }
                if (acInfo.containsKey("delegate_name")) {
                    pw.println("      \"delegate_name\": \"" + jsonEsc((String) acInfo.get("delegate_name")) + "\",");
                }
                if (acInfo.containsKey("delegate_cases")) {
                    @SuppressWarnings("unchecked")
                    List<Integer> dc = (List<Integer>) acInfo.get("delegate_cases");
                    pw.print("      \"delegate_cases\": [");
                    for (int i = 0; i < dc.size(); i++) {
                        if (i > 0) pw.print(", ");
                        pw.print(dc.get(i));
                    }
                    pw.println("],");
                }
                @SuppressWarnings("unchecked")
                Map<Integer, Map<String, Object>> subs = (Map<Integer, Map<String, Object>>) acInfo.get("subs");
                pw.println("      \"subs\": {");
                int si = 0;
                for (Map.Entry<Integer, Map<String, Object>> se : subs.entrySet()) {
                    Map<String, Object> sinfo = se.getValue();
                    pw.print("        \"" + se.getKey() + "\": {\"va\": \"" + sinfo.get("va") + "\"");
                    pw.print(", \"min_bytes\": " + sinfo.get("min_bytes"));
                    pw.print(", \"has_loop\": " + sinfo.get("has_loop"));
                    if (sinfo.containsKey("callee")) {
                        pw.print(", \"callee\": \"" + sinfo.get("callee") + "\"");
                    }
                    if (sinfo.containsKey("callee_name")) {
                        pw.print(", \"callee_name\": \"" + jsonEsc((String) sinfo.get("callee_name")) + "\"");
                    }
                    if (sinfo.containsKey("callee_max_offset")) {
                        pw.print(", \"callee_max_offset\": " + sinfo.get("callee_max_offset"));
                    }
                    @SuppressWarnings("unchecked")
                    List<String> fields = (List<String>) sinfo.get("fields");
                    pw.print(", \"fields\": [");
                    for (int i = 0; i < fields.size(); i++) {
                        if (i > 0) pw.print(", ");
                        pw.print("\"" + jsonEsc(fields.get(i)) + "\"");
                    }
                    pw.print("]}");
                    if (++si < subs.size()) pw.println(",");
                    else pw.println();
                }
                pw.println("      }");
                pw.print("    }");
                if (++ai < matrix.size()) pw.println(",");
                else pw.println();
            }
            pw.println("  }");
            pw.println("}");
        }
        println("ExportScRecvMatrix: done. activeACs=" + matrix.size() + " totalJtSubs=" + totalSubs + " -> " + outJson);
    }
}
