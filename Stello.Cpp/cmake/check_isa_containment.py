#!/usr/bin/env python3
"""
Post-link x86-64 ISA containment & zero-ZMM audit for Stello native binaries.

Checks every instruction in .text via llvm-objdump -d using exact x86-64 raw
encoding prefix bytes + mnemonics, paired with linker .map symbol/object tables:
  - Always enforces zmm = 0 (all modes).
  - In --mode portable:
      * Zero AVX-512 / EVEX (0x62) / opmask / GFNI instructions outside V4-allowed symbols.
      * Zero AVX / AVX2 / VEX (0xC4/0xC5) / BMI / POPCNT / LZCNT / CRC32 / SSSE3-SSE4.2
        instructions outside V3/V4/BMI2-allowed symbols (and verified runtime-CPUID-dispatched
        CRT/STL .lib symbols on Windows static /MT).
      * Static call-graph containment: zero V3->V4 edges, and zero BASE->V3/V4 edges
        outside explicit CPUID-guarded dispatchers.
  - In --mode avx2-native (e.g. msvc-native /arch:AVX2):
      * Zero ZMM anywhere.
      * Zero AVX-512 / EVEX / opmask / GFNI outside V4-allowed symbols.
      * Zero non-V4->V4 call-graph edges outside CPUID dispatchers.
  - In --mode zmm-only (e.g. clang-native -march=native):
      * Zero ZMM anywhere.

Supports MSVC/lld-link /MAP, lld-link /LLDMAP, ELF ld.lld/GNU ld -Map, and
--no-map call-site audits (for legacy/archived DLLs without .map files).
"""

from __future__ import annotations

import argparse
import bisect
import os
import re
import shutil
import subprocess
import sys
from dataclasses import dataclass
from typing import Dict, List, Optional, Sequence, Tuple


# --- Instruction classification (raw x86-64 prefix bytes + exact mnemonics) ---

INSN_RE = re.compile(
    r"^\s*([0-9a-fA-F]+):\s+((?:[0-9a-fA-F]{2}\s+)+)\s*(.*)$"
)
SYM_HDR_RE = re.compile(r"^([0-9a-fA-F]+)\s+<([^>]+)>:$")
BRANCH_TGT_RE = re.compile(
    r"^(?:call[ql]?|jmp[ql]?|j[a-z]{1,3})\s+0x([0-9a-fA-F]+)\b"
)

ZMM_RE = re.compile(r"(?:%zmm\d+|\bzmm\d+\b)")
GFNI_RE = re.compile(r"\bv?gf2p8[a-z0-9]*\b")
OPMASK_RE = re.compile(
    r"(?:\bk(?:mov|and|andn|or|xor|xnor|not|test|ortest|add|shift[lr]|unpck)[a-z0-9]*\b|%k[0-7]\b|\{%k[1-7]\})"
)
NON_BASELINE_MNEM_RE = re.compile(
    r"^(?:"
    r"popcnt[lwq]?|lzcnt[lwq]?|crc32[blwq]?|"
    r"pshufb|palignr|phadd[wd]|phaddsw|phsub[wd]|phsubsw|pmaddubsw|pmulhrsw|psign[bwd]|pabs[bwd]|"
    r"pblend[a-z0-9]*|blendv?[ps][sd]|ptest|pmovsx[a-z0-9]+|pmovzx[a-z0-9]+|"
    r"pmulld|pmuldq|pcmpeqq|pcmpgtq|pmaxs[bd]|pmaxu[wd]|pmins[bd]|pminu[wd]|"
    r"pextr[bdqw]|pinsr[bdq]|extractps|insertps|round[ps][sd]|dp[ps][sd]|mpsadbw|phminposuw|"
    r"pcmp[ei]str[im]|movntdqa"
    r")\b"
)
# Note: `pextrw` (SSE2 for reg-reg) vs SSE4.1 (mem dest) — SSE2 `pextrw $imm, %xmm, %reg` is 66 0f c5,
# while SSE4.1 `pextrw $imm, %xmm, mem` is 66 0f 3a 15. Handle pextrw by raw bytes below so SSE2 pextrw is allowed.
SSE2_PEXTRW_RE = re.compile(r"^pextrw\b")

# Optional prefixes that may precede VEX/EVEX (segment overrides, addr-size 67, lock f0)
PRE_VEX_PREFIXES = {"26", "2e", "36", "3e", "64", "65", "67"}


def classify_instruction(hex_bytes: List[str], asm: str) -> Tuple[bool, bool, bool]:
    """Returns (is_zmm, is_avx512, is_avx_bmi)."""
    # Ignore unrecognized data bytes (e.g. embedded RVA switch jump tables inside .text).
    if not asm or asm.startswith("<unknown>"):
        return False, False, False

    is_zmm = bool(ZMM_RE.search(asm))

    # Find first non-segment/addr prefix byte
    first = ""
    for b in hex_bytes:
        bl = b.lower()
        if bl in PRE_VEX_PREFIXES:
            continue
        first = bl
        break

    # EVEX prefix (0x62) is exclusively AVX-512 in x86-64 mode.
    is_evex = (first == "62")
    is_gfni = bool(GFNI_RE.search(asm))
    is_opmask = bool(OPMASK_RE.search(asm))
    is_avx512 = is_zmm or is_evex or is_gfni or is_opmask

    # VEX prefixes (0xC4, 0xC5) cover all AVX, AVX2, FMA, BMI1, BMI2 instructions.
    is_vex = first in ("c4", "c5")
    mnem = asm.split(None, 1)[0].lower() if asm else ""
    is_non_base_mnem = False
    if mnem and NON_BASELINE_MNEM_RE.match(mnem):
        if SSE2_PEXTRW_RE.match(mnem):
            # 66 0f c5 is SSE2 pextrw; 66 0f 3a 15 is SSE4.1 pextrw.
            bs = [x.lower() for x in hex_bytes]
            is_non_base_mnem = ("3a" in bs[:4])
        else:
            is_non_base_mnem = True

    is_avx_bmi = is_avx512 or is_vex or is_non_base_mnem
    return is_zmm, is_avx512, is_avx_bmi


# --- Map file parsers ---

@dataclass
class MapSymbol:
    addr: int
    end: int
    name: str
    obj: str


# MSVC / lld-link /MAP format:
#  0001:00001000       ?foo@@YAXXZ                0000000180002000 f   engine.cpp.obj
MSVC_MAP_RE = re.compile(
    r"^\s*([0-9a-fA-F]{4}):([0-9a-fA-F]+)\s+(\S+)\s+([0-9a-fA-F]+)\s+(.*)$"
)
# lld-link /LLDMAP format:
#   180001000   180001000       20    16         foo.obj:(.text)
#   180001000   180001000        0     1                 ?sym@@...
LLDMAP_RE = re.compile(
    r"^\s*([0-9a-fA-F]+)\s+([0-9a-fA-F]+)\s+([0-9a-fA-F]+)\s+\d+\s+(.*)$"
)
# ELF ld.lld / GNU ld -Map:
#  0x0000000000001234  symbol_name
ELF_MAP_SYM_RE = re.compile(r"^\s*0x([0-9a-fA-F]+)\s+(\S+)\s*$")
ELF_MAP_OBJ_RE = re.compile(r"^\s*\.text\S*\s+0x([0-9a-fA-F]+)\s+0x([0-9a-fA-F]+)\s+(\S+)")


# Compiler-generated mid-function local labels (EH continuation blocks, local jump labels)
# that must NOT split an enclosing function's address range in the map table.
LOCAL_LABEL_RE = re.compile(r"^(?:\$ehgcr_|\$LN\d+$|\.L)")


def parse_map_file(map_path: str) -> Tuple[List[MapSymbol], set]:
    with open(map_path, "r", encoding="utf-8", errors="replace") as f:
        lines = f.readlines()

    # Track MSVC runtime CPUID global flags (__isa_available / __isa_enabled) in data sections
    # so we can verify MSVC's compiler-emitted runtime-dispatched loops (e.g. std::popcount / SSE4.2).
    isa_flag_addrs = set()

    # Detect format
    msvc_syms: List[Tuple[int, str, str]] = []
    in_publics = False
    for line in lines:
        if "Publics by Value" in line or "Static symbols" in line:
            in_publics = True
            continue
        if in_publics:
            m = MSVC_MAP_RE.match(line)
            if m:
                sec = int(m.group(1), 16)
                name = m.group(3)
                addr = int(m.group(4), 16)
                if name in ("__isa_available", "__isa_enabled", "_Avx2WmemEnabledWeakValue"):
                    isa_flag_addrs.add(addr)
                if sec != 1:
                    continue
                if LOCAL_LABEL_RE.match(name):
                    continue
                rest = m.group(5).strip()
                # Strip leading "f", "f i", "i" flags before object name
                rest_parts = rest.split()
                while rest_parts and rest_parts[0] in ("f", "i"):
                    rest_parts.pop(0)
                obj = " ".join(rest_parts) if rest_parts else "<unknown>"
                msvc_syms.append((addr, name, obj))

    if msvc_syms:
        return _finalize_symbols(msvc_syms), isa_flag_addrs

    # Try lld-link /LLDMAP format
    lld_syms: List[Tuple[int, str, str]] = []
    cur_obj = "<unknown>"
    for line in lines:
        m = LLDMAP_RE.match(line)
        if not m:
            continue
        addr = int(m.group(1), 16)
        tail = m.group(4).strip()
        if not tail or tail.startswith("."):
            continue
        if ":(" in tail:
            cur_obj = tail.split(":(", 1)[0]
        else:
            lld_syms.append((addr, tail, cur_obj))
    if lld_syms:
        return _finalize_symbols(lld_syms), isa_flag_addrs

    # Try ELF -Map format
    elf_syms: List[Tuple[int, str, str]] = []
    cur_obj = "<unknown>"
    for line in lines:
        mo = ELF_MAP_OBJ_RE.match(line)
        if mo:
            cur_obj = mo.group(3)
            continue
        ms = ELF_MAP_SYM_RE.match(line)
        if ms:
            addr = int(ms.group(1), 16)
            name = ms.group(2)
            if not name.startswith(".") and not name.startswith("0x"):
                elf_syms.append((addr, name, cur_obj))
    if elf_syms:
        return _finalize_symbols(elf_syms), isa_flag_addrs

    raise RuntimeError(f"Could not parse any .text symbols from map file: {map_path}")


def _finalize_symbols(raw: List[Tuple[int, str, str]]) -> List[MapSymbol]:
    # The tier patterns below match mangled names only; a demangled map would report every tier as a leak.
    if any(name.startswith("stello::") for _, name, _ in raw):
        raise RuntimeError("The map file has demangled names; link with -Wl,--no-demangle.")
    # Deduplicate same-address aliases (prefer non-compiler-generated / more informative name)
    raw.sort(key=lambda x: (x[0], x[1]))
    dedup: List[Tuple[int, str, str]] = []
    for addr, name, obj in raw:
        if dedup and dedup[-1][0] == addr:
            prev_addr, prev_name, prev_obj = dedup[-1]
            # Prefer a Stello/Kernel symbol name over generic aliases if sharing an address
            if _symbol_priority(name) > _symbol_priority(prev_name):
                dedup[-1] = (addr, name, obj)
            continue
        dedup.append((addr, name, obj))

    out: List[MapSymbol] = []
    for i, (addr, name, obj) in enumerate(dedup):
        end = dedup[i + 1][0] if i + 1 < len(dedup) else (1 << 64)
        out.append(MapSymbol(addr=addr, end=end, name=name, obj=obj))
    return out


def _symbol_priority(name: str) -> int:
    if "Kernel" in name or "avx512" in name or "avx2" in name or "pext" in name:
        return 3
    if "stello" in name:
        return 2
    if name.startswith("??"):
        return 1
    return 0


# --- Symbol tier classification ---

CRT_LIB_RE = re.compile(
    r"(?:^|[:\\/])(?:libcmt|libcpmt|libvcruntime|libucrt|vcruntime|ucrt|msvcrt|msvcprt|oldnames|libgcc|libc)\b",
    re.IGNORECASE,
)

# MSVC mangling: CpuTier::Portable = 0 ($0A@), V3 = 1 ($00), V4 = 2 ($01)
# Itanium mangling: CpuTier::Portable = 0 (CpuTierE0E), V3 = 1 (CpuTierE1E), V4 = 2 (CpuTierE2E)
V4_SYM_RE = re.compile(
    r"(?:"
    r"\?\$Kernel@\$01@|KernelILNS_3cpu7CpuTierE2E|"
    r"run_kernel@\$01@|run_kernelILNS_3cpu7CpuTierE2E|"
    r"last[234]_fast(?:_xmm)?@\$01@|last[234]_fast(?:_xmm)?ILNS_3cpu7CpuTierE2E|"
    r"fill_end_moves@\$01|fill_end_movesILNS_3cpu7CpuTierE2E|"
    r"stability_cut@\$01|stability_cutILNS_3cpu7CpuTierE2E|"
    r"avx512|gfni|v4_for_test|fallback_v4|"
    r"bits_avx512_tests"
    r")",
    re.IGNORECASE,
)

V3_SYM_RE = re.compile(
    r"(?:"
    r"\?\$Kernel@\$00@|KernelILNS_3cpu7CpuTierE1E|"
    r"run_kernel@\$00@|run_kernelILNS_3cpu7CpuTierE1E|"
    r"last[234]_fast(?:_xmm)?@\$00@|last[234]_fast(?:_xmm)?ILNS_3cpu7CpuTierE1E|"
    r"fill_end_moves@\$00|fill_end_movesILNS_3cpu7CpuTierE1E|"
    r"stability_cut@\$00|stability_cutILNS_3cpu7CpuTierE1E|"
    r"avx2|bmi2|v3_for_test|fallback_v3|"
    r"sum_pext|zero_slots_nt_avx2|"
    r"bits_avx2_tests|stability_and_bit_utils_exact_parity|simul_last_flip_exact_parity|"
    r"reference_line_stable_pair|reference_stable_edge|reference_stable_of"
    r")",
    re.IGNORECASE,
)

# Anonymous-namespace / internal-linkage symbols inside an ISA TU (safe because not shared)
ANON_SYM_RE = re.compile(r"(?:\?A0x[0-9a-fA-F]+@|_GLOBAL__N_1|@eval_avx2@)")

# Explicit CPUID-guarded dispatchers allowed to call V3/V4 from BASE code
DISPATCHER_RE = re.compile(
    r"(?:"
    r"Searcher@(?:search|0)@?stello@@|6search8Searcher|"
    r"SearchEngine@(?:search|0)@?stello@@|6search12SearchEngine|"
    r"MidgameChild@search@stello@@|12MidgameChild|"
    r"EndgameChild@search@stello@@|12EndgameChild|"
    r"run_microbench|microbench|"
    r"TranspositionTable@search@stello@@|18TranspositionTable|zero_slots|"
    r"PatternSet@eval@stello@@|10PatternSet|"
    r"Direct@detail@eval@stello@@|6Direct|"
    r"@tests@stello@@|5tests|"
    r"stello_engine_"
    r")"
)
PEXT_CALLEE_RE = re.compile(r"sum_pext")
PEXT_CALLER_RE = re.compile(
    r"(?:EvalWeights@eval@stello@@|11EvalWeights|PatternSet@eval@stello@@|10PatternSet|Direct@detail@eval@stello@@|\?\$Kernel@\$0A@|KernelILNS_3cpu7CpuTierE0E)"
)
RUN_KERNEL_RE = re.compile(r"run_kernel")
SPLIT_CALLEE_RE = re.compile(r"\?\$split@|5splitI")
ROOT_CALLER_RE = re.compile(r"(?:search_root|solve_root)")
RIP_COMMENT_ADDR_RE = re.compile(r"#\s*0x([0-9a-fA-F]+)")
# Windows SDK <wchar.h> inline wmem* helpers explicitly guard AVX2 with _Avx2WmemEnabledWeakValue.
WMEM_CRT_INLINE_RE = re.compile(r"^(?:wmemcmp|wmemcpy|wmemmove|wmemchr|wmemset)$")


def classify_symbol(sym: MapSymbol) -> str:
    """Returns one of: 'V4', 'V3', 'CRT_DISPATCH', 'BASE'."""
    name = sym.name
    obj_l = sym.obj.lower()

    if CRT_LIB_RE.search(obj_l):
        return "CRT_DISPATCH"

    # Explicit V4 symbol names (including lambdas / std::stable_sort instantiated on Kernel<V4>)
    if V4_SYM_RE.search(name):
        return "V4"

    # Internal-linkage helpers living strictly inside search_v4 / bits_avx512_tests objects
    if ("search_v4" in obj_l or "bits_avx512_tests" in obj_l) and ANON_SYM_RE.search(name):
        return "V4"

    # Explicit V3 / BMI2 symbol names
    if V3_SYM_RE.search(name):
        return "V3"

    # Internal-linkage helpers living strictly inside search_v3 / patterns_bmi2 / bits_avx2_tests objects
    if ("search_v3" in obj_l or "patterns_bmi2" in obj_l or "bits_avx2_tests" in obj_l) and ANON_SYM_RE.search(name):
        return "V3"

    return "BASE"


def find_objdump(explicit: Optional[str]) -> str:
    if explicit and os.path.exists(explicit):
        return explicit
    p = shutil.which("llvm-objdump")
    if p:
        return p
    win_default = r"C:\Program Files\LLVM\bin\llvm-objdump.exe"
    if os.path.exists(win_default):
        return win_default
    raise RuntimeError("Could not locate llvm-objdump (pass --objdump or add LLVM/bin to PATH)")


def disassemble(objdump: str, binary: str) -> List[Tuple[int, List[str], str, str]]:
    """Returns list of (addr, hex_bytes, asm, section_or_sym_header)."""
    proc = subprocess.run(
        [objdump, "-d", binary],
        capture_output=True,
        text=True,
        check=True,
    )
    insns: List[Tuple[int, List[str], str, str]] = []
    cur_hdr = "<unknown>"
    for line in proc.stdout.splitlines():
        ms = SYM_HDR_RE.match(line)
        if ms:
            cur_hdr = ms.group(2)
            continue
        mi = INSN_RE.match(line)
        if mi:
            addr = int(mi.group(1), 16)
            raw_bytes = mi.group(2).split()
            asm = mi.group(3).strip()
            insns.append((addr, raw_bytes, asm, cur_hdr))
    return insns


def audit_with_map(
    binary: str,
    map_path: str,
    mode: str,
    objdump: str,
    call_site_report: bool,
) -> bool:
    syms, isa_flag_addrs = parse_map_file(map_path)
    starts = [s.addr for s in syms]
    insns = disassemble(objdump, binary)

    def sym_for(addr: int) -> Optional[MapSymbol]:
        idx = bisect.bisect_right(starts, addr) - 1
        if idx >= 0 and addr < syms[idx].end:
            return syms[idx]
        return None

    # Pre-scan: identify functions that explicitly check MSVC's runtime __isa_available / __isa_enabled
    # global (used by MSVC 19.44 for std::popcount and runtime-dispatched auto-vectorized loops).
    sym_checks_msvc_isa: Dict[int, bool] = {}
    if isa_flag_addrs:
        for addr, _, asm, _ in insns:
            mc = RIP_COMMENT_ADDR_RE.search(asm)
            if mc and int(mc.group(1), 16) in isa_flag_addrs:
                s = sym_for(addr)
                if s is not None:
                    sym_checks_msvc_isa[s.addr] = True

    zmm_hits: List[Tuple[int, str, str, str]] = []
    avx512_leaks: Dict[str, List[Tuple[int, str, str]]] = {}
    avx_bmi_leaks: Dict[str, List[Tuple[int, str, str]]] = {}
    bad_edges: Dict[Tuple[str, str], int] = {}

    v4_funcs_with_avx512 = set()
    v3_funcs_with_avx = set()
    crt_funcs_with_avx = set()
    msvc_isa_guarded_funcs = set()
    sym_has_avx512: Dict[int, bool] = {}
    sym_has_avx_bmi: Dict[int, bool] = {}

    # Pass 1: classify every instruction and record which symbols actually contain AVX-512 / AVX-BMI instructions.
    for addr, raw_bytes, asm, _ in insns:
        is_zmm, is_avx512, is_avx_bmi = classify_instruction(raw_bytes, asm)
        sym = sym_for(addr)
        tier = classify_symbol(sym) if sym else "BASE"
        sname = sym.name if sym else f"<unmapped@0x{addr:x}>"
        sobj = sym.obj if sym else "<unmapped>"
        is_msvc_isa_guarded = (sym is not None and sym_checks_msvc_isa.get(sym.addr, False))
        # MSVC's runtime __isa_available check only ever guards non-VEX popcnt/SSE4.2 or EVEX loop bodies
        # in baseline TUs; never excuse VEX (0xC4/0xC5) leaked from an /arch:AVX2 TU!
        first_byte = next((b.lower() for b in raw_bytes if b.lower() not in PRE_VEX_PREFIXES), "")
        is_vex = first_byte in ("c4", "c5")

        if is_zmm:
            zmm_hits.append((addr, sname, sobj, asm))

        if sym is not None:
            if is_avx512:
                sym_has_avx512[sym.addr] = True
            if is_avx_bmi:
                sym_has_avx_bmi[sym.addr] = True

        if mode in ("portable", "avx2-native"):
            if is_avx512:
                if tier == "V4":
                    v4_funcs_with_avx512.add(sname)
                elif tier == "CRT_DISPATCH":
                    crt_funcs_with_avx.add(sname)
                elif tier == "BASE" and is_msvc_isa_guarded:
                    msvc_isa_guarded_funcs.add(sname)
                else:
                    avx512_leaks.setdefault(f"{sname} [{sobj}]", []).append((addr, asm, tier))

        if mode == "portable":
            if is_avx_bmi and not is_avx512:
                if tier == "V4":
                    pass
                elif tier == "V3":
                    v3_funcs_with_avx.add(sname)
                elif tier == "CRT_DISPATCH":
                    crt_funcs_with_avx.add(sname)
                elif tier == "BASE" and is_msvc_isa_guarded and (not is_vex or WMEM_CRT_INLINE_RE.match(sname)):
                    msvc_isa_guarded_funcs.add(sname)
                else:
                    avx_bmi_leaks.setdefault(f"{sname} [{sobj}]", []).append((addr, asm, tier))

    # Pass 2: static call-graph containment check (only flag edges targeting functions that actually
    # contain restricted ISA instructions, avoiding false positives from ICF-folded pure-SSE2 destructors).
    if mode in ("portable", "avx2-native"):
        for addr, _, asm, _ in insns:
            mb = BRANCH_TGT_RE.match(asm)
            if not mb:
                continue
            sym = sym_for(addr)
            if sym is None:
                continue
            tgt_addr = int(mb.group(1), 16)
            tgt_sym = sym_for(tgt_addr)
            if tgt_sym is None or tgt_sym.addr == sym.addr:
                continue
            tier = classify_symbol(sym)
            tgt_tier = classify_symbol(tgt_sym)
            if tgt_tier == "V4" and sym_has_avx512.get(tgt_sym.addr, False) and tier != "V4":
                if tier == "BASE" and (
                    DISPATCHER_RE.search(sym.name)
                    or (sym.name == "main" and RUN_KERNEL_RE.search(tgt_sym.name))
                    or (ROOT_CALLER_RE.search(sym.name) and SPLIT_CALLEE_RE.search(tgt_sym.name))
                ):
                    continue
                key = (f"{sym.name} ({tier})", f"{tgt_sym.name} ({tgt_tier})")
                bad_edges[key] = bad_edges.get(key, 0) + 1
            elif mode == "portable" and tgt_tier == "V3" and sym_has_avx_bmi.get(tgt_sym.addr, False) and tier == "BASE":
                if DISPATCHER_RE.search(sym.name):
                    continue
                if sym.name == "main" and RUN_KERNEL_RE.search(tgt_sym.name):
                    continue
                if ROOT_CALLER_RE.search(sym.name) and SPLIT_CALLEE_RE.search(tgt_sym.name):
                    continue
                if PEXT_CALLEE_RE.search(tgt_sym.name) and PEXT_CALLER_RE.search(sym.name):
                    continue
                key = (f"{sym.name} ({tier})", f"{tgt_sym.name} ({tgt_tier})")
                bad_edges[key] = bad_edges.get(key, 0) + 1

    ok = (len(zmm_hits) == 0) and (len(avx512_leaks) == 0) and (len(avx_bmi_leaks) == 0) and (len(bad_edges) == 0)
    status = "PASS" if ok else "FAIL"
    print(
        f"[{status}] {binary} (mode={mode}, syms={len(syms)}, insns={len(insns)}): "
        f"zmm={len(zmm_hits)}, avx512_leaks={len(avx512_leaks)}, "
        f"avx_bmi_leaks={len(avx_bmi_leaks)}, illegal_edges={len(bad_edges)} "
        f"(v4_avx512_funcs={len(v4_funcs_with_avx512)}, v3_avx_funcs={len(v3_funcs_with_avx)}, "
        f"crt_dispatch_avx_funcs={len(crt_funcs_with_avx)}, msvc_isa_guarded={len(msvc_isa_guarded_funcs)})"
    )

    if zmm_hits:
        print("  ZMM VIOLATIONS:")
        for addr, sname, sobj, asm in zmm_hits[:10]:
            print(f"    0x{addr:x} {sname} [{sobj}]: {asm}")

    if avx512_leaks:
        print("  AVX-512 / EVEX / GFNI LEAKS OUTSIDE V4:")
        for k, hits in sorted(avx512_leaks.items())[:20]:
            print(f"    {k} ({len(hits)} insns, tier={hits[0][2]}): e.g. 0x{hits[0][0]:x} {hits[0][1]}")

    if avx_bmi_leaks:
        print("  AVX / AVX2 / BMI / SSE4.2 LEAKS OUTSIDE V3/V4/BMI2/CRT:")
        for k, hits in sorted(avx_bmi_leaks.items())[:20]:
            print(f"    {k} ({len(hits)} insns, tier={hits[0][2]}): e.g. 0x{hits[0][0]:x} {hits[0][1]}")

    if bad_edges:
        print("  ILLEGAL CROSS-TIER CALL/JMP EDGES:")
        for (src, dst), cnt in sorted(bad_edges.items())[:20]:
            print(f"    {src} -> {dst} ({cnt}x)")

    if call_site_report:
        _print_call_site_report(insns, syms)

    return ok


def _print_call_site_report(
    insns: List[Tuple[int, List[str], str, str]],
    syms: Optional[List[MapSymbol]],
) -> None:
    """Prints the 3da3be8-style function call-site report (works with or without a map file)."""
    funcs: List[List[Tuple[int, List[str], str, str]]] = []
    cur: List[Tuple[int, List[str], str, str]] = []
    for item in insns:
        addr, raw_bytes, asm, hdr = item
        if asm.startswith("int3") or (asm.startswith("nop") and cur and cur[-1][2].startswith("ret")):
            if cur:
                funcs.append(cur)
                cur = []
            continue
        if cur and hdr != cur[-1][3]:
            funcs.append(cur)
            cur = []
        cur.append(item)
    if cur:
        funcs.append(cur)

    starts = [s.addr for s in syms] if syms else []

    def name_of(addr: int) -> str:
        if not syms:
            return f"0x{addr:x}"
        idx = bisect.bisect_right(starts, addr) - 1
        if idx >= 0 and addr < syms[idx].end:
            return f"{syms[idx].name} [{classify_symbol(syms[idx])}]"
        return f"0x{addr:x}"

    func_by_start = {f[0][0]: i for i, f in enumerate(funcs)}
    f_zmm = [0] * len(funcs)
    f_512 = [0] * len(funcs)
    f_avx = [0] * len(funcs)
    callers: List[List[int]] = [[] for _ in range(len(funcs))]

    for i, f in enumerate(funcs):
        for addr, raw_bytes, asm, _ in f:
            z, a512, abmi = classify_instruction(raw_bytes, asm)
            if z:
                f_zmm[i] += 1
            if a512:
                f_512[i] += 1
            if abmi:
                f_avx[i] += 1
            mb = BRANCH_TGT_RE.match(asm)
            if mb:
                tgt = int(mb.group(1), 16)
                if tgt in func_by_start and func_by_start[tgt] != i:
                    callers[func_by_start[tgt]].append(i)

    print(
        f"  Call-site report: funcs={len(funcs)}, zmm={sum(f_zmm)}, "
        f"avx512_funcs={sum(1 for x in f_512 if x > 0)}, "
        f"avx_bmi_only_funcs={sum(1 for i in range(len(funcs)) if f_avx[i] > 0 and f_512[i] == 0)}"
    )
    rows = []
    for i in range(len(funcs)):
        if f_512[i] > 0:
            non512 = [c for c in callers[i] if f_512[c] == 0]
            if non512:
                rows.append((len(non512), len(callers[i]), funcs[i][0][0], len(funcs[i]), f_512[i]))
    rows.sort(reverse=True)
    print(f"  AVX-512 funcs called from functions with 0 AVX-512 insns: {len(rows)}")
    for nc, tc, start, n_ins, n512 in rows[:15]:
        print(f"    0x{start:x} ({n_ins} insns, {n512} avx512) non512_callers={nc}/{tc} -> {name_of(start)}")


def audit_no_map(binary: str, objdump: str) -> bool:
    insns = disassemble(objdump, binary)
    zmm = sum(1 for _, rb, asm, _ in insns if classify_instruction(rb, asm)[0])
    print(f"[NO-MAP REPORT] {binary}: insns={len(insns)}, zmm={zmm}")
    _print_call_site_report(insns, None)
    return zmm == 0


def parse_target_spec(spec: str) -> Tuple[str, Optional[str]]:
    # Format: <binary>:<map> or just <binary>. The binary may have no extension (Linux); a colon at
    # index 1 belongs to a Windows drive letter (C:\...).
    pos = spec.find(":", 2)
    if pos == -1:
        return spec, None
    return spec[:pos], spec[pos + 1 :]


def main(argv: Sequence[str]) -> int:
    ap = argparse.ArgumentParser(description="Audit x86-64 ISA containment and zmm=0.")
    ap.add_argument("--binary", help="Single binary to audit")
    ap.add_argument("--map", help="Linker .map file for --binary")
    ap.add_argument(
        "--target",
        action="append",
        default=[],
        help="Target spec '<binary>:<map>' (repeatable)",
    )
    ap.add_argument(
        "--mode",
        choices=("portable", "avx2-native", "zmm-only"),
        default="portable",
        help="Containment enforcement mode",
    )
    ap.add_argument("--objdump", help="Path to llvm-objdump")
    ap.add_argument("--no-map", action="store_true", help="Run map-free zmm + call-site report")
    ap.add_argument("--call-site-report", action="store_true", help="Also print call-site summary")
    args = ap.parse_args(argv)

    objdump = find_objdump(args.objdump)

    targets: List[Tuple[str, Optional[str]]] = []
    if args.binary:
        m = None if args.no_map else (args.map or (args.binary + ".map"))
        targets.append((args.binary, m))
    for spec in args.target:
        b, m = parse_target_spec(spec)
        if args.no_map:
            m = None
        elif m is None:
            m = b + ".map"
        targets.append((b, m))

    if not targets:
        ap.error("Provide --binary or at least one --target")

    all_ok = True
    for binary, map_path in targets:
        if not os.path.exists(binary):
            print(f"[FAIL] Binary not found: {binary}", file=sys.stderr)
            all_ok = False
            continue
        if args.no_map or map_path is None:
            ok = audit_no_map(binary, objdump)
        else:
            if not os.path.exists(map_path):
                print(f"[FAIL] Map file not found: {map_path}", file=sys.stderr)
                all_ok = False
                continue
            ok = audit_with_map(binary, map_path, args.mode, objdump, args.call_site_report)
        all_ok = all_ok and ok

    return 0 if all_ok else 1


if __name__ == "__main__":
    sys.exit(main(sys.argv[1:]))
