#!/usr/bin/env python3
"""Schema, per-instance attestation, signature, and complete-set comparator for ctl01-capture-v1 JSON."""

from __future__ import annotations

import argparse
import json
import re
import sys
from pathlib import Path

REQUIRED_TOP_KEYS = {
    "schema_version",
    "run_id",
    "path",
    "driver",
    "host",
    "binary",
    "configuration",
    "attestation",
    "pass",
    "rows",
}

REQUIRED_CONFIG_KEYS = {
    "canonical",
    "path",
    "eval_mode",
    "eval_path",
    "eval_bytes_length",
    "eval_sha256",
    "eval_identity_note",
    "hash_bits",
    "threads",
    "selective",
    "probcut_percent",
    "ybwc",
    "state",
    "progress_callbacks",
    "probes_during_pass",
}

REQUIRED_ATTESTATION_KEYS = {
    "requested_isa",
    "effective_isa",
    "isa_match",
    "isa_attestation_source",
    "cpu_flags",
    "requested_threads",
    "effective_threads",
    "pool_workers_spawned",
    "tt_hash_bits",
    "tt_payload_bytes",
    "large_pages_supported",
    "large_pages_after_create",
    "large_pages_after_pass",
    "large_pages_trial_probe_used",
    "os_threads_before_create",
    "os_threads_after_create",
    "os_threads_after_pass",
    "private_bytes_before_create",
    "private_bytes_after_create",
    "private_bytes_after_pass",
    "working_set_bytes_after_create",
    "working_set_bytes_after_pass",
    "peak_working_set_bytes",
    "wasm_linear_memory_bytes_before_init",
    "wasm_linear_memory_bytes_after_init",
    "wasm_linear_memory_bytes_after_pass",
}

REQUIRED_PASS_KEYS = {
    "suite",
    "case_count",
    "completed_count",
    "eligible_for_parity_count",
    "started_utc",
    "finished_utc",
    "outer_elapsed_ns",
    "outer_elapsed_ms",
    "sum_case_outer_elapsed_ns",
    "sum_engine_elapsed_ns",
    "total_nodes",
    "total_evaluations",
    "input_digests",
}

REQUIRED_ROW_KEYS = {
    "key",
    "execution_order",
    "completion_status",
    "eligible_for_parity",
    "id",
    "empties",
    "move",
    "score",
    "kind",
    "depth",
    "nodes",
    "evaluations",
    "outer_elapsed_ns",
    "engine_elapsed_ns",
}

VALID_COMPLETION = {
    "completed",
    "interrupted_move_now",
    "cancelled",
    "error_no_legal_only_move",
}

VALID_EVAL_MODES = {"file", "embedded"}
VALID_KINDS = {"Heuristic", "Exact", "WinLossDraw", "None"}
X86_64_ISAS = {"portable", "v3", "v4"}
FIXED_PATH_TO_ISA = {
    "portable": "portable",
    "v3": "v3",
    "v4": "v4",
    "wasm-st": "wasm-simd128",
    "wasm-mt1": "wasm-simd128",
}
AUTO_ISA_PATHS = {"managed-ffi", "bx-ffi"}

SHA256_RE = re.compile(r"^[0-9A-Fa-f]{64}$")
MOVE_SQUARE_RE = re.compile(r"^[a-h][1-8]$")
DEPTH_LIMIT_RE = re.compile(r"^depth=([0-9]+)$")

FINAL_FIELDS = ("id", "move", "score", "kind", "depth", "nodes", "evaluations")


def _is_int(value: object) -> bool:
    return isinstance(value, int) and not isinstance(value, bool)


def load_json(path: Path) -> dict:
    with path.open("r", encoding="utf-8") as fh:
        data = json.load(fh)
    if not isinstance(data, dict):
        raise ValueError(f"{path}: root must be a JSON object")
    return data


def validate_doc(
    doc: dict,
    *,
    expect_count: int | None = None,
    expect_path: str | None = None,
    expect_eval_sha256: str | None = None,
    expect_isa: str | None = None,
    expect_large_pages: bool | None = None,
    expect_all_eligible: bool = False,
) -> list[str]:
    errs: list[str] = []

    missing_top = REQUIRED_TOP_KEYS - doc.keys()
    if missing_top:
        return [f"Missing top-level keys: {sorted(missing_top)}"]

    if doc["schema_version"] != "ctl01-capture-v1":
        errs.append(f"Invalid schema_version: {doc['schema_version']!r}")

    cfg = doc["configuration"]
    att = doc["attestation"]
    ps = doc["pass"]
    rows = doc["rows"]

    for name, obj, req in (
        ("configuration", cfg, REQUIRED_CONFIG_KEYS),
        ("attestation", att, REQUIRED_ATTESTATION_KEYS),
        ("pass", ps, REQUIRED_PASS_KEYS),
    ):
        missing = req - obj.keys()
        if missing:
            errs.append(f"Missing {name} keys: {sorted(missing)}")

    if cfg.get("progress_callbacks") is not False:
        errs.append("configuration.progress_callbacks must be false")
    if cfg.get("probes_during_pass") is not False:
        errs.append("configuration.probes_during_pass must be false")
    if att.get("large_pages_trial_probe_used") is not False:
        errs.append("attestation.large_pages_trial_probe_used must be false")
    if att.get("isa_match") is not True:
        errs.append("attestation.isa_match must be true")

    # Path and ISA consistency (closes F11b, F11c)
    doc_path = doc.get("path")
    if cfg.get("path") != doc_path:
        errs.append(f"Path mismatch: top-level path={doc_path!r} != configuration.path={cfg.get('path')!r}")

    req_isa = att.get("requested_isa")
    eff_isa = att.get("effective_isa")
    if not isinstance(req_isa, str) or not req_isa:
        errs.append(f"Invalid attestation.requested_isa: {req_isa!r}")
    if not isinstance(eff_isa, str) or not eff_isa:
        errs.append(f"Invalid attestation.effective_isa: {eff_isa!r}")
    if isinstance(req_isa, str) and isinstance(eff_isa, str) and req_isa != "auto" and req_isa != eff_isa:
        errs.append(f"ISA mismatch: requested_isa={req_isa!r} != effective_isa={eff_isa!r}")

    if doc_path in FIXED_PATH_TO_ISA:
        expected_path_isa = FIXED_PATH_TO_ISA[doc_path]
        if eff_isa != expected_path_isa:
            errs.append(
                f"Path-to-ISA mismatch: path={doc_path!r} requires effective_isa={expected_path_isa!r}, got {eff_isa!r}"
            )
        if req_isa != expected_path_isa:
            errs.append(
                f"Path-to-ISA mismatch: path={doc_path!r} requires requested_isa={expected_path_isa!r}, got {req_isa!r}"
            )
    elif doc_path in AUTO_ISA_PATHS:
        if eff_isa not in X86_64_ISAS:
            errs.append(
                f"Path-to-ISA mismatch: path={doc_path!r} requires effective_isa in {sorted(X86_64_ISAS)}, got {eff_isa!r}"
            )
        if req_isa != "auto" and req_isa != eff_isa:
            errs.append(
                f"Path-to-ISA mismatch: path={doc_path!r} requires requested_isa='auto' or {eff_isa!r}, got {req_isa!r}"
            )
    else:
        errs.append(f"Unknown capture path: {doc_path!r}")

    # Eval mode and digest integrity (closes F12a, F12b, F12c)
    eval_mode = cfg.get("eval_mode")
    eval_sha = cfg.get("eval_sha256")
    canonical = cfg.get("canonical")
    if not isinstance(canonical, str) or not canonical:
        errs.append(f"Invalid configuration.canonical: {canonical!r}")
        eval_tokens: list[str] = []
    else:
        eval_tokens = [tok for tok in canonical.split(";") if tok.startswith("eval=")]

    if eval_mode not in VALID_EVAL_MODES:
        errs.append(f"Invalid configuration.eval_mode: {eval_mode!r} (expected one of {sorted(VALID_EVAL_MODES)})")
    elif eval_mode == "file":
        if not isinstance(eval_sha, str) or not SHA256_RE.fullmatch(eval_sha):
            errs.append(f"eval_mode='file' requires a 64-hex eval_sha256, got {eval_sha!r}")
        else:
            expected_eval_tok = f"eval=file:{eval_sha.upper()}"
            if (
                len(eval_tokens) != 1
                or not eval_tokens[0].startswith("eval=file:")
                or eval_tokens[0][len("eval=file:"):].upper() != eval_sha.upper()
            ):
                errs.append(
                    f"configuration.canonical eval token mismatch: expected {expected_eval_tok!r}, got {eval_tokens!r}"
                )
    elif eval_mode == "embedded":
        if eval_sha is None:
            if len(eval_tokens) != 1 or eval_tokens[0] != "eval=embedded:embedded_in_attested_binary":
                errs.append(
                    "eval_mode='embedded' with null eval_sha256 requires canonical token "
                    f"'eval=embedded:embedded_in_attested_binary', got {eval_tokens!r}"
                )
        elif isinstance(eval_sha, str) and SHA256_RE.fullmatch(eval_sha):
            expected_eval_tok = f"eval=embedded:{eval_sha.upper()}"
            if (
                len(eval_tokens) != 1
                or not eval_tokens[0].startswith("eval=embedded:")
                or eval_tokens[0][len("eval=embedded:"):].upper() != eval_sha.upper()
            ):
                errs.append(
                    f"configuration.canonical eval token mismatch for embedded mode: "
                    f"expected {expected_eval_tok!r}, got {eval_tokens!r}"
                )
        else:
            errs.append(f"eval_mode='embedded' requires eval_sha256 to be null or 64-hex, got {eval_sha!r}")

    # TT hash_bits & payload consistency (closes F15b, F15c)
    cfg_hb = cfg.get("hash_bits")
    hb = att.get("tt_hash_bits")
    if not _is_int(cfg_hb) or cfg_hb < 0:
        errs.append(f"Invalid configuration.hash_bits: {cfg_hb!r}")
    if not _is_int(hb) or hb < 0:
        errs.append(f"Invalid attestation.tt_hash_bits: {hb!r}")
    elif _is_int(cfg_hb) and hb != cfg_hb:
        errs.append(f"TT hash_bits mismatch: attestation.tt_hash_bits={hb} != configuration.hash_bits={cfg_hb}")

    expected_tt = (1 << hb) * 64 if (_is_int(hb) and hb >= 0) else None
    tt_payload = att.get("tt_payload_bytes")
    if expected_tt is None or not _is_int(tt_payload) or tt_payload != expected_tt:
        errs.append(f"TT payload mismatch: tt_hash_bits={hb}, tt_payload_bytes={tt_payload}")

    # Thread & worker pool consistency (closes F15d, F15e)
    cfg_threads = cfg.get("threads")
    req_threads = att.get("requested_threads")
    eff_threads = att.get("effective_threads")
    pool_workers = att.get("pool_workers_spawned")
    if not _is_int(cfg_threads) or cfg_threads < 1:
        errs.append(f"Invalid configuration.threads: {cfg_threads!r}")
    if not _is_int(req_threads) or req_threads < 1:
        errs.append(f"Invalid attestation.requested_threads: {req_threads!r}")
    elif _is_int(cfg_threads) and req_threads != cfg_threads:
        errs.append(
            f"Thread count mismatch: attestation.requested_threads={req_threads} != configuration.threads={cfg_threads}"
        )
    if not _is_int(eff_threads) or eff_threads < 1:
        errs.append(f"Invalid attestation.effective_threads: {eff_threads!r}")
    elif _is_int(req_threads) and eff_threads != req_threads:
        errs.append(
            f"Thread count mismatch: attestation.effective_threads={eff_threads} != requested_threads={req_threads}"
        )

    if _is_int(eff_threads) and eff_threads >= 1:
        expected_pool = max(1, eff_threads - 1) if doc_path == "wasm-mt1" else (eff_threads - 1)
        if not _is_int(pool_workers) or pool_workers != expected_pool:
            errs.append(
                f"Worker pool mismatch: path={doc_path!r} effective_threads={eff_threads} "
                f"expects pool_workers_spawned={expected_pool}, got {pool_workers!r}"
            )
    elif not _is_int(pool_workers) or pool_workers < 0:
        errs.append(f"Invalid attestation.pool_workers_spawned: {pool_workers!r}")

    # Unconditional large-page policy stability (closes F15a)
    lp_create = att.get("large_pages_after_create")
    lp_pass = att.get("large_pages_after_pass")
    if not isinstance(lp_create, bool):
        errs.append(f"Invalid attestation.large_pages_after_create: {lp_create!r}")
    if not isinstance(lp_pass, bool):
        errs.append(f"Invalid attestation.large_pages_after_pass: {lp_pass!r}")
    if isinstance(lp_create, bool) and isinstance(lp_pass, bool) and lp_create != lp_pass:
        errs.append(
            f"Large-page policy drift: large_pages_after_create={lp_create} != large_pages_after_pass={lp_pass}"
        )

    if expect_path is not None and doc["path"] != expect_path:
        errs.append(f"Expected path={expect_path!r}, got {doc['path']!r}")
    if expect_eval_sha256 is not None:
        actual = cfg.get("eval_sha256")
        if actual is None or actual.upper() != expect_eval_sha256.upper():
            errs.append(f"Expected eval_sha256={expect_eval_sha256.upper()}, got {actual!r}")
    if expect_isa is not None and att.get("effective_isa") != expect_isa:
        errs.append(f"Expected effective_isa={expect_isa!r}, got {att.get('effective_isa')!r}")
    if expect_large_pages is not None:
        if att.get("large_pages_after_create") is not expect_large_pages:
            errs.append(
                f"Expected large_pages_after_create={expect_large_pages}, got {att.get('large_pages_after_create')!r}"
            )
        if att.get("large_pages_after_pass") is not expect_large_pages:
            errs.append(
                f"Expected large_pages_after_pass={expect_large_pages}, got {att.get('large_pages_after_pass')!r}"
            )

    if not isinstance(rows, list):
        errs.append("rows must be a list")
        return errs

    if ps.get("case_count") != len(rows):
        errs.append(f"pass.case_count ({ps.get('case_count')}) != len(rows) ({len(rows)})")
    if expect_count is not None and len(rows) != expect_count:
        errs.append(f"Expected {expect_count} rows, got {len(rows)}")
    if not isinstance(ps.get("outer_elapsed_ns"), (int, float)) or ps["outer_elapsed_ns"] < 0:
        errs.append(f"Invalid pass.outer_elapsed_ns: {ps.get('outer_elapsed_ns')!r}")

    seen_keys: set[tuple[str, str, str, str]] = set()
    completed = 0
    eligible = 0
    sum_nodes = 0
    sum_evals = 0

    for idx, row in enumerate(rows, start=1):
        if not isinstance(row, dict):
            errs.append(f"Row {idx} must be a JSON object")
            continue
        missing = REQUIRED_ROW_KEYS - row.keys()
        if missing:
            errs.append(f"Row {idx} missing keys: {sorted(missing)}")
            continue
        extra_row_keys = row.keys() - REQUIRED_ROW_KEYS
        if extra_row_keys:
            errs.append(f"Row {idx} has unexpected extra keys: {sorted(extra_row_keys)}")
        if row["execution_order"] != idx:
            errs.append(f"Row {idx} execution_order={row['execution_order']} (expected {idx})")
        k = row["key"]
        if not isinstance(k, dict) or set(k.keys()) != {"file", "id", "limit", "configuration"}:
            errs.append(f"Row {idx} has malformed key object: {k!r}")
            continue
        if row["id"] != k["id"]:
            errs.append(f"Row {idx} id ({row['id']!r}) != key.id ({k['id']!r})")
        if k["configuration"] != cfg["canonical"]:
            errs.append(f"Row {idx} key.configuration does not match top-level configuration.canonical")
        kt = (k["file"], k["id"], k["limit"], k["configuration"])
        if kt in seen_keys:
            errs.append(f"Duplicate row key: {kt}")
        seen_keys.add(kt)

        status = row["completion_status"]
        if status not in VALID_COMPLETION:
            errs.append(f"Row {idx} invalid completion_status: {status!r}")
        if status == "completed":
            completed += 1
            if row["eligible_for_parity"] is not True:
                errs.append(f"Row {idx} completed but eligible_for_parity != true")
        else:
            if row["eligible_for_parity"] is not False:
                errs.append(f"Row {idx} status={status} must have eligible_for_parity == false")
        if row["eligible_for_parity"] is True:
            eligible += 1
        elif expect_all_eligible:
            errs.append(f"Row {idx} ({k['file']} {k['id']} {k['limit']}) not eligible_for_parity (status={status})")

        kind = row["kind"]
        if kind not in VALID_KINDS:
            errs.append(f"Row {idx} invalid kind: {kind!r} (expected one of {sorted(VALID_KINDS)})")

        mv = row["move"]
        if not isinstance(mv, str):
            errs.append(f"Row {idx} move must be a string, got {mv!r}")
        elif mv == "":
            if kind != "None" and status == "completed":
                errs.append(f"Row {idx} empty move not allowed for completed row with kind={kind!r}")
        elif mv != "pass" and not MOVE_SQUARE_RE.fullmatch(mv):
            errs.append(f"Row {idx} invalid move encoding: {mv!r}")

        score = row["score"]
        if not _is_int(score):
            errs.append(f"Row {idx} score must be an integer, got {score!r}")
        elif kind == "Exact" and not (-64 <= score <= 64):
            errs.append(f"Row {idx} Exact score out of [-64, 64]: {score}")
        elif kind == "WinLossDraw" and not (-64 <= score <= 64):
            errs.append(f"Row {idx} WinLossDraw score out of [-64, 64]: {score}")

        empties = row["empties"]
        if not _is_int(empties) or not (0 <= empties <= 64):
            errs.append(f"Row {idx} invalid empties: {empties!r}")

        depth = row["depth"]
        if not _is_int(depth) or depth < 0:
            errs.append(f"Row {idx} invalid depth: {depth!r}")
        elif status == "completed" and isinstance(k["limit"], str) and k["limit"].startswith("depth="):
            m = DEPTH_LIMIT_RE.fullmatch(k["limit"])
            if not m:
                errs.append(f"Row {idx} malformed depth limit: {k['limit']!r}")
            elif kind == "Heuristic":
                limit_depth = int(m.group(1))
                if depth != limit_depth:
                    errs.append(f"Row {idx} Heuristic depth ({depth}) != key.limit depth ({limit_depth})")

        if not isinstance(row["outer_elapsed_ns"], (int, float)) or isinstance(row["outer_elapsed_ns"], bool) or row["outer_elapsed_ns"] < 0:
            errs.append(f"Row {idx} negative/invalid outer_elapsed_ns: {row['outer_elapsed_ns']!r}")
        if not isinstance(row["engine_elapsed_ns"], (int, float)) or isinstance(row["engine_elapsed_ns"], bool) or row["engine_elapsed_ns"] < 0:
            errs.append(f"Row {idx} negative/invalid engine_elapsed_ns: {row['engine_elapsed_ns']!r}")

        nodes = row["nodes"]
        evals = row["evaluations"]
        if not _is_int(nodes) or nodes < 0:
            errs.append(f"Row {idx} invalid nodes: {nodes!r}")
        else:
            sum_nodes += nodes
        if not _is_int(evals) or evals < 0:
            errs.append(f"Row {idx} invalid evaluations: {evals!r}")
        else:
            sum_evals += evals

    if ps.get("completed_count") != completed:
        errs.append(f"pass.completed_count ({ps.get('completed_count')}) != actual ({completed})")
    if ps.get("eligible_for_parity_count") != eligible:
        errs.append(f"pass.eligible_for_parity_count ({ps.get('eligible_for_parity_count')}) != actual ({eligible})")
    if ps.get("total_nodes") != sum_nodes:
        errs.append(f"pass.total_nodes ({ps.get('total_nodes')}) != actual ({sum_nodes})")
    if ps.get("total_evaluations") != sum_evals:
        errs.append(f"pass.total_evaluations ({ps.get('total_evaluations')}) != actual ({sum_evals})")

    return errs


def cmd_validate(args: argparse.Namespace) -> int:
    doc = load_json(Path(args.capture))
    lp = None
    if args.expect_large_pages is not None:
        lp = args.expect_large_pages == "true"
    errs = validate_doc(
        doc,
        expect_count=args.expect_count,
        expect_path=args.expect_path,
        expect_eval_sha256=args.expect_eval_sha256,
        expect_isa=args.expect_isa,
        expect_large_pages=lp,
        expect_all_eligible=args.expect_all_eligible,
    )
    if errs:
        for e in errs:
            print(f"FAIL: {e}", file=sys.stderr)
        return 1
    ps = doc["pass"]
    att = doc["attestation"]
    print(
        f"OK validate: path={doc['path']} rows={len(doc['rows'])} "
        f"eligible={ps['eligible_for_parity_count']} isa={att['effective_isa']} "
        f"threads={att['effective_threads']} tt={att['tt_payload_bytes']}B "
        f"lp={att['large_pages_after_create']}/{att['large_pages_after_pass']} "
        f"nodes={ps['total_nodes']} evals={ps['total_evaluations']} "
        f"outer_ms={ps['outer_elapsed_ms']}"
    )
    return 0


def cmd_check_signatures(args: argparse.Namespace) -> int:
    doc = load_json(Path(args.capture))
    errs = validate_doc(doc, expect_all_eligible=True)
    if errs:
        for e in errs:
            print(f"FAIL: {e}", file=sys.stderr)
        return 1

    expected: dict[tuple[str, str, str], tuple[str, int, str, int, int]] = {}
    with Path(args.signatures).open("r", encoding="utf-8") as fh:
        for line_no, raw in enumerate(fh, start=1):
            line = raw.strip()
            if not line or line.startswith("#"):
                continue
            parts = line.split()
            if len(parts) != 8:
                print(f"FAIL: signatures line {line_no} malformed: {line!r}", file=sys.stderr)
                return 1
            key = (parts[0], parts[1], parts[2])
            if key in expected:
                print(f"FAIL: duplicate signature key {key}", file=sys.stderr)
                return 1
            expected[key] = (parts[3], int(parts[4]), parts[5], int(parts[6]), int(parts[7]))

    if not expected:
        print("FAIL: signatures file contains zero rows", file=sys.stderr)
        return 1

    actual: dict[tuple[str, str, str], dict] = {}
    for row in doc["rows"]:
        k = row["key"]
        key = (k["file"], k["id"], k["limit"])
        if key in actual:
            print(f"FAIL: duplicate capture key {key}", file=sys.stderr)
            return 1
        actual[key] = row

    overlap = expected.keys() & actual.keys()
    if not overlap:
        print("FAIL: zero overlap between capture and signatures", file=sys.stderr)
        return 1

    missing = sorted(expected.keys() - actual.keys())
    extra = sorted(actual.keys() - expected.keys())
    mismatches: list[str] = []
    for key in sorted(overlap):
        emv, escore, ekind, edepth, enodes = expected[key]
        r = actual[key]
        if (r["move"], r["score"], r["kind"], r["depth"], r["nodes"]) != (emv, escore, ekind, edepth, enodes):
            mismatches.append(
                f"{key}: expected {(emv, escore, ekind, edepth, enodes)} "
                f"got {(r['move'], r['score'], r['kind'], r['depth'], r['nodes'])}"
            )

    if missing or extra or mismatches:
        if missing:
            print(f"FAIL: missing {len(missing)} keys (first 5): {missing[:5]}", file=sys.stderr)
        if extra:
            print(f"FAIL: extra {len(extra)} keys (first 5): {extra[:5]}", file=sys.stderr)
        for m in mismatches[:20]:
            print(f"FAIL: mismatch {m}", file=sys.stderr)
        return 1

    ps = doc["pass"]
    print(
        f"OK check-signatures: {len(expected)}/{len(expected)} exact match "
        f"(nodes={ps['total_nodes']}, evals={ps['total_evaluations']}, outer_ms={ps['outer_elapsed_ms']})"
    )
    return 0


def cmd_compare(args: argparse.Namespace) -> int:
    left_doc = load_json(Path(args.left))
    right_doc = load_json(Path(args.right))
    for label, doc in (("left", left_doc), ("right", right_doc)):
        errs = validate_doc(doc, expect_all_eligible=True)
        if errs:
            for e in errs:
                print(f"FAIL ({label}): {e}", file=sys.stderr)
            return 1

    lcfg, latt = left_doc["configuration"], left_doc["attestation"]
    rcfg, ratt = right_doc["configuration"], right_doc["attestation"]
    cmp_errs: list[str] = []

    l_mode, r_mode = lcfg["eval_mode"], rcfg["eval_mode"]
    l_sha = lcfg["eval_sha256"].upper() if isinstance(lcfg["eval_sha256"], str) else None
    r_sha = rcfg["eval_sha256"].upper() if isinstance(rcfg["eval_sha256"], str) else None

    if not args.allow_mixed_eval_mode:
        if l_mode != r_mode:
            cmp_errs.append(
                f"eval_mode mismatch: left={l_mode!r} right={r_mode!r} "
                "(pass --allow-mixed-eval-mode for deliberate file-vs-embedded comparisons)"
            )
        if l_sha != r_sha:
            cmp_errs.append(f"eval_sha256 mismatch: left={l_sha!r} right={r_sha!r}")
    else:
        if l_sha is not None and r_sha is not None and l_sha != r_sha:
            cmp_errs.append(
                f"eval_sha256 mismatch under --allow-mixed-eval-mode: left={l_sha!r} right={r_sha!r}"
            )

    for label_name, lv, rv in (
        ("tt_hash_bits", latt["tt_hash_bits"], ratt["tt_hash_bits"]),
        ("effective_threads", latt["effective_threads"], ratt["effective_threads"]),
        ("selective", lcfg["selective"], rcfg["selective"]),
        ("probcut_percent", lcfg["probcut_percent"], rcfg["probcut_percent"]),
        ("ybwc", lcfg["ybwc"], rcfg["ybwc"]),
        ("state", lcfg["state"], rcfg["state"]),
    ):
        if lv != rv:
            cmp_errs.append(f"Configuration mismatch on {label_name}: left={lv!r} right={rv!r}")

    if cmp_errs:
        for e in cmp_errs:
            print(f"FAIL: {e}", file=sys.stderr)
        return 1

    def index_rows(doc: dict, label: str) -> dict[tuple[str, str, str], dict] | None:
        idx: dict[tuple[str, str, str], dict] = {}
        for row in doc["rows"]:
            k = row["key"]
            key = (k["file"], k["id"], k["limit"])
            if key in idx:
                print(f"FAIL ({label}): duplicate key {key}", file=sys.stderr)
                return None
            idx[key] = row
        return idx

    left = index_rows(left_doc, "left")
    right = index_rows(right_doc, "right")
    if left is None or right is None:
        return 1

    overlap = left.keys() & right.keys()
    if not overlap:
        print("FAIL: zero overlap between left and right captures", file=sys.stderr)
        return 1

    extra_right = sorted(right.keys() - left.keys())
    missing_right = sorted(left.keys() - right.keys()) if not args.subset_right else []
    mismatches: list[str] = []
    for key in sorted(overlap):
        lv = tuple(left[key][f] for f in FINAL_FIELDS)
        rv = tuple(right[key][f] for f in FINAL_FIELDS)
        if lv != rv:
            mismatches.append(f"{key}: left={lv} right={rv}")

    if missing_right or extra_right or mismatches:
        if missing_right:
            print(f"FAIL: missing in right ({len(missing_right)}): {missing_right[:5]}", file=sys.stderr)
        if extra_right:
            print(f"FAIL: extra in right ({len(extra_right)}): {extra_right[:5]}", file=sys.stderr)
        for m in mismatches[:20]:
            print(f"FAIL: mismatch {m}", file=sys.stderr)
        return 1

    mode = "subset-right" if args.subset_right else "complete-set"
    print(
        f"OK compare ({mode}): {len(overlap)}/{len(right)} exact match across all 7 fields "
        f"{list(FINAL_FIELDS)}"
    )
    return 0


def main() -> int:
    parser = argparse.ArgumentParser(description="CTL-01 capture validator and comparator")
    sub = parser.add_subparsers(dest="cmd", required=True)

    p_val = sub.add_parser("validate")
    p_val.add_argument("capture")
    p_val.add_argument("--expect-count", type=int)
    p_val.add_argument("--expect-path")
    p_val.add_argument("--expect-eval-sha256")
    p_val.add_argument("--expect-isa")
    p_val.add_argument("--expect-large-pages", choices=["true", "false"])
    p_val.add_argument("--expect-all-eligible", action="store_true")
    p_val.set_defaults(func=cmd_validate)

    p_sig = sub.add_parser("check-signatures")
    p_sig.add_argument("capture")
    p_sig.add_argument("signatures")
    p_sig.set_defaults(func=cmd_check_signatures)

    p_cmp = sub.add_parser("compare")
    p_cmp.add_argument("left")
    p_cmp.add_argument("right")
    p_cmp.add_argument("--subset-right", action="store_true")
    p_cmp.add_argument("--allow-mixed-eval-mode", action="store_true")
    p_cmp.set_defaults(func=cmd_compare)

    args = parser.parse_args()
    try:
        return args.func(args)
    except (json.JSONDecodeError, ValueError) as exc:
        print(f"FAIL: {type(exc).__name__}: {exc}", file=sys.stderr)
        return 1


if __name__ == "__main__":
    raise SystemExit(main())
