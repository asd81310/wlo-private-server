// Parameterized WLO client (aLogin.exe) inspector. Replaces the pile of one-off Dump*.java scripts.
// Usage (don't call directly, use tools\re.ps1):  analyzeHeadless ... -postScript InspectWlo.java <commandsFile> [outFile]
//
// Commands (one per line in <commandsFile>, '#' = comment):
//   aclist                       Whole AC table: client RECV (S->C) and SEND (C->S) handler address of every AC
//   ac N [depth]                 Decompile client RECV+SEND handler of AC N (+ called FUN_* up to depth, default 1) and list `case` labels
//   decompile ADDR [ADDR..] [depth=N]   Decompile functions (creates them when missing), follow FUN_* callees to depth (default 0)
//   disasm ADDR COUNT            Disassemble COUNT instructions starting at ADDR
//   pseudo ADDR [COUNT]          Pseudo-disassemble COUNT instructions at ADDR (safe under -readOnly)
//   xref ADDR                    Who references ADDR (with containing function)
//   bytes ADDR LEN               Hex dump (bytes + u32 view)
//   jt ADDR COUNT                Dump COUNT u32 entries of a jump table with the function each target is in
//   func ADDR                    Function containing ADDR (name / entry / size)
//
//@category WLO

import java.io.PrintWriter;
import java.nio.charset.StandardCharsets;
import java.nio.file.Files;
import java.nio.file.Path;
import java.nio.file.Paths;
import java.util.ArrayList;
import java.util.LinkedHashSet;
import java.util.List;
import java.util.Set;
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
import ghidra.program.model.listing.Instruction;
import ghidra.program.model.mem.Memory;
import ghidra.program.model.mem.MemoryBlock;
import ghidra.program.model.symbol.Reference;
import ghidra.program.model.symbol.ReferenceIterator;

public class InspectWlo extends GhidraScript {

    // aLogin.exe AC tables (see docs/02_opcode-index.md): byte index table + u32 jump table
    private static final long RECV_IDX = 0x006d1a75L, RECV_JT = 0x006d1b3dL, RECV_DEFAULT = 0x006e3362L; // S->C (client receives)
    private static final long SEND_IDX = 0x006b6261L, SEND_JT = 0x006b6329L, SEND_DEFAULT = 0x006d15cdL; // C->S (client sends)
    private static final int MAX_FUNCS = 60;

    private DecompInterface decomp;
    private PrintWriter out;
    private final Set<Long> decompiled = new LinkedHashSet<>();

    @Override
    public void run() throws Exception {
        String[] args = getScriptArgs();
        if (args.length < 1) {
            throw new IllegalArgumentException("usage: InspectWlo.java <commandsFile> [outFile]");
        }
        Path cmdFile = Paths.get(args[0]);
        Path outFile = args.length > 1 ? Paths.get(args[1]) : cmdFile.resolveSibling("last.txt");
        Files.createDirectories(outFile.toAbsolutePath().getParent());

        decomp = new DecompInterface();
        if (!decomp.openProgram(currentProgram)) {
            throw new RuntimeException("DecompInterface.openProgram failed");
        }
        out = new PrintWriter(Files.newBufferedWriter(outFile, StandardCharsets.UTF_8)); // UTF-8, no BOM
        try {
            for (String raw : Files.readAllLines(cmdFile, StandardCharsets.UTF_8)) {
                String line = raw.replace("\uFEFF", "").trim();
                if (line.isEmpty() || line.startsWith("#")) continue;
                if (monitor.isCancelled()) break;
                out.println("################################################################");
                out.println("## " + line);
                out.println("################################################################");
                try {
                    execute(line.split("\\s+"));
                } catch (Exception ex) {
                    out.println("!! command failed: " + ex);
                }
                out.println();
            }
        } finally {
            out.close();
            decomp.dispose();
        }
        println("InspectWlo: wrote " + outFile);
    }

    private void execute(String[] t) throws Exception {
        String cmd = t[0].toLowerCase();
        switch (cmd) {
            case "aclist": cmdAcList(); break;
            case "ac": cmdAc(Integer.parseInt(t[1]), t.length > 2 ? Integer.parseInt(t[2]) : 1); break;
            case "decompile": cmdDecompile(t); break;
            case "disasm": cmdDisasm(addr(t[1]), Integer.decode(t[2])); break;
            case "pseudo": cmdPseudo(addr(t[1]), t.length > 2 ? Integer.decode(t[2]) : 40); break;
            case "xref": cmdXref(addr(t[1])); break;
            case "bytes": cmdBytes(addr(t[1]), Integer.decode(t[2])); break;
            case "jt": cmdJt(addr(t[1]), Integer.decode(t[2])); break;
            case "func": cmdFunc(addr(t[1])); break;
            default: out.println("unknown command: " + cmd);
        }
    }

    // ---------------------------------------------------------------- helpers
    private Address addr(String s) {
        s = s.trim().toLowerCase();
        if (s.startsWith("0x")) s = s.substring(2);
        return toAddr(Long.parseLong(s, 16));
    }

    private long tableTarget(long idxBase, long jtBase, int ac) throws Exception {
        Memory mem = currentProgram.getMemory();
        int idx = mem.getByte(toAddr(idxBase + ac)) & 0xFF;
        return Integer.toUnsignedLong(mem.getInt(toAddr(jtBase + idx * 4L)));
    }

    /** Existing function, or disassemble + create one (kept only in memory, never saved: run with -readOnly). */
    private Function ensureFunction(Address a) throws Exception {
        Function f = getFunctionAt(a);
        if (f != null) return f;
        f = getFunctionContaining(a);
        if (f != null) return f;
        disassemble(a);
        f = createFunction(a, "RE_" + a.toString());
        return f;
    }

    private String decompileText(Function f) {
        DecompileResults res = decomp.decompileFunction(f, 90, monitor);
        if (res != null && res.decompileCompleted() && res.getDecompiledFunction() != null) {
            return res.getDecompiledFunction().getC();
        }
        return "/* DECOMPILE FAILED: " + (res == null ? "null" : res.getErrorMessage()) + " */\n";
    }

    private static final Pattern FUN_PAT = Pattern.compile("\\b(?:FUN|RE)_([0-9a-fA-F]{8})\\b");
    private static final Pattern CASE_PAT = Pattern.compile("\\bcase\\s+(0x[0-9a-fA-F]+|\\d+)\\s*:");

    /** Decompile f, then callees (FUN_xxxxxxxx) up to depth. Returns concatenated case labels of the top function. */
    private String decompileTree(Address a, int depth, String label) throws Exception {
        Function f = ensureFunction(a);
        if (f == null) {
            out.println("/* cannot create function at " + a + " */");
            return "";
        }
        List<Function> queue = new ArrayList<>();
        List<Integer> depths = new ArrayList<>();
        queue.add(f);
        depths.add(0);
        String topCases = "";
        for (int i = 0; i < queue.size() && decompiled.size() < MAX_FUNCS; i++) {
            Function fn = queue.get(i);
            int d = depths.get(i);
            long key = fn.getEntryPoint().getOffset();
            if (!decompiled.add(key)) continue;
            String c = decompileText(fn);
            out.println("/* ===== " + (i == 0 ? label + " " : "callee(depth " + d + ") ") + fn.getName() + " @ " + fn.getEntryPoint() + " ===== */");
            out.println(c);
            if (i == 0) topCases = caseSummary(c);
            if (d < depth) {
                Matcher m = FUN_PAT.matcher(c);
                while (m.find()) {
                    Address ca = toAddr(Long.parseLong(m.group(1), 16));
                    Function cf = getFunctionAt(ca);
                    if (cf == null) continue; // only follow real, already-known functions
                    boolean seen = false;
                    for (Function q : queue) if (q.getEntryPoint().equals(cf.getEntryPoint())) seen = true;
                    if (!seen && cf.getBody().getNumAddresses() < 6000) {
                        queue.add(cf);
                        depths.add(d + 1);
                    }
                }
            }
        }
        return topCases;
    }

    private String caseSummary(String c) {
        TreeSet<Long> cases = new TreeSet<>();
        Matcher m = CASE_PAT.matcher(c);
        while (m.find()) {
            String g = m.group(1);
            if ("0xbad1abe1bad1abe1".equalsIgnoreCase(g)) continue;
            try {
                long v = g.startsWith("0x") || g.startsWith("0X")
                        ? Long.parseUnsignedLong(g.substring(2), 16)
                        : Long.parseUnsignedLong(g);
                cases.add(v);
            } catch (NumberFormatException ignored) {
            }
        }
        return cases.toString();
    }

    private TreeSet<Long> sortedTargets(long idxBase, long jtBase, long defTarget) throws Exception {
        TreeSet<Long> set = new TreeSet<>();
        for (int ac = 0; ac <= 0xC7; ac++) {
            long t = tableTarget(idxBase, jtBase, ac);
            if (t != defTarget) set.add(t);
        }
        return set;
    }

    private boolean isExecutableAddr(long val) {
        Address a = toAddr(val);
        MemoryBlock blk = currentProgram.getMemory().getBlock(a);
        return blk != null && blk.isExecute();
    }

    private static final Pattern JT_JMP_PAT = Pattern.compile(
            "JMP\\s+dword\\s+ptr\\s+\\[(?:[A-Za-z]+\\*(?:0x)?4\\s*\\+\\s*0x([0-9a-fA-F]+)|0x([0-9a-fA-F]+)\\s*\\+\\s*[A-Za-z]+\\*(?:0x)?4)\\]");
    private static final Pattern CALL_ADDR_PAT = Pattern.compile("^CALL\\s+0x([0-9a-fA-F]+)$");

    private void inspectAcBranch(long target, long ceiling, int depth, String label) throws Exception {
        Function existing = getFunctionContaining(toAddr(target));
        if (existing != null && existing.getEntryPoint().getOffset() == target
                && existing.getBody().getNumAddresses() <= 4000) {
            String cases = decompileTree(toAddr(target), depth, label);
            out.println("/* " + label + " case labels: " + cases + " */");
            return;
        }

        String fnDesc = existing == null ? "(no function)"
                : existing.getName() + " @ " + existing.getEntryPoint() + " size=" + existing.getBody().getNumAddresses();
        out.println(String.format("/* ===== %s @ 0x%08x (ceiling 0x%08x, inside %s) -> PseudoDisassembler ===== */",
                label, target, ceiling, fnDesc));

        PseudoDisassembler pd = new PseudoDisassembler(currentProgram);
        Set<Long> callTargets = new LinkedHashSet<>();
        List<Long> jtAddrs = new ArrayList<>();
        Address cur = toAddr(target);

        for (int i = 0; i < 150 && cur != null && cur.getOffset() < ceiling; i++) {
            PseudoInstruction ins = pd.disassemble(cur);
            if (ins == null) break;
            String text = ins.toString();
            out.println(String.format("  %s: %s", cur, text));

            Matcher cm = CALL_ADDR_PAT.matcher(text.trim());
            if (cm.find()) {
                callTargets.add(Long.parseUnsignedLong(cm.group(1), 16));
            }
            Matcher jm = JT_JMP_PAT.matcher(text);
            if (jm.find()) {
                String hex = jm.group(1) != null ? jm.group(1) : jm.group(2);
                jtAddrs.add(Long.parseUnsignedLong(hex, 16));
            }

            String mnem = ins.getMnemonicString().toUpperCase();
            if ("RET".equals(mnem) || "RETN".equals(mnem)) break;
            if ("JMP".equals(mnem)) {
                if (jm.find()) {
                    // jump table dispatch; stop linear walk after recording table
                    break;
                }
                Address[] flows = ins.getFlows();
                if (flows != null && flows.length == 1) {
                    long dst = flows[0].getOffset();
                    if (dst < target || dst >= ceiling) break;
                }
            }
            cur = cur.add(ins.getLength());
        }

        if (!jtAddrs.isEmpty()) {
            Memory mem = currentProgram.getMemory();
            for (long jtAddr : jtAddrs) {
                out.println(String.format("\n/* --- Local jump table @ 0x%08x --- */", jtAddr));
                Set<Long> seenCaseTargets = new LinkedHashSet<>();
                for (int idx = 0; idx < 64; idx++) {
                    long entryVal = Integer.toUnsignedLong(mem.getInt(toAddr(jtAddr + idx * 4L)));
                    if (!isExecutableAddr(entryVal)) break;
                    out.println(String.format("  [%d] -> 0x%08x", idx, entryVal));
                    if (seenCaseTargets.add(entryVal)) {
                        Address ca = toAddr(entryVal);
                        for (int k = 0; k < 16 && ca != null; k++) {
                            PseudoInstruction pi = pd.disassemble(ca);
                            if (pi == null) break;
                            String ptxt = pi.toString();
                            out.println(String.format("      %s: %s", ca, ptxt));
                            Matcher cm = CALL_ADDR_PAT.matcher(ptxt.trim());
                            if (cm.find()) {
                                callTargets.add(Long.parseUnsignedLong(cm.group(1), 16));
                            }
                            String pm = pi.getMnemonicString().toUpperCase();
                            if ("RET".equals(pm) || "RETN".equals(pm) || "JMP".equals(pm)) break;
                            ca = ca.add(pi.getLength());
                        }
                    }
                }
            }
        }

        if (!callTargets.isEmpty()) {
            out.println("\n/* --- Standalone callees from " + label + " --- */");
            for (long ct : callTargets) {
                if (decompiled.size() >= MAX_FUNCS) break;
                Function cf = getFunctionAt(toAddr(ct));
                if (cf != null && cf.getBody().getNumAddresses() <= 4000) {
                    decompileTree(toAddr(ct), depth, label + " callee");
                }
            }
        }
    }

    // ---------------------------------------------------------------- commands
    private void cmdAcList() throws Exception {
        out.println("AC|HEX|RECV(S->C)|SEND(C->S)");
        for (int ac = 0; ac <= 0xC7; ac++) {
            long r = tableTarget(RECV_IDX, RECV_JT, ac);
            long s = tableTarget(SEND_IDX, SEND_JT, ac);
            if (r != RECV_DEFAULT || s != SEND_DEFAULT) {
                out.println(String.format("%d|0x%02x|%s|%s", ac, ac,
                        r == RECV_DEFAULT ? "-" : String.format("0x%08x", r),
                        s == SEND_DEFAULT ? "-" : String.format("0x%08x", s)));
            }
        }
    }

    private void cmdAc(int ac, int depth) throws Exception {
        long r = tableTarget(RECV_IDX, RECV_JT, ac);
        long s = tableTarget(SEND_IDX, SEND_JT, ac);
        out.println(String.format("AC %d (0x%02x): RECV(S->C)=%s  SEND(C->S)=%s",
                ac, ac,
                r == RECV_DEFAULT ? "none" : String.format("0x%08x", r),
                s == SEND_DEFAULT ? "none" : String.format("0x%08x", s)));
        if (r != RECV_DEFAULT) {
            TreeSet<Long> rTargets = sortedTargets(RECV_IDX, RECV_JT, RECV_DEFAULT);
            Long nextR = rTargets.higher(r);
            long rCeiling = (nextR != null && nextR - r < 0x1000L) ? nextR : r + 0x1000L;
            out.println("\n//////////////// RECV  (server -> client, what the server must SEND) ////////////////");
            inspectAcBranch(r, rCeiling, depth, "RECV AC" + ac);
        }
        if (s != SEND_DEFAULT) {
            TreeSet<Long> sTargets = sortedTargets(SEND_IDX, SEND_JT, SEND_DEFAULT);
            Long nextS = sTargets.higher(s);
            long sCeiling = (nextS != null && nextS - s < 0x1000L) ? nextS : s + 0x1000L;
            out.println("\n//////////////// SEND  (client -> server, what the server must HANDLE) ////////////////");
            inspectAcBranch(s, sCeiling, depth, "SEND AC" + ac);
        }
    }

    private void cmdDecompile(String[] t) throws Exception {
        int depth = 0;
        List<String> addrs = new ArrayList<>();
        for (int i = 1; i < t.length; i++) {
            if (t[i].toLowerCase().startsWith("depth=")) depth = Integer.parseInt(t[i].substring(6));
            else addrs.add(t[i]);
        }
        for (String a : addrs) {
            decompileTree(addr(a), depth, "decompile");
        }
    }

    private void cmdDisasm(Address a, int count) throws Exception {
        disassemble(a);
        Instruction ins = getInstructionAt(a);
        for (int i = 0; i < count && ins != null; i++) {
            out.println(ins.getAddress() + ": " + ins);
            ins = ins.getNext();
        }
    }

    private void cmdPseudo(Address a, int count) throws Exception {
        PseudoDisassembler pd = new PseudoDisassembler(currentProgram);
        Address cur = a;
        for (int i = 0; i < count && cur != null; i++) {
            PseudoInstruction ins = pd.disassemble(cur);
            if (ins == null) break;
            out.println(cur + ": " + ins);
            cur = cur.add(ins.getLength());
        }
    }

    private void cmdXref(Address a) throws Exception {
        ReferenceIterator it = currentProgram.getReferenceManager().getReferencesTo(a);
        int n = 0;
        while (it.hasNext()) {
            Reference r = it.next();
            Function f = getFunctionContaining(r.getFromAddress());
            out.println(String.format("%s  %s  in %s", r.getFromAddress(), r.getReferenceType(),
                    f == null ? "(no function)" : f.getName() + " @ " + f.getEntryPoint()));
            n++;
        }
        out.println(n + " reference(s) to " + a);
    }

    private void cmdBytes(Address a, int len) throws Exception {
        byte[] b = getBytes(a, len);
        for (int i = 0; i < b.length; i += 16) {
            StringBuilder hex = new StringBuilder();
            for (int j = i; j < Math.min(i + 16, b.length); j++) hex.append(String.format("%02x ", b[j] & 0xFF));
            out.println(String.format("%s: %s", a.add(i), hex));
        }
        out.println("-- u32 view --");
        for (int i = 0; i + 4 <= b.length; i += 4) {
            long v = (b[i] & 0xFFL) | ((b[i + 1] & 0xFFL) << 8) | ((b[i + 2] & 0xFFL) << 16) | ((b[i + 3] & 0xFFL) << 24);
            out.println(String.format("%s: 0x%08x (%d)", a.add(i), v, v));
        }
    }

    private void cmdJt(Address a, int count) throws Exception {
        Memory mem = currentProgram.getMemory();
        for (int i = 0; i < count; i++) {
            long v = Integer.toUnsignedLong(mem.getInt(a.add(i * 4L)));
            Function f = getFunctionContaining(toAddr(v));
            out.println(String.format("[%d] %s -> 0x%08x %s", i, a.add(i * 4L), v, f == null ? "" : "(" + f.getName() + ")"));
        }
    }

    private void cmdFunc(Address a) throws Exception {
        Function f = getFunctionContaining(a);
        if (f == null) {
            out.println("no function contains " + a);
        } else {
            out.println(String.format("%s entry=%s size=%d", f.getName(), f.getEntryPoint(), f.getBody().getNumAddresses()));
        }
    }
}
