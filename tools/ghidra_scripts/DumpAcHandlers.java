// Decompile exact client AC packet handlers from aLogin.exe jump table 0x006d9628
//@category WLO

import java.nio.charset.StandardCharsets;
import java.nio.file.Files;
import java.nio.file.Path;
import java.nio.file.Paths;
import java.util.ArrayList;
import java.util.HashSet;
import java.util.LinkedHashMap;
import java.util.LinkedHashSet;
import java.util.List;
import java.util.Map;
import java.util.Set;
import java.util.regex.Matcher;
import java.util.regex.Pattern;

import ghidra.app.decompiler.DecompInterface;
import ghidra.app.decompiler.DecompileResults;
import ghidra.app.script.GhidraScript;
import ghidra.program.model.address.Address;
import ghidra.program.model.listing.Function;
import ghidra.program.model.listing.FunctionManager;
import ghidra.program.model.listing.Instruction;
import ghidra.program.model.listing.Listing;

public class DumpAcHandlers extends GhidraScript {

    private String decompileFunc(DecompInterface decomp, Function fn, int timeoutSec) {
        DecompileResults res = decomp.decompileFunction(fn, timeoutSec, monitor);
        if (res != null && res.decompileCompleted() && res.getDecompiledFunction() != null) {
            return res.getDecompiledFunction().getC();
        }
        return null;
    }

    @Override
    public void run() throws Exception {
        Path outDir = Paths.get("D:\\Game\\WLO\\ghidra_out\\decompiled");
        Files.createDirectories(outDir);

        DecompInterface decomp = new DecompInterface();
        if (!decomp.openProgram(currentProgram)) {
            throw new RuntimeException("Failed to open program in DecompInterface");
        }

        try {
            Map<String, Long> targets = new LinkedHashMap<>();
            targets.put("ac05_007cac78.c", 0x007cac78L);
            targets.put("ac08_007c7500.c", 0x007c7500L);
            targets.put("ac15_007f9418.c", 0x007f9418L);
            targets.put("ac20_007f6800.c", 0x007f6800L);
            targets.put("ac23_007cb03c.c", 0x007cb03cL);
            targets.put("ac23b_00630c68.c", 0x00630c68L);
            targets.put("ac27_007c8418.c", 0x007c8418L);
            targets.put("ac30_0082c020.c", 0x0082c020L);
            targets.put("ac35_007c7e28.c", 0x007c7e28L);
            targets.put("ac75_00504b78.c", 0x00504b78L);

            FunctionManager fm = currentProgram.getFunctionManager();
            Listing listing = currentProgram.getListing();
            List<String> indexLines = new ArrayList<>();
            indexLines.add("=== Primary AC Handlers ===");

            Set<String> decompiledAddrs = new HashSet<>();
            Set<String> subPrefixes = new HashSet<>();
            subPrefixes.add("ac27_");
            subPrefixes.add("ac35_");
            subPrefixes.add("ac20_");
            Pattern funPattern = Pattern.compile("\\bFUN_([0-9a-fA-F]{8})\\b");
            Map<String, String> subSources = new LinkedHashMap<>();

            for (Map.Entry<String, Long> entry : targets.entrySet()) {
                if (monitor.isCancelled()) break;
                String fileName = entry.getKey();
                Address addr = toAddr(entry.getValue());
                Function fn = fm.getFunctionAt(addr);
                if (fn == null) {
                    fn = fm.getFunctionContaining(addr);
                }
                if (fn == null) {
                    indexLines.add("MISSING: " + fileName + " @ " + addr);
                    continue;
                }
                String code = decompileFunc(decomp, fn, 120);
                if (code == null) {
                    indexLines.add("FAILED DECOMPILE: " + fileName + " @ " + fn.getEntryPoint());
                    continue;
                }
                Files.write(outDir.resolve(fileName), code.getBytes(StandardCharsets.UTF_8));
                String entryHex = fn.getEntryPoint().toString().toLowerCase();
                decompiledAddrs.add(entryHex);
                indexLines.add(String.format("%s | entry=%s | size=%d",
                        fileName, fn.getEntryPoint(), fn.getBody().getNumAddresses()));

                for (String pfx : subPrefixes) {
                    if (fileName.startsWith(pfx)) {
                        subSources.put(fileName, code);
                    }
                }
            }

            indexLines.add("");
            indexLines.add("=== Sub-Handlers (for ac27, ac35, ac20) ===");
            int subCount = 0;
            for (Map.Entry<String, String> src : subSources.entrySet()) {
                String parentName = src.getKey();
                String code = src.getValue();
                Set<String> calls = new LinkedHashSet<>();
                Matcher m = funPattern.matcher(code);
                while (m.find()) {
                    String hex = m.group(1).toLowerCase();
                    long val = Long.parseLong(hex, 16);
                    if (val < 0x00410000L) continue;
                    if (!decompiledAddrs.contains(hex)) {
                        calls.add(hex);
                    }
                }
                for (String hex : calls) {
                    if (subCount >= 15 || monitor.isCancelled()) break;
                    if (decompiledAddrs.contains(hex)) continue;
                    Address subAddr = toAddr(Long.parseLong(hex, 16));
                    Function subFn = fm.getFunctionAt(subAddr);
                    if (subFn == null) subFn = fm.getFunctionContaining(subAddr);
                    if (subFn == null) {
                        indexLines.add("  MISSING sub FUN_" + hex + " (from " + parentName + ")");
                        continue;
                    }
                    String subCode = decompileFunc(decomp, subFn, 60);
                    if (subCode == null) {
                        indexLines.add("  FAILED sub FUN_" + hex + " (from " + parentName + ")");
                        continue;
                    }
                    String tag = parentName.substring(0, 4);
                    String subFile = tag + "_sub_FUN_" + hex + ".c";
                    Files.write(outDir.resolve(subFile), subCode.getBytes(StandardCharsets.UTF_8));
                    decompiledAddrs.add(hex);
                    subCount++;
                    indexLines.add(String.format("  %s (from %s) | entry=%s | size=%d",
                            subFile, parentName, subFn.getEntryPoint(), subFn.getBody().getNumAddresses()));
                }
            }

            indexLines.add("");
            indexLines.add("=== AC 65 Stub Disassembly (0x006da1f6) ===");
            List<String> ac65Lines = new ArrayList<>();
            Address curAddr = toAddr(0x006da1f6L);
            Set<Address> ac65Calls = new LinkedHashSet<>();
            Instruction ins = listing.getInstructionAt(curAddr);
            if (ins == null) {
                ins = listing.getInstructionAfter(curAddr.subtract(1));
            }
            for (int i = 0; i < 20 && ins != null; i++) {
                ac65Lines.add(String.format("%s: %s", ins.getAddress(), ins.toString()));
                if (ins.getFlowType().isCall()) {
                    for (Address dst : ins.getFlows()) {
                        ac65Calls.add(dst);
                    }
                }
                ins = ins.getNext();
            }
            Files.write(outDir.resolve("ac65_stub.txt"), ac65Lines, StandardCharsets.UTF_8);
            indexLines.add("ac65_stub.txt (" + ac65Lines.size() + " insns, calls=" + ac65Calls.size() + ")");
            for (Address dst : ac65Calls) {
                if (dst.getOffset() < 0x00410000L) continue;
                Function fn65 = fm.getFunctionAt(dst);
                if (fn65 == null) fn65 = fm.getFunctionContaining(dst);
                if (fn65 != null) {
                    String c65 = decompileFunc(decomp, fn65, 60);
                    if (c65 != null) {
                        String hex = fn65.getEntryPoint().toString().toLowerCase();
                        String f65 = "ac65_" + hex + ".c";
                        Files.write(outDir.resolve(f65), c65.getBytes(StandardCharsets.UTF_8));
                        indexLines.add(String.format("  %s | entry=%s | size=%d",
                                f65, fn65.getEntryPoint(), fn65.getBody().getNumAddresses()));
                    }
                }
            }

            Files.write(outDir.resolve("index.txt"), indexLines, StandardCharsets.UTF_8);
            println("DumpAcHandlers finished cleanly.");
        } finally {
            decomp.dispose();
        }
    }
}
