// Canonical ctl01-capture-v1 capture driver for WASM ST and WASM MT1 under Node.
// Usage:
//   node Stello.Cpp/tests/wasm/capture.mjs --path wasm-st|wasm-mt1 [--pkg <dir>]
//     --eval-mode file|embedded [--eval <file>] [--suite r06-par|custom]
//     [--midgame <file>] [--ffo <file>] [--cases <tsv>] [--hash-bits 19]
//     [--threads 1] [--state cold|retained] [--run-id <id>] --out <file.json>
import { createHash } from 'node:crypto';
import { existsSync, mkdirSync, readFileSync, writeFileSync } from 'node:fs';
import os from 'node:os';
import { basename, dirname, resolve } from 'node:path';
import { fileURLToPath, pathToFileURL } from 'node:url';
import { Worker } from 'node:worker_threads';

const SCHEMA_VERSION = 'ctl01-capture-v1';
const TT_SLOT_BYTES = 64;
const KINDS = ['None', 'Heuristic', 'WinLossDraw', 'Exact', 'Book'];
const repository = fileURLToPath(new URL('../../../', import.meta.url));

function fail(msg) {
    process.stderr.write(`${msg}\n`);
    process.exit(1);
}

function parseArgs(argv) {
    const allowed = new Set([
        'path', 'pkg', 'eval-mode', 'eval',
        'suite', 'midgame', 'ffo', 'cases',
        'hash-bits', 'threads', 'state', 'run-id', 'out',
    ]);
    const opts = new Map();
    for (let i = 0; i < argv.length; i++) {
        const arg = argv[i];
        if (!arg.startsWith('--')) {
            fail(`Unexpected positional argument: ${arg}`);
        }
        const name = arg.slice(2);
        if (!allowed.has(name)) {
            fail(`Unknown option --${name}.`);
        }
        if (i + 1 >= argv.length) {
            fail(`--${name} needs one value.`);
        }
        opts.set(name, argv[++i]);
    }
    return opts;
}

function parseIntRange(opts, name, defVal, minVal, maxVal) {
    if (!opts.has(name)) {
        return defVal;
    }
    const raw = opts.get(name);
    if (!/^\d+$/.test(raw)) {
        fail(`--${name} must be a whole number from ${minVal} to ${maxVal}.`);
    }
    const v = Number(raw);
    if (!Number.isSafeInteger(v) || v < minVal || v > maxVal) {
        fail(`--${name} must be a whole number from ${minVal} to ${maxVal}.`);
    }
    return v;
}

function sha256Upper(buf) {
    return createHash('sha256').update(buf).digest('hex').toUpperCase();
}

function squareName(sq) {
    return sq < 0 ? 'pass' : String.fromCharCode(97 + (sq % 8)) + (Math.floor(sq / 8) + 1);
}

function boardEmpties(black, white) {
    let occ = black | white;
    let count = 0;
    while (occ !== 0n) {
        occ &= occ - 1n;
        count++;
    }
    return 64 - count;
}

function parseBoard(squares) {
    if (squares.length !== 64) {
        fail(`Board must be 64 characters, got ${squares.length}.`);
    }
    let black = 0n;
    let white = 0n;
    for (let i = 0; i < 64; i++) {
        const c = squares[i];
        if (c === 'X' || c === 'x') black |= 1n << BigInt(i);
        else if (c === 'O' || c === 'o') white |= 1n << BigInt(i);
        else if (c !== '-' && c !== '.') fail(`Invalid board char '${c}'.`);
    }
    return { black, white };
}

function loadBenchmarkFile(filePath, fileLabel) {
    const raw = readFileSync(filePath);
    const text = raw.toString('utf8');
    const items = [];
    for (const line of text.split(/\r?\n/)) {
        const trimmed = line.trim();
        if (trimmed === '' || trimmed.startsWith('#')) continue;
        const [id, squares, side] = trimmed.split(';')[0].trim().split(/\s+/);
        if (!id || !squares || !side) fail(`${filePath}: malformed line '${line}'.`);
        const { black, white } = parseBoard(squares);
        const player = (side === 'X' || side === 'x') ? 0 : (side === 'O' || side === 'o') ? 1 : fail(`${filePath}: bad side '${side}'.`);
        items.push({ fileLabel, id, black, white, player });
    }
    return { digest: sha256Upper(raw), items };
}

function loadCustomTsv(filePath) {
    const raw = readFileSync(filePath);
    const text = raw.toString('utf8');
    const cases = [];
    const lines = text.split(/\r?\n/);
    for (let idx = 0; idx < lines.length; idx++) {
        const line = lines[idx];
        const trimmed = line.trim();
        if (trimmed === '' || trimmed.startsWith('#')) continue;
        const cols = line.split('\t');
        if (cols.length < 5 || cols.length > 7) {
            fail(`${filePath}:${idx + 1}: expected 5 to 7 tab-separated columns.`);
        }
        const { black, white } = parseBoard(cols[2]);
        const player = (cols[3] === 'X' || cols[3] === 'x') ? 0 : (cols[3] === 'O' || cols[3] === 'o') ? 1 : fail(`${filePath}:${idx + 1}: side must be X or O.`);
        let mode;
        let depth = 0;
        let limitText;
        if (cols[4] === 'solve') {
            mode = 3;
            limitText = 'solve';
        } else if (cols[4].startsWith('depth=') && /^\d+$/.test(cols[4].slice(6))) {
            depth = Number(cols[4].slice(6));
            if (depth < 1 || depth > 60) fail(`${filePath}:${idx + 1}: depth must be 1..60.`);
            mode = 0;
            limitText = `depth=${depth}`;
        } else {
            fail(`${filePath}:${idx + 1}: limit must be 'solve' or 'depth=<1..60>'.`);
        }
        if (cols.length >= 6 && cols[5] !== '' && cols[5] !== '-') {
            fail(`${filePath}:${idx + 1}: WASM protocol does not support only_moves masks.`);
        }
        let stopMode = 'none';
        if (cols.length >= 7 && cols[6] !== '' && cols[6] !== 'none') {
            if (cols[6] === 'move_now_immediate' || cols[6] === 'cancel_immediate') {
                stopMode = cols[6];
            } else {
                fail(`${filePath}:${idx + 1}: unknown stop_mode '${cols[6]}'.`);
            }
        }
        cases.push({ fileLabel: cols[0], id: cols[1], black, white, player, mode, depth, limitText, stopMode });
    }
    if (cases.length === 0) fail(`${filePath}: no cases found.`);
    return { digest: sha256Upper(raw), cases };
}

function buildRequest(cc, hashBits, threads) {
    return `{"Black":${cc.black},"White":${cc.white},"Player":${cc.player},"Mode":${cc.mode},"Depth":${cc.depth},` +
        `"TimeTicks":0,"UseOpeningBook":false,"HashBits":${hashBits},"Threads":${threads}}`;
}

function normalizeHostArch() {
    switch (process.arch) {
        case 'x64': return 'x86_64';
        case 'arm64': return 'arm64';
        default: return process.arch;
    }
}

function normalizeHostOs() {
    switch (process.platform) {
        case 'win32': return 'windows';
        case 'darwin': return 'macos';
        case 'linux': return 'linux';
        default: return process.platform;
    }
}

async function main() {
    const opts = parseArgs(process.argv.slice(2));
    const pathName = opts.get('path');
    if (pathName !== 'wasm-st' && pathName !== 'wasm-mt1') {
        fail("--path is required and must be 'wasm-st' or 'wasm-mt1'.");
    }

    const evalMode = opts.get('eval-mode');
    if (evalMode !== 'file' && evalMode !== 'embedded') {
        fail("--eval-mode is required and must be 'file' or 'embedded'.");
    }
    const evalPathArg = opts.get('eval');
    if (evalPathArg !== undefined && evalPathArg.toLowerCase() === 'default') {
        fail('--eval default is forbidden in attested capture; use --eval-mode embedded or an explicit immutable file path.');
    }
    const evalIsFile = evalMode === 'file';
    if (evalIsFile && !evalPathArg) {
        fail('--eval <path> is required when --eval-mode file.');
    }
    if (!evalIsFile && evalPathArg !== undefined) {
        fail('--eval must not be supplied when --eval-mode embedded.');
    }

    const outPath = opts.get('out');
    if (!outPath) {
        fail('--out <file.json> is required.');
    }
    const runId = opts.get('run-id') ?? `capture-${pathName}`;
    const hashBits = parseIntRange(opts, 'hash-bits', 19, 10, 26);
    const threads = parseIntRange(opts, 'threads', 1, 1, 256);
    const state = opts.get('state') ?? 'cold';
    if (state !== 'cold' && state !== 'retained') {
        fail("--state must be 'cold' or 'retained'.");
    }
    const coldState = state === 'cold';
    const suite = opts.get('suite') ?? 'r06-par';
    if (suite !== 'r06-par' && suite !== 'custom') {
        fail("--suite must be 'r06-par' or 'custom'.");
    }

    const defaultPkg = pathName === 'wasm-st'
        ? `${repository}Stello.Net/Stello.Web/wwwroot/engine`
        : `${repository}Stello.Net/Stello.Web/wwwroot/engine-mt`;
    const pkgDir = resolve(opts.get('pkg') ?? defaultPkg);
    const wasmPath = resolve(pkgDir, 'stello_wasm_bg.wasm');
    const jsPath = resolve(pkgDir, 'stello_wasm.js');
    if (!existsSync(wasmPath) || !existsSync(jsPath)) {
        fail(`WASM package incomplete in ${pkgDir}.`);
    }

    // Load cases & hash inputs.
    const cases = [];
    const inputDigests = {};
    if (suite === 'r06-par') {
        const midPath = resolve(opts.get('midgame') ?? `${repository}Stello.Net/tools/Stello.Benchmark/Data/midgame.txt`);
        const ffoPath = resolve(opts.get('ffo') ?? `${repository}Stello.Net/tools/Stello.Benchmark/Data/ffo-40-59.txt`);
        const mid = loadBenchmarkFile(midPath, 'midgame.txt');
        const ffo = loadBenchmarkFile(ffoPath, 'ffo-40-59.txt');
        inputDigests[basename(midPath)] = mid.digest;
        inputDigests[basename(ffoPath)] = ffo.digest;
        for (const p of mid.items) {
            cases.push({ ...p, mode: 0, depth: 10, limitText: 'depth=10', stopMode: 'none' });
        }
        for (const p of ffo.items) {
            const num = Number(p.id);
            if (!Number.isInteger(num) || (num >= 40 && num <= 44)) {
                cases.push({ ...p, mode: 3, depth: 0, limitText: 'solve', stopMode: 'none' });
            }
        }
    } else {
        const casesArg = opts.get('cases');
        if (!casesArg) fail('--cases <tsv> is required when --suite custom.');
        const casesPath = resolve(casesArg);
        const loaded = loadCustomTsv(casesPath);
        inputDigests[basename(casesPath)] = loaded.digest;
        cases.push(...loaded.cases);
    }

    // Load & hash evaluator bytes if file mode.
    let evalBytes = null;
    let evalAbsPath = null;
    let evalBytesLength = null;
    let evalSha256 = null;
    let evalIdentityNote;
    if (evalIsFile) {
        evalAbsPath = resolve(evalPathArg);
        const buf = readFileSync(evalAbsPath);
        evalBytes = new Uint8Array(buf);
        evalBytesLength = evalBytes.length;
        evalSha256 = sha256Upper(buf);
        evalIdentityNote = 'explicit_file_bytes_hashed_and_loaded';
    } else {
        evalIdentityNote = 'embedded_in_attested_binary';
    }

    const evalToken = evalIsFile ? `file:${evalSha256}` : 'embedded:embedded_in_attested_binary';
    const canonicalConfig =
        `path=${pathName};eval=${evalToken};hb=${hashBits};t=${threads};sel=on;mpc=100;ybwc=on;state=${state}`;

    // Hash WASM artifacts & instantiate module.
    const wasmBytes = readFileSync(wasmPath);
    const jsBytes = readFileSync(jsPath);
    const wasmSha256 = sha256Upper(wasmBytes);
    const jsSha256 = sha256Upper(jsBytes);
    const glueUrl = pathToFileURL(jsPath).href;
    const engine = await import(glueUrl);
    const module = new WebAssembly.Module(wasmBytes);
    const exports = engine.initSync({ module });
    const memory = exports.memory;

    const isThreaded = engine.threaded();
    if (pathName === 'wasm-st' && isThreaded) {
        fail(`Expected single-threaded WASM module for wasm-st, but threaded() === true (${wasmPath}).`);
    }
    if (pathName === 'wasm-mt1' && !isThreaded) {
        fail(`Expected threaded WASM module for wasm-mt1, but threaded() === false (${wasmPath}).`);
    }

    const workers = [];
    try {
        const expectedPoolWorkers = pathName === 'wasm-mt1' ? Math.max(1, threads - 1) : 0;
        for (let i = 0; i < expectedPoolWorkers; i++) {
            const w = new Worker(new URL('./pool-worker.mjs', import.meta.url), {
                workerData: { module, memory, glue: glueUrl },
            });
            workers.push(w);
        }
        if (expectedPoolWorkers > 0) {
            const deadline = Date.now() + 10_000;
            while (engine.idleThreads() < expectedPoolWorkers) {
                if (Date.now() > deadline) {
                    fail(`Timed out waiting for ${expectedPoolWorkers} WASM pool worker(s).`);
                }
                await new Promise(r => setTimeout(r, 5));
            }
        }
        const poolWorkersSpawned = engine.idleThreads();

        const memBeforeInit = memory.buffer.byteLength;
        const rssBeforeInit = process.memoryUsage().rss;
        engine.init(evalIsFile ? evalBytes : undefined, hashBits);
        const memAfterInit = memory.buffer.byteLength;
        const rssAfterInit = process.memoryUsage().rss;

        // Clean outer timed pass: zero progress callbacks, zero probes, zero stdout.
        const rows = [];
        let sumCaseOuterNs = 0n;
        let sumEngineNs = 0n;
        let totalNodes = 0n;
        let totalEvals = 0n;
        let completedCount = 0;
        let eligibleCount = 0;

        const startedUtc = new Date().toISOString().replace(/\.\d{3}Z$/, 'Z');
        const passT0 = process.hrtime.bigint();

        for (let i = 0; i < cases.length; i++) {
            const cc = cases[i];
            if (coldState && i > 0) {
                engine.init(evalIsFile ? evalBytes : undefined, hashBits);
            }
            const reqJson = buildRequest(cc, hashBits, threads);
            const stopCode = cc.stopMode === 'move_now_immediate' ? 1 : cc.stopMode === 'cancel_immediate' ? 2 : 0;
            const host = { progress() {}, signal: () => stopCode };

            let completionStatus;
            let eligible = false;
            let moveText = '';
            let score = 0;
            let kindText = 'None';
            let depth = 0;
            let nodes = 0;
            let evals = 0;
            let engineElapsedNs = 0n;

            const caseT0 = process.hrtime.bigint();
            try {
                const res = JSON.parse(engine.search(reqJson, host));
                if (cc.stopMode === 'move_now_immediate') {
                    completionStatus = 'interrupted_move_now';
                    eligible = false;
                } else {
                    completionStatus = 'completed';
                    eligible = true;
                    completedCount++;
                    eligibleCount++;
                }
                moveText = squareName(res.Square);
                score = res.Score;
                kindText = KINDS[res.Kind] ?? 'None';
                depth = res.Depth;
                nodes = res.Nodes;
                evals = res.Evaluations;
                engineElapsedNs = res.ElapsedTicks > 0 ? BigInt(res.ElapsedTicks) * 100n : 0n;
            } catch (err) {
                if (/cancelled/i.test(String(err))) {
                    completionStatus = 'cancelled';
                    eligible = false;
                } else {
                    throw err;
                }
            }
            const caseT1 = process.hrtime.bigint();
            const caseOuterNs = caseT1 >= caseT0 ? caseT1 - caseT0 : 0n;

            sumCaseOuterNs += caseOuterNs;
            sumEngineNs += engineElapsedNs;
            totalNodes += BigInt(nodes);
            totalEvals += BigInt(evals);

            rows.push({
                key: {
                    file: cc.fileLabel,
                    id: cc.id,
                    limit: cc.limitText,
                    configuration: canonicalConfig,
                },
                execution_order: i + 1,
                completion_status: completionStatus,
                eligible_for_parity: eligible,
                id: cc.id,
                empties: boardEmpties(cc.black, cc.white),
                move: moveText,
                score,
                kind: kindText,
                depth,
                nodes,
                evaluations: evals,
                outer_elapsed_ns: Number(caseOuterNs),
                engine_elapsed_ns: Number(engineElapsedNs),
            });
        }

        const passT1 = process.hrtime.bigint();
        const finishedUtc = new Date().toISOString().replace(/\.\d{3}Z$/, 'Z');
        const passOuterNs = passT1 >= passT0 ? passT1 - passT0 : 0n;

        const memAfterPass = memory.buffer.byteLength;
        const rssAfterPass = process.memoryUsage().rss;

        const doc = {
            schema_version: SCHEMA_VERSION,
            run_id: runId,
            path: pathName,
            driver: 'node wasm capture.mjs',
            host: {
                os: normalizeHostOs(),
                arch: normalizeHostArch(),
                logical_processors: os.cpus().length || 1,
            },
            binary: {
                path: wasmPath,
                sha256: wasmSha256,
                auxiliary_path: jsPath,
                auxiliary_sha256: jsSha256,
                engine_version: engine.version(),
                engine_version_code: null,
                abi_version: null,
            },
            configuration: {
                canonical: canonicalConfig,
                path: pathName,
                eval_mode: evalMode,
                eval_path: evalAbsPath,
                eval_bytes_length: evalBytesLength,
                eval_sha256: evalSha256,
                eval_identity_note: evalIdentityNote,
                hash_bits: hashBits,
                threads,
                selective: true,
                probcut_percent: 100,
                ybwc: true,
                state,
                progress_callbacks: false,
                probes_during_pass: false,
            },
            attestation: {
                requested_isa: 'wasm-simd128',
                effective_isa: 'wasm-simd128',
                isa_match: true,
                isa_attestation_source: 'wasm_module_build_target',
                cpu_flags: {
                    fast_pext: false,
                    sse42: false,
                    avx2_bmi2: false,
                    avx512_v4: false,
                    gfni: false,
                },
                requested_threads: threads,
                effective_threads: threads,
                pool_workers_spawned: poolWorkersSpawned,
                tt_hash_bits: hashBits,
                tt_payload_bytes: (2 ** hashBits) * TT_SLOT_BYTES,
                large_pages_supported: false,
                large_pages_after_create: false,
                large_pages_after_pass: false,
                large_pages_trial_probe_used: false,
                os_threads_before_create: null,
                os_threads_after_create: null,
                os_threads_after_pass: null,
                private_bytes_before_create: rssBeforeInit,
                private_bytes_after_create: rssAfterInit,
                private_bytes_after_pass: rssAfterPass,
                working_set_bytes_after_create: null,
                working_set_bytes_after_pass: null,
                peak_working_set_bytes: null,
                wasm_linear_memory_bytes_before_init: memBeforeInit,
                wasm_linear_memory_bytes_after_init: memAfterInit,
                wasm_linear_memory_bytes_after_pass: memAfterPass,
            },
            pass: {
                suite,
                case_count: rows.length,
                completed_count: completedCount,
                eligible_for_parity_count: eligibleCount,
                started_utc: startedUtc,
                finished_utc: finishedUtc,
                outer_elapsed_ns: Number(passOuterNs),
                outer_elapsed_ms: Number((Number(passOuterNs) / 1e6).toFixed(6)),
                sum_case_outer_elapsed_ns: Number(sumCaseOuterNs),
                sum_engine_elapsed_ns: Number(sumEngineNs),
                total_nodes: Number(totalNodes),
                total_evaluations: Number(totalEvals),
                input_digests: inputDigests,
            },
            rows,
        };

        const fullOut = resolve(outPath);
        mkdirSync(dirname(fullOut), { recursive: true });
        writeFileSync(fullOut, JSON.stringify(doc, null, 2) + '\n', 'utf8');
    } finally {
        await Promise.allSettled(workers.map(w => w.terminate()));
    }
}

await main();
