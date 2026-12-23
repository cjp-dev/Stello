#!/usr/bin/env python3
"""Tests for cmake/check_isa_containment.py: target paths, map formats and tier names (no binary needed)."""

import os
import sys
import tempfile
import unittest

sys.dont_write_bytecode = True
sys.path.insert(0, os.path.join(os.path.dirname(os.path.abspath(__file__)), "..", "cmake"))
import check_isa_containment as isa  # noqa: E402

V4_NAME = "_ZN6stello6search6KernelILNS_3cpu7CpuTierE2EE8end_deepEv"
V3_NAME = "_ZN6stello6search6KernelILNS_3cpu7CpuTierE1EE8end_deepEv"
BASE_NAME = "_ZN6stello6search6KernelILNS_3cpu7CpuTierE0EE8end_deepEv"


def lld_map(*names):
    lines = ["             VMA              LMA     Size Align Out     In      Symbol",
             "            1000             1000      300    16 .text",
             "            1000             1000      300    16         stello_engine.lto.o:(.text)"]
    lines += [f"            {0x1000 + 0x100 * i:x}             {0x1000 + 0x100 * i:x}      100     1                 {name}"
              for i, name in enumerate(names)]
    return "\n".join(lines) + "\n"


class TargetSpecTests(unittest.TestCase):
    def test_splits_binary_and_map(self):
        for binary in ("/b/stello-cpp", "/b/stello_tests", "/b/libstello_engine.so",
                       r"C:\b\stello_engine.dll", "C:/b/stello-cpp.exe"):
            self.assertEqual((binary, binary + ".map"), isa.parse_target_spec(f"{binary}:{binary}.map"))

    def test_binary_only(self):
        for binary in ("/b/stello-cpp", r"C:\b\stello_engine.dll"):
            self.assertEqual((binary, None), isa.parse_target_spec(binary))


class MapTests(unittest.TestCase):
    def parse(self, text):
        with tempfile.TemporaryDirectory() as folder:
            path = os.path.join(folder, "x.map")
            with open(path, "w", encoding="utf-8") as f:
                f.write(text)
            return isa.parse_map_file(path)[0]

    def test_linux_map_gives_each_tier(self):
        symbols = self.parse(lld_map(V4_NAME, V3_NAME, BASE_NAME))
        self.assertEqual(["V4", "V3", "BASE"], [isa.classify_symbol(s) for s in symbols])

    def test_demangled_map_is_rejected(self):
        with self.assertRaisesRegex(RuntimeError, "no-demangle"):
            self.parse(lld_map("stello::search::Kernel<(stello::cpu::CpuTier)2>::end_deep()"))

    def test_shared_helper_is_baseline_even_in_the_v4_object(self):
        symbol = isa.MapSymbol(0x1000, 0x1100, "_ZN6stello7endgame4bits11legal_movesEmm", "search_v4.cpp.o")
        self.assertEqual("BASE", isa.classify_symbol(symbol))


class InstructionTests(unittest.TestCase):
    def test_classifies_by_encoding(self):
        # (zmm, AVX-512, AVX or newer)
        self.assertEqual((False, False, False), isa.classify_instruction(["66", "0f", "ef", "c0"], "pxor %xmm0, %xmm0"))
        self.assertEqual((False, False, True), isa.classify_instruction(["c5", "fd", "ef", "c0"], "vpxor %ymm0, %ymm0, %ymm0"))
        self.assertEqual((False, True, True), isa.classify_instruction(["62", "f3"], "vpternlogq $0xfe, %ymm2, %ymm1, %ymm0"))
        self.assertEqual((True, True, True), isa.classify_instruction(["62", "f1"], "vpxorq %zmm0, %zmm0, %zmm0"))


if __name__ == "__main__":
    unittest.main()
