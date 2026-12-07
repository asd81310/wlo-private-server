// Dump exact client Send/Recv code for Phase 3A (ShopForm/AC27, AC8 stat alloc, AC23,15 consumables)
//@category WLO

import java.nio.charset.StandardCharsets;
import java.nio.file.Files;
import java.nio.file.Path;
import java.nio.file.Paths;
import java.util.ArrayList;
import java.util.HashSet;
import java.util.LinkedHashSet;
import java.util.List;
import java.util.Set;

import ghidra.app.decompiler.DecompInterface;
import ghidra.app.decompiler.DecompileResults;
import ghidra.app.script.GhidraScript;
import ghidra.program.model.address.Address;
import ghidra.program.model.listing.Data;
import ghidra.program.model.listing.Function;
import ghidra.program.model.listing.FunctionManager;
import ghidra.program.model.listing.Instruction;
import ghidra.program.model.listing.Listing;
import ghidra.program.model.symbol.Reference;
import ghidra.program.model.symbol.Symbol;

public class DumpPhase3A extends GhidraScript {

    private String decompileFunc(DecompInterface decomp, Function fn, int timeoutSec) {
        DecompileResults res = decomp.decompileFunction(fn, timeoutSec, monitor);
        if (res != null && res.decompileCompleted() && res.getDecompiledFunction() != null) {
            return res.getDecompiledFunction().getC();
        }
        return null;
    }

    private List<String> disasmSlice(Address start, Address end, int maxInsns, Set<Address> callsOut) throws Exception {
        Listing listing = currentProgram.getListing();
        if (listing.getInstructionAt(start) == null) {
            disassemble(start);
        }
        List<String> lines = new ArrayList<>();
        Instruction ins = listing.getInstructionAt(start);
        if (ins == null) {
            ins = listing.getInstructionAfter(start.subtract(1));
        }
        for (int i = 0; i < maxInsns && ins != null; i++) {
            Address a = ins.getAddress();
            if (end != null && a.compareTo(end) >= 0) {
                break;
            }
            StringBuilder sb = new StringBuilder();
            sb.append(a.toString()).append(": ").append(ins.toString());
            if (ins.getFlowType().isCall()) {
                for (Address dst : ins.getFlows()) {
                    if (callsOut != null) callsOut.add(dst);
                    Symbol s = getSymbolAt(dst);
                    if (s != null) {
                        sb.append(" ; ").append(s.getName());
                    }
                }
            }
            for (Reference r : ins.getReferencesFrom()) {
                Data d = listing.getDataAt(r.getToAddress());
                if (d != null && d.hasStringValue()) {
                    sb.append(" ; STR=").append(d.getValue());
                }
            }
            lines.add(sb.toString());
            if (ins.getFlowType().isJump() && !ins.getFlowType().isConditional()) {
                for (Address dst : ins.getFlows()) {
                    if (dst.getOffset() == 0x006d15cdL || dst.getOffset() == 0x006e3362L) {
                        return lines;
                    }
                }
            }
            ins = ins.getNext();
            if (ins != null && end != null && ins.getAddress().compareTo(end) < 0) {
                // ensure linear sweep if needed
            }
        }
        return lines;
    }

    private void tryDecompileAt(DecompInterface decomp, Path outDir, String outName, Address addr,
                                Set<String> done, List<String> indexLines, int timeout) throws Exception {
        FunctionManager fm = currentProgram.getFunctionManager();
        Function fn = fm.getFunctionAt(addr);
        if (fn == null) fn = fm.getFunctionContaining(addr);
        if (fn == null) {
            indexLines.add("MISSING fn for " + outName + " @ " + addr);
            return;
        }
        String key = fn.getEntryPoint().toString();
        if (done.contains(key)) {
            indexLines.add("SKIP dup " + outName + " (already dumped " + key + ")");
            return;
        }
        String code = decompileFunc(decomp, fn, timeout);
        if (code != null) {
            Files.write(outDir.resolve(outName), code.getBytes(StandardCharsets.UTF_8));
            done.add(key);
            indexLines.add(outName + " | entry=" + key + " | size=" + fn.getBody().getNumAddresses());
        } else {
            indexLines.add("FAILED decompile " + outName + " @ " + key);
        }
    }

    @Override
    public void run() throws Exception {
        Path outDir = Paths.get("D:\\Game\\WLO\\ghidra_out\\decompiled\\phase3a");
        Files.createDirectories(outDir);

        DecompInterface decomp = new DecompInterface();
        if (!decomp.openProgram(currentProgram)) {
            throw new RuntimeException("Failed to open DecompInterface");
        }

        try {
            List<String> indexLines = new ArrayList<>();
            Set<String> decompiled = new HashSet<>();
            FunctionManager fm = currentProgram.getFunctionManager();
            Listing listing = currentProgram.getListing();

            indexLines.add("=== 1. ShopForm Functions ===");
            tryDecompileAt(decomp, outDir, "shop_open_0075dcfc.c", toAddr(0x0075dcfcL), decompiled, indexLines, 60);
            tryDecompileAt(decomp, outDir, "shop_caller_0075d8cd.c", toAddr(0x0075d8cdL), decompiled, indexLines, 60);

            Address sendAcAddr = toAddr(0x006b6200L);
            for (Reference ref : getReferencesTo(sendAcAddr)) {
                Address from = ref.getFromAddress();
                long off = from.getOffset();
                if (off >= 0x0075b000L && off <= 0x00761000L) {
                    Function caller = fm.getFunctionContaining(from);
                    if (caller != null) {
                        String hex = caller.getEntryPoint().toString().toLowerCase();
                        tryDecompileAt(decomp, outDir, "shop_send_" + hex + ".c", caller.getEntryPoint(), decompiled, indexLines, 60);
                    }
                }
            }

            indexLines.add("");
            indexLines.add("=== 2. Protocol Disassembly Slices ===");

            List<String> s8 = disasmSlice(toAddr(0x006b7441L), toAddr(0x006b7800L), 220, null);
            Files.write(outDir.resolve("send_ac08.asm"), s8, StandardCharsets.UTF_8);
            indexLines.add("send_ac08.asm | lines=" + s8.size());

            List<String> s27 = disasmSlice(toAddr(0x006c44a6L), toAddr(0x006c47bcL), 220, null);
            Files.write(outDir.resolve("send_ac27.asm"), s27, StandardCharsets.UTF_8);
            indexLines.add("send_ac27.asm | lines=" + s27.size());

            List<String> r27 = disasmSlice(toAddr(0x006dd6c7L), toAddr(0x006dd899L), 220, null);
            Files.write(outDir.resolve("recv_ac27.asm"), r27, StandardCharsets.UTF_8);
            indexLines.add("recv_ac27.asm | lines=" + r27.size());

            List<String> r8 = disasmSlice(toAddr(0x006d50c6L), toAddr(0x006d547cL), 250, null);
            Files.write(outDir.resolve("recv_ac08.asm"), r8, StandardCharsets.UTF_8);
            indexLines.add("recv_ac08.asm | lines=" + r8.size());

            long ac23_15_ptr = getInt(toAddr(0x006bc0aaL + 15 * 4)) & 0xFFFFFFFFL;
            List<String> s23_15 = disasmSlice(toAddr(ac23_15_ptr), null, 150, null);
            Files.write(outDir.resolve("send_ac23_15.asm"), s23_15, StandardCharsets.UTF_8);
            indexLines.add(String.format("send_ac23_15.asm | entry=0x%08x | lines=%d", ac23_15_ptr, s23_15.size()));

            Set<Address> r23_15_calls = new LinkedHashSet<>();
            List<String> r23_15 = disasmSlice(toAddr(0x006d9a92L), toAddr(0x006d9ad0L), 60, r23_15_calls);
            Files.write(outDir.resolve("recv_ac23_15.asm"), r23_15, StandardCharsets.UTF_8);
            indexLines.add("recv_ac23_15.asm | lines=" + r23_15.size());
            for (Address dst : r23_15_calls) {
                if (dst.getOffset() >= 0x00410000L) {
                    String hex = dst.toString().toLowerCase();
                    tryDecompileAt(decomp, outDir, "ac23_15_handler_" + hex + ".c", dst, decompiled, indexLines, 60);
                }
            }

            indexLines.add("");
            indexLines.add("=== 3. Callers of 0x006b6200 passing AC=8 ===");
            int statCallers = 0;
            for (Reference ref : getReferencesTo(sendAcAddr)) {
                if (statCallers >= 5 || monitor.isCancelled()) break;
                Address callAddr = ref.getFromAddress();
                Instruction ins = listing.getInstructionAt(callAddr);
                if (ins == null) continue;
                boolean setsAc8 = false;
                Instruction prev = ins.getPrevious();
                for (int k = 0; k < 8 && prev != null; k++) {
                    String txt = prev.toString().toLowerCase();
                    // look for MOV DL, 0x8 / MOV CL, 0x8 / MOV EDX, 0x8 / PUSH 0x8
                    if ((txt.contains("dl,0x8") || txt.contains("dl, 0x8") || txt.contains("dl,8")
                            || txt.contains("cl,0x8") || txt.contains("cl, 0x8") || txt.contains("cl,8")
                            || txt.contains("edx,0x8") || txt.contains("edx, 0x8") || txt.contains("edx,8"))) {
                        setsAc8 = true;
                        break;
                    }
                    prev = prev.getPrevious();
                }
                if (setsAc8) {
                    Function caller = fm.getFunctionContaining(callAddr);
                    if (caller != null) {
                        String hex = caller.getEntryPoint().toString().toLowerCase();
                        if (!decompiled.contains(caller.getEntryPoint().toString())) {
                            tryDecompileAt(decomp, outDir, "stat_alloc_caller_" + hex + ".c", caller.getEntryPoint(), decompiled, indexLines, 60);
                            statCallers++;
                        }
                    }
                }
            }

            Files.write(outDir.resolve("index.txt"), indexLines, StandardCharsets.UTF_8);
            println("DumpPhase3A finished cleanly.");
        } finally {
            decomp.dispose();
        }
    }
}
