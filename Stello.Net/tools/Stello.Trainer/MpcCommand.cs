using System.Diagnostics;
using System.Globalization;
using System.Text;
using Stello.BookTool;
using Stello.Engine;
using Stello.Engine.Evaluation;
using Stello.Engine.Search;

namespace Stello.Trainer;

/// <summary>
/// mpc / mpc-end: Multi-ProbCut calibration data collection and fitting under the CTL-04 / join isolation contract.
/// Requires explicit <c>--split mpc</c>, <c>--family-manifest</c>, <c>--allowed-roles MPC_EXPOSED</c>, <c>--data</c>,
/// and <c>--out</c>; pairs every board with its exact original-index provenance record before filtering/striding;
/// supports disjoint <c>MPC_EXPOSED</c> fit/audit partitions; asserts <see cref="ScoreKind.Exact"/> in <c>mpc-end</c>;
/// accounts for censored and all-zero rows explicitly; and blocks unproved <c>--fit &lt;csv&gt;</c> calibration unless
/// full attested lineage, identity, index-equality, and censoring provenance is verified.
/// </summary>
internal static class MpcCommand
{
    private const int BucketDiscs = 4;
    private const int GameEnd = 32000;

    internal sealed record VerifiedMpcSamplingOptions(
        string DataDir,
        string OutputCsvPath,
        Split Split,
        string FamilyManifestPath,
        IReadOnlyList<FamilyRole> AllowedRoles,
        string? MpcPartitionPath,
        RestrictedStreamPurpose Purpose,
        string? MpcHalfLabel,
        string? ModelPath,
        string AttestationId,
        string CustodianId);

    public static int Run(string[] args) => Run(Options.Parse(args));

    internal static int AssertExactEndgameSolveResult(SearchResult result, int discs, string fileName, long originalIndex) =>
        MpcJoinVerification.AssertExactEndgameSolveResult(result, discs, fileName, originalIndex);

    internal static MpcCsvReadResult ReadValuesWithAccounting(string path, int firstSearched = 1) =>
        MpcJoinVerification.ReadValuesWithAccounting(path, firstSearched);

    internal static VerifiedMpcFitInput VerifyAttestedCsvForFit(
        string csvPath,
        string? proofPath,
        string expectedCommand,
        int firstSearched,
        FamilyPartitionManifest? cliManifest = null,
        MpcExposedPartition? cliPartition = null,
        string? cliHalf = null) =>
        MpcJoinVerification.VerifyAttestedCsvForFit(csvPath, proofPath, expectedCommand, firstSearched, cliManifest, cliPartition, cliHalf);

    internal static MpcJoinSelectionResult LoadVerifiedMpcPositions(
        string dataDir,
        Split split,
        int from,
        int to,
        int perDiscs,
        FamilyPartitionManifest? manifest,
        IReadOnlyCollection<FamilyRole>? allowedRoles,
        MpcExposedPartition? mpcPartition = null,
        RestrictedStreamPurpose purpose = RestrictedStreamPurpose.MpcExposedFit,
        IBlindExclusionService? exclusionService = null,
        string? expectedExclusionDigestSha256Hex = null,
        IReadOnlyDictionary<string, (string BinSha256, string ProvSha256)>? attestedShardDigests = null,
        bool requirePostPly8Only = true) =>
        MpcJoinVerification.LoadVerifiedMpcPositions(
            dataDir,
            split,
            from,
            to,
            perDiscs,
            manifest,
            allowedRoles,
            mpcPartition,
            purpose,
            exclusionService,
            expectedExclusionDigestSha256Hex,
            attestedShardDigests,
            requirePostPly8Only);

    internal static VerifiedMpcSamplingOptions ValidateSamplingOptions(string commandName, Options options, int from)
    {
        // Enforce CTL-04 access contract: rejects exclusion disabling, missing/test/non-mpc split,
        // missing manifest, missing/mixed/protected/non-MPC_EXPOSED roles.
        RestrictedReaderPolicy.ValidateCommandAccess(commandName, options);

        if (from < 12)
        {
            throw new StreamContractViolationException(
                StreamFaultCode.PrePly8Rejected,
                $"'{commandName}' rejects pre-ply-8 disc count --from {from} (must be >= 12).");
        }

        string? dataDir = options.Text("data");
        if (string.IsNullOrWhiteSpace(dataDir))
        {
            throw new StreamContractViolationException(
                StreamFaultCode.MixedOrImplicitReaderRejected,
                $"'{commandName}' requires explicit --data <folder> (implicit Training data/ default is forbidden).");
        }

        string? outputPath = options.Text("out");
        if (string.IsNullOrWhiteSpace(outputPath))
        {
            throw new StreamContractViolationException(
                StreamFaultCode.MixedOrImplicitReaderRejected,
                $"'{commandName}' requires explicit --out <file.csv> (implicit Training data/ output default is forbidden).");
        }

        string manifestPath = options.Text("family-manifest")!;
        string? mpcPartPath = options.Text("mpc-partition");
        string? mpcHalfRaw = options.Text("mpc-half");
        RestrictedStreamPurpose purpose = RestrictedStreamPurpose.MpcExposedFit;
        string? mpcHalfLabel = null;

        if (!string.IsNullOrWhiteSpace(mpcPartPath) || !string.IsNullOrWhiteSpace(mpcHalfRaw))
        {
            if (string.IsNullOrWhiteSpace(mpcPartPath) || string.IsNullOrWhiteSpace(mpcHalfRaw))
            {
                throw new StreamContractViolationException(
                    StreamFaultCode.DisjointPartitionViolation,
                    $"'{commandName}' requires BOTH --mpc-partition <file> and --mpc-half fit|audit together.");
            }

            switch (mpcHalfRaw.Trim().ToLowerInvariant())
            {
                case "fit":
                    purpose = RestrictedStreamPurpose.MpcExposedFit;
                    mpcHalfLabel = "Fit";
                    break;
                case "audit":
                    purpose = RestrictedStreamPurpose.MpcExposedAudit;
                    mpcHalfLabel = "Audit";
                    break;
                default:
                    throw new StreamContractViolationException(
                        StreamFaultCode.DisjointPartitionViolation,
                        $"'{commandName}' --mpc-half must be 'fit' or 'audit', got '{mpcHalfRaw}'.");
            }
        }

        string rolesArg = options.Text("allowed-roles")!;
        FamilyRole[] parsedRoles;
        try
        {
            parsedRoles = rolesArg
                .Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
                .Select(FamilyPartitionManifest.ParseRole)
                .ToArray();
        }
        catch (ArgumentException ex)
        {
            throw new StreamContractViolationException(StreamFaultCode.WrongRole, ex.Message);
        }

        FamilyRole validatedRole = RestrictedReaderPolicy.ValidateRoleRequest(purpose, parsedRoles);
        string attestationId = options.Text("attestation-id") ?? $"MPC-ATTEST-{DateTime.UtcNow:yyyyMMddHHmmss}";
        string custodianId = options.Text("custodian-id") ?? "CUSTODIAN-UNSPECIFIED";

        return new VerifiedMpcSamplingOptions(
            DataDir: dataDir,
            OutputCsvPath: outputPath,
            Split: Split.Mpc,
            FamilyManifestPath: manifestPath,
            AllowedRoles: [validatedRole],
            MpcPartitionPath: string.IsNullOrWhiteSpace(mpcPartPath) ? null : mpcPartPath,
            Purpose: purpose,
            MpcHalfLabel: mpcHalfLabel,
            ModelPath: options.Text("model"),
            AttestationId: attestationId,
            CustodianId: custodianId);
    }

    private static (string ResolvedPath, long SizeBytes, string Sha256Hex) DescribeModel(string? modelPath)
    {
        if (modelPath is null)
        {
            string defaultPath = Path.Combine(TrainerProgram.RepositoryFolder(), "Stello.Net", "Book", "stello-eval.bin");
            if (File.Exists(defaultPath))
            {
                return (defaultPath + " (default)", new FileInfo(defaultPath).Length, Provenance.FileSha256(defaultPath));
            }

            throw new StreamContractViolationException(
                StreamFaultCode.AttestationInvalid,
                "Cannot resolve explicit model bytes/SHA-256 for MPC attestation; supply --model <file>.");
        }

        string full = Path.GetFullPath(modelPath);
        if (!File.Exists(full))
        {
            throw new FileNotFoundException($"MPC evaluation model file not found: {full}", full);
        }

        return (full, new FileInfo(full).Length, Provenance.FileSha256(full));
    }

    private static VerifiedMpcFitInput VerifyFitFromCli(string commandName, Options options, string existingCsv, int firstSearched)
    {
        // Reject exclusion-disabling flags even on --fit.
        if (options.Text("exclude-splits") is { } es && es.Trim().ToLowerInvariant() is "off" or "false" or "0" or "none" or "disabled"
            || options.Text("disable-exclusions") is { } de && de.Trim().ToLowerInvariant() is "on" or "true" or "1"
            || options.Text("no-exclusions") is { } ne && ne.Trim().ToLowerInvariant() is "on" or "true" or "1")
        {
            throw new StreamContractViolationException(
                StreamFaultCode.ExclusionsDisabledOrMissing,
                $"Command '{commandName}' attempted to disable exclusions, which is forbidden.");
        }

        string? proofPath = options.Text("fit-proof");
        FamilyPartitionManifest? cliManifest = options.Text("family-manifest") is { } mfPath && !string.IsNullOrWhiteSpace(mfPath)
            ? FamilyPartitionManifest.Load(mfPath, requireComplete: true)
            : null;
        MpcExposedPartition? cliPartition = null;
        string? cliHalf = options.Text("mpc-half");
        if (options.Text("mpc-partition") is { } partPath && !string.IsNullOrWhiteSpace(partPath))
        {
            if (cliManifest is null)
            {
                throw new StreamContractViolationException(
                    StreamFaultCode.MixedOrImplicitReaderRejected,
                    $"'{commandName} --fit' with --mpc-partition also requires --family-manifest.");
            }

            cliPartition = MpcExposedPartitionFile.LoadVerified(partPath, cliManifest);
        }

        return MpcJoinVerification.VerifyAttestedCsvForFit(
            existingCsv,
            proofPath,
            commandName,
            firstSearched,
            cliManifest,
            cliPartition,
            cliHalf);
    }

    public static int Run(Options options)
    {
        options.Allow(
            "data", "from", "to", "per-discs", "max-depth", "workers", "out",
            "fit", "fit-proof", "model", "split", "family-manifest", "allowed-roles",
            "mpc-partition", "mpc-half", "attestation-id", "custodian-id",
            "exclude-splits", "disable-exclusions", "no-exclusions");
        int from = options.Number("from", 14, 8, 55);
        int to = options.Number("to", 52, from, 55);
        int perDiscs = options.Number("per-discs", 100, 1, 100_000);
        int maxDepth = options.Number("max-depth", 12, 1, 20);
        int workers = options.Number("workers", Environment.ProcessorCount, 1, 256);

        // --fit <csv>: BLOCKED unless full attested lineage/identity/index-equality/censoring proof verifies 100%.
        if (options.Text("fit") is { } existing)
        {
            VerifiedMpcFitInput verified = VerifyFitFromCli("mpc", options, existing, firstSearched: 1);
            Console.WriteLine(
                $"mpc --fit verified: written={verified.Csv.TotalDataRows:N0}, active_fit={verified.Csv.ActiveRows.Count:N0}, " +
                $"all_zero_searched={verified.Csv.AllZeroSearchedRows:N0}, censored={verified.Proof.TotalCensoredTimeoutRows:N0}, " +
                $"selected_indices_sha256={verified.Proof.SelectedIndicesDigestSha256Hex[..16]}.");
            Fit(verified.Csv.ActiveRows);
            return 0;
        }

        VerifiedMpcSamplingOptions req = ValidateSamplingOptions("mpc", options, from);
        FamilyPartitionManifest manifest = FamilyPartitionManifest.Load(req.FamilyManifestPath, requireComplete: true);
        MpcExposedPartition? mpcPartition = req.MpcPartitionPath is not null
            ? MpcExposedPartitionFile.LoadVerified(req.MpcPartitionPath, manifest)
            : null;
        var modelInfo = DescribeModel(req.ModelPath);

        MpcJoinSelectionResult selection = LoadVerifiedMpcPositions(
            req.DataDir,
            req.Split,
            from,
            to,
            perDiscs,
            manifest,
            req.AllowedRoles,
            mpcPartition,
            req.Purpose);

        IReadOnlyList<VerifiedMpcSelectionRow> positions = selection.SelectedRows;
        Console.WriteLine(
            $"mpc: model={modelInfo.ResolvedPath} ({modelInfo.SizeBytes:N0} B, sha256={modelInfo.Sha256Hex}), " +
            $"data={req.DataDir}, split=Split.{req.Split}, roles={selection.AllowedRoles}, " +
            $"half={selection.MpcPartitionHalf ?? "unpartitioned"}, index_equality_proven={selection.JoinProofVerified}");
        Console.WriteLine(
            $"mpc: scanned={selection.TotalRowsScanned:N0}, eligible={selection.TotalEligibleRows:N0}, " +
            $"sampled={positions.Count:N0} positions ({from}-{to} discs, depths 0-{maxDepth}, {workers} workers, " +
            $"selected_indices_sha256={selection.SelectedIndicesDigestSha256Hex[..16]}).");

        var values = new int[positions.Count][];
        var clock = Stopwatch.StartNew();
        int done = 0;
        EvalWeights weights = req.ModelPath is null ? TrainerProgram.DefaultEvaluation() : EvalWeights.Load(req.ModelPath);
        var options2 = SearchOptions.Default with { Selective = false, Pattern = req.ModelPath is null ? null : weights };
        Parallel.For(0, positions.Count, new ParallelOptions { MaxDegreeOfParallelism = workers },
            () => new SearchEngine(18, options2),
            (i, _, engine) =>
            {
                Sample sample = positions[i].Sample;
                int empties = 64 - sample.Discs;
                int depth = Math.Min(maxDepth, empties - 8);
                var row = new int[depth + 1];
                row[0] = weights.Evaluate(sample.Own, sample.Opponent) * 100 / weights.UnitsPerDisc;
                engine.ClearHash();
                engine.IterationDone = (d, score) =>
                {
                    if (d <= depth)
                    {
                        row[d] = score;
                    }
                };
                engine.Search(new Board(sample.Own, sample.Opponent), Player.Black, SearchLimits.FixedDepth(depth));
                values[i] = row;
                int finished = Interlocked.Increment(ref done);
                if (finished % 200 == 0)
                {
                    Console.WriteLine($"  {finished:N0}/{positions.Count:N0}, {clock.Elapsed:m\\:ss}");
                }

                return engine;
            },
            _ => { });

        int written = positions.Count;
        int allZeroSearched = 0;
        for (int i = 0; i < positions.Count; i++)
        {
            if (MpcJoinVerification.IsAllZeroSearchedSeries(values[i], firstSearched: 1))
            {
                allZeroSearched++;
            }
        }

        int activeFit = written - allZeroSearched;
        if (activeFit <= 0)
        {
            throw new StreamContractViolationException(
                StreamFaultCode.EmptyRequiredCell,
                $"mpc produced 0 active non-zero searched rows (written={written}, all_zero_searched={allZeroSearched}).");
        }

        var text = new StringBuilder();
        text.AppendLine(CultureInfo.InvariantCulture, $"# model={modelInfo.ResolvedPath} bytes={modelInfo.SizeBytes} sha256={modelInfo.Sha256Hex}");
        text.AppendLine(CultureInfo.InvariantCulture,
            $"# data={req.DataDir} split={req.Split} allowed_roles={selection.AllowedRoles} manifest_sha256={manifest.Sha256Hex} " +
            $"mpc_partition_sha256={selection.MpcPartitionSha256Hex ?? "none"} mpc_half={selection.MpcPartitionHalf ?? "none"} " +
            $"selected_indices_sha256={selection.SelectedIndicesDigestSha256Hex} index_equality_proven=true");
        text.AppendLine(CultureInfo.InvariantCulture,
            $"# eligible={selection.TotalEligibleRows} sampled={positions.Count} written={written} active_fit={activeFit} " +
            $"all_zero_searched={allZeroSearched} censored=0 non_exact_rejected=0 discs={from}-{to} max_depth={maxDepth}");
        text.Append("discs,values (1/100 disc) for depth 0, 1, ...\n");
        for (int i = 0; i < positions.Count; i++)
        {
            text.Append(positions[i].Discs).Append(',').AppendJoin(',', values[i]).Append('\n');
        }

        Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(req.OutputCsvPath))!);
        File.WriteAllText(req.OutputCsvPath, text.ToString());
        MpcJoinVerification.BuildAndSaveCsvLineageProof(
            req.OutputCsvPath,
            command: "mpc",
            req.AttestationId,
            req.CustodianId,
            modelInfo.ResolvedPath,
            modelInfo.SizeBytes,
            modelInfo.Sha256Hex,
            selection,
            maxDepth,
            solveSeconds: 0,
            writtenRows: written,
            activeFitRows: activeFit,
            allZeroSearchedRows: allZeroSearched,
            censoredTimeoutRows: 0,
            nonExactRejectedRows: 0);

        Console.WriteLine(
            $"Wrote {req.OutputCsvPath} (+ .proof.json) in {clock.Elapsed:m\\:ss}; " +
            $"written={written:N0}, active_fit={activeFit:N0}, all_zero_searched={allZeroSearched:N0}, censored=0.");

        VerifiedMpcFitInput verifiedOut = MpcJoinVerification.VerifyAttestedCsvForFit(
            req.OutputCsvPath,
            MpcJoinVerification.CompanionProofPath(req.OutputCsvPath),
            "mpc",
            firstSearched: 1,
            manifest,
            mpcPartition,
            req.MpcHalfLabel);
        Fit(verifiedOut.Csv.ActiveRows);
        return 0;
    }

    /// <summary>
    /// mpc-end: Multi-ProbCut calibration in the endgame solver. Positions from attested <c>MPC_EXPOSED</c> rows are
    /// solved with strict <see cref="ScoreKind.Exact"/> verification and searched without selectivity to every depth up
    /// to <c>--max-depth</c>; censored timeouts and all-zero searched rows are explicitly accounted in CSV and proof.
    /// </summary>
    public static int RunEnd(Options options)
    {
        options.Allow(
            "data", "from", "to", "per-discs", "max-depth", "workers", "out",
            "fit", "fit-proof", "solve-s", "model", "split", "family-manifest", "allowed-roles",
            "mpc-partition", "mpc-half", "attestation-id", "custodian-id",
            "exclude-splits", "disable-exclusions", "no-exclusions");
        int solveSeconds = options.Number("solve-s", 60, 1, 86_400);
        int from = options.Number("from", 38, 30, 50);
        int to = options.Number("to", 50, from, 50);
        int perDiscs = options.Number("per-discs", 100, 1, 100_000);
        int maxDepth = options.Number("max-depth", 10, 1, 20);
        int workers = options.Number("workers", Environment.ProcessorCount, 1, 256);

        if (options.Text("fit") is { } existing)
        {
            VerifiedMpcFitInput verified = VerifyFitFromCli("mpc-end", options, existing, firstSearched: 2);
            Console.WriteLine(
                $"mpc-end --fit verified: written={verified.Csv.TotalDataRows:N0}, active_fit={verified.Csv.ActiveRows.Count:N0}, " +
                $"all_zero_searched={verified.Csv.AllZeroSearchedRows:N0}, censored={verified.Proof.TotalCensoredTimeoutRows:N0}, " +
                $"non_exact_rejected={verified.Proof.TotalNonExactRejectedRows:N0}, " +
                $"selected_indices_sha256={verified.Proof.SelectedIndicesDigestSha256Hex[..16]}.");
            FitEnd(verified.Csv.ActiveRows);
            return 0;
        }

        VerifiedMpcSamplingOptions req = ValidateSamplingOptions("mpc-end", options, from);
        FamilyPartitionManifest manifest = FamilyPartitionManifest.Load(req.FamilyManifestPath, requireComplete: true);
        MpcExposedPartition? mpcPartition = req.MpcPartitionPath is not null
            ? MpcExposedPartitionFile.LoadVerified(req.MpcPartitionPath, manifest)
            : null;
        var modelInfo = DescribeModel(req.ModelPath);

        MpcJoinSelectionResult selection = LoadVerifiedMpcPositions(
            req.DataDir,
            req.Split,
            from,
            to,
            perDiscs,
            manifest,
            req.AllowedRoles,
            mpcPartition,
            req.Purpose);

        IReadOnlyList<VerifiedMpcSelectionRow> positions = selection.SelectedRows;
        Console.WriteLine(
            $"mpc-end: model={modelInfo.ResolvedPath} ({modelInfo.SizeBytes:N0} B, sha256={modelInfo.Sha256Hex}), " +
            $"data={req.DataDir}, split=Split.{req.Split}, roles={selection.AllowedRoles}, " +
            $"half={selection.MpcPartitionHalf ?? "unpartitioned"}, index_equality_proven={selection.JoinProofVerified}");
        Console.WriteLine(
            $"mpc-end: scanned={selection.TotalRowsScanned:N0}, eligible={selection.TotalEligibleRows:N0}, " +
            $"sampled={positions.Count:N0} positions ({from}-{to} discs, depths 0-{maxDepth} + strict Exact, {workers} workers, " +
            $"selected_indices_sha256={selection.SelectedIndicesDigestSha256Hex[..16]}).");

        var values = new int[]?[positions.Count];
        var clock = Stopwatch.StartNew();
        int done = 0;
        int censoredTimeout = 0;
        EvalWeights weights = req.ModelPath is null ? TrainerProgram.DefaultEvaluation() : EvalWeights.Load(req.ModelPath);
        var plain = SearchOptions.Default with { Selective = false, Pattern = req.ModelPath is null ? null : weights };

        // The slowest (fewest discs) first, so the workers finish together.
        int[] order = Enumerable.Range(0, positions.Count).OrderBy(i => positions[i].Discs).ToArray();
        try
        {
            Parallel.ForEach(order, new ParallelOptions { MaxDegreeOfParallelism = workers },
                () => new SearchEngine(20, plain),
                (i, _, engine) =>
                {
                    VerifiedMpcSelectionRow selected = positions[i];
                    Sample sample = selected.Sample;
                    int empties = 64 - sample.Discs;
                    int depth = Math.Min(maxDepth, empties - 8);
                    var row = new int[depth + 2];
                    var board = new Board(sample.Own, sample.Opponent);
                    row[1] = weights.Evaluate(sample.Own, sample.Opponent) * 100 / weights.UnitsPerDisc;
                    engine.ClearHash();
                    engine.IterationDone = (d, score) =>
                    {
                        if (d <= depth)
                        {
                            row[d + 1] = score;
                        }
                    };
                    engine.Search(board, Player.Black, SearchLimits.FixedDepth(depth));
                    engine.IterationDone = null;
                    engine.ClearHash();
                    // Positions exceeding solve-s are explicitly censored and counted; non-Exact solve results fail closed.
                    using var limit = new CancellationTokenSource(TimeSpan.FromSeconds(solveSeconds));
                    try
                    {
                        SearchResult exactResult = engine.Search(board, Player.Black, SearchLimits.Solve, cancellationToken: limit.Token);
                        row[0] = AssertExactEndgameSolveResult(exactResult, sample.Discs, selected.FileName, selected.SampleOriginalIndex);
                        values[i] = row;
                    }
                    catch (OperationCanceledException)
                    {
                        Interlocked.Increment(ref censoredTimeout);
                    }

                    int finished = Interlocked.Increment(ref done);
                    if (finished % 100 == 0)
                    {
                        Console.WriteLine($"  {finished:N0}/{positions.Count:N0}, {clock.Elapsed:h\\:mm\\:ss}");
                    }

                    return engine;
                },
                _ => { });
        }
        catch (AggregateException agg) when (agg.InnerExceptions.FirstOrDefault(e => e is StreamContractViolationException) is StreamContractViolationException contractEx)
        {
            throw contractEx;
        }

        int written = 0;
        int allZeroSearched = 0;
        for (int i = 0; i < positions.Count; i++)
        {
            if (values[i] is { } row)
            {
                written++;
                if (MpcJoinVerification.IsAllZeroSearchedSeries(row, firstSearched: 2))
                {
                    allZeroSearched++;
                }
            }
        }

        if (written + censoredTimeout != positions.Count)
        {
            throw new StreamContractViolationException(
                StreamFaultCode.UnaccountedRows,
                $"mpc-end row accounting error: written({written}) + censored({censoredTimeout}) != sampled({positions.Count}).");
        }

        int activeFit = written - allZeroSearched;
        if (activeFit <= 0)
        {
            throw new StreamContractViolationException(
                StreamFaultCode.EmptyRequiredCell,
                $"mpc-end produced 0 active non-zero searched rows (sampled={positions.Count}, written={written}, all_zero_searched={allZeroSearched}, censored={censoredTimeout}).");
        }

        var text = new StringBuilder();
        text.AppendLine(CultureInfo.InvariantCulture, $"# model={modelInfo.ResolvedPath} bytes={modelInfo.SizeBytes} sha256={modelInfo.Sha256Hex}");
        text.AppendLine(CultureInfo.InvariantCulture,
            $"# data={req.DataDir} split={req.Split} allowed_roles={selection.AllowedRoles} manifest_sha256={manifest.Sha256Hex} " +
            $"mpc_partition_sha256={selection.MpcPartitionSha256Hex ?? "none"} mpc_half={selection.MpcPartitionHalf ?? "none"} " +
            $"selected_indices_sha256={selection.SelectedIndicesDigestSha256Hex} index_equality_proven=true");
        text.AppendLine(CultureInfo.InvariantCulture,
            $"# eligible={selection.TotalEligibleRows} sampled={positions.Count} written={written} active_fit={activeFit} " +
            $"all_zero_searched={allZeroSearched} censored={censoredTimeout} non_exact_rejected=0 solve_s={solveSeconds} discs={from}-{to} max_depth={maxDepth}");
        text.Append("discs,exact (discs),values (1/100 disc) for depth 0, 1, ...\n");
        for (int i = 0; i < positions.Count; i++)
        {
            if (values[i] is { } row)
            {
                text.Append(positions[i].Discs).Append(',').AppendJoin(',', row).Append('\n');
            }
        }

        Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(req.OutputCsvPath))!);
        File.WriteAllText(req.OutputCsvPath, text.ToString());
        MpcJoinVerification.BuildAndSaveCsvLineageProof(
            req.OutputCsvPath,
            command: "mpc-end",
            req.AttestationId,
            req.CustodianId,
            modelInfo.ResolvedPath,
            modelInfo.SizeBytes,
            modelInfo.Sha256Hex,
            selection,
            maxDepth,
            solveSeconds,
            writtenRows: written,
            activeFitRows: activeFit,
            allZeroSearchedRows: allZeroSearched,
            censoredTimeoutRows: censoredTimeout,
            nonExactRejectedRows: 0);

        Console.WriteLine(
            $"Wrote {req.OutputCsvPath} (+ .proof.json) in {clock.Elapsed:h\\:mm\\:ss}; " +
            $"written={written:N0}, active_fit={activeFit:N0}, all_zero_searched={allZeroSearched:N0}, " +
            $"censored={censoredTimeout:N0} (>{solveSeconds} s), non_exact_rejected=0.");

        VerifiedMpcFitInput verifiedOut = MpcJoinVerification.VerifyAttestedCsvForFit(
            req.OutputCsvPath,
            MpcJoinVerification.CompanionProofPath(req.OutputCsvPath),
            "mpc-end",
            firstSearched: 2,
            manifest,
            mpcPartition,
            req.MpcHalfLabel);
        FitEnd(verifiedOut.Csv.ActiveRows);
        return 0;
    }

    // Egaroucid's shallow depth in the endgame: about a third of the empty squares, with the same parity.
    public static int EndShallowDepth(int empties) => ((empties / 3) & ~1) + (empties & 1);

    // Rows of mpc-end: Values[0] is the exact score in discs, Values[1 + d] the value at depth d in 1/100 disc.
    private static void FitEnd(List<(int Discs, int[] Values)> rows)
    {
        int maxDepth = rows.Max(r => r.Values.Length - 2);
        var sum = new double[65, maxDepth + 1];
        var square = new double[65, maxDepth + 1];
        var count = new int[65, maxDepth + 1];
        foreach ((int discs, int[] values) in rows)
        {
            for (int d = 0; d + 1 < values.Length; d++)
            {
                int value = values[d + 1];
                if (Math.Abs(value) >= GameEnd)
                {
                    continue;
                }

                double difference = values[0] - value / 100.0;
                sum[discs, d] += difference;
                square[discs, d] += difference * difference;
                count[discs, d]++;
            }
        }

        double Sigma(int n, int d) => Math.Sqrt(square[n, d] / count[n, d]);

        Console.WriteLine();
        Console.WriteLine("σ of exact − shallow (discs), by empty squares (rows) and shallow depth (columns); * = Egaroucid's depth:");
        Console.WriteLine("| Empties |" + string.Concat(Enumerable.Range(0, maxDepth + 1).Select(d => $" {d} |")));
        Console.WriteLine("|---|" + string.Concat(Enumerable.Repeat("---:|", maxDepth + 1)));
        for (int discs = 0; discs <= 64; discs++)
        {
            if (count[discs, 0] == 0)
            {
                continue;
            }

            int empties = 64 - discs;
            var line = new StringBuilder($"| {empties} |");
            for (int d = 0; d <= maxDepth; d++)
            {
                line.Append(count[discs, d] >= 20
                    ? string.Create(CultureInfo.InvariantCulture, $" {Sigma(discs, d):0.00}{(d == EndShallowDepth(empties) ? "*" : "")} |")
                    : " |");
            }

            Console.WriteLine(line);
        }

        // σ ≈ c0 + c1 x + c2 x² + c3 s with x = discs / 64, over every cell with enough data, weighted by its count.
        var features = new List<double[]>();
        var targets = new List<double>();
        var weights = new List<double>();
        for (int discs = 0; discs <= 64; discs++)
        {
            for (int d = 1; d <= maxDepth; d++)
            {
                if (count[discs, d] >= 20)
                {
                    double x = discs / 64.0;
                    features.Add([1, x, x * x, d]);
                    targets.Add(Sigma(discs, d));
                    weights.Add(count[discs, d]);
                }
            }
        }

        if (features.Count < 4)
        {
            Console.WriteLine("Too few positions per cell to fit.");
            return;
        }

        double[] c = LeastSquares(features, targets, weights);
        (double avgRel, double worstRel) = RelativeFitError(c, features, targets, weights);

        Console.WriteLine();
        Console.WriteLine(string.Create(CultureInfo.InvariantCulture,
            $"Fit (quadratic): σ = {c[0]:0.0000} + {c[1]:0.0000} x + {c[2]:0.0000} x² + {c[3]:0.0000} s  (x = discs / 64, s = shallow depth, depth >= 1)"));
        Console.WriteLine(string.Create(CultureInfo.InvariantCulture,
            $"Relative error (quadratic): {avgRel:P1} on average, {worstRel:P1} at worst, over {features.Count} cells."));

        var linFeatures = features.Select(f => new[] { f[0], f[1], f[3] }).ToList();
        double[] cl = LeastSquares(linFeatures, targets, weights);
        (double linAvg, double linWorst) = RelativeFitError(cl, linFeatures, targets, weights);
        Console.WriteLine(string.Create(CultureInfo.InvariantCulture,
            $"Fit (linear):    σ = {cl[0]:0.0000} + {cl[1]:0.0000} x + {cl[2]:0.0000} s  (matches engine.cpp form)"));
        Console.WriteLine(string.Create(CultureInfo.InvariantCulture,
            $"Relative error (linear):    {linAvg:P1} on average, {linWorst:P1} at worst, over {features.Count} cells."));

        int all = 0;
        double mean = 0;
        for (int discs = 0; discs <= 64; discs++)
        {
            for (int d = 1; d <= maxDepth; d++)
            {
                mean += sum[discs, d];
                all += count[discs, d];
            }
        }

        Console.WriteLine(string.Create(CultureInfo.InvariantCulture, $"Mean of exact − shallow: {mean / all:0.00} discs"));

        var endSamples = new List<(double Err, double ShippedSigma, double QuadSigma, double LinSigma)>();
        foreach ((int discs, int[] values) in rows)
        {
            int s = EndShallowDepth(64 - discs);
            if (s < 1 || s + 1 >= values.Length || Math.Abs(values[s + 1]) >= GameEnd)
            {
                continue;
            }

            double err = Math.Abs(values[0] - values[s + 1] / 100.0);
            double x = discs / 64.0;
            double shipped = Math.Max(2.0, 8.0571 - 1.8599 * x - 0.3890 * s);
            double quad = Math.Max(2.0, c[0] + c[1] * x + c[2] * x * x + c[3] * s);
            double lin = Math.Max(2.0, cl[0] + cl[1] * x + cl[2] * s);
            endSamples.Add((err, shipped, quad, lin));
        }

        PrintTailExceedances("Endgame tail exceedance (active EndShallowDepth)", endSamples.Count,
            [
                ("shipped engine.cpp", endSamples.Select(e => (e.Err, e.ShippedSigma))),
                ("fitted (quadratic)", endSamples.Select(e => (e.Err, e.QuadSigma))),
                ("fitted (linear)", endSamples.Select(e => (e.Err, e.LinSigma))),
            ]);
    }

    // Removed unguarded silent all-zero filter; CSV reads now use MpcJoinVerification.ReadValuesWithAccounting.

    // Egaroucid's shallow depth for a deep one: about half, with the same parity (multi_probcut.hpp).
    public static int ShallowDepth(int depth) => ((depth / 2) & ~1) + (depth & 1);

    private static void Fit(List<(int Discs, int[] Values)> rows)
    {
        int maxDepth = rows.Max(r => r.Values.Length - 1);
        int buckets = 64 / BucketDiscs + 1;

        // sums[bucket, shallow, deep] of (deep - shallow) and its square, in discs.
        var sum = new double[buckets, maxDepth + 1, maxDepth + 1];
        var square = new double[buckets, maxDepth + 1, maxDepth + 1];
        var count = new int[buckets, maxDepth + 1, maxDepth + 1];
        foreach ((int discs, int[] values) in rows)
        {
            int bucket = discs / BucketDiscs;
            for (int deep = 1; deep < values.Length; deep++)
            {
                for (int shallow = 0; shallow < deep; shallow++)
                {
                    // A forced game end found by the search is not an evaluation error; Multi-ProbCut skips those.
                    if (Math.Abs(values[deep]) >= GameEnd || Math.Abs(values[shallow]) >= GameEnd)
                    {
                        continue;
                    }

                    double difference = (values[deep] - values[shallow]) / 100.0;
                    sum[bucket, shallow, deep] += difference;
                    square[bucket, shallow, deep] += difference * difference;
                    count[bucket, shallow, deep]++;
                }
            }
        }

        double Sigma(int b, int s, int d) => Math.Sqrt(square[b, s, d] / count[b, s, d]);

        Console.WriteLine();
        Console.WriteLine("σ of deep − shallow (discs) for Egaroucid's shallow depth, by discs (rows) and deep depth (columns):");
        var header = new StringBuilder("| Discs |");
        for (int d = 2; d <= maxDepth; d++)
        {
            header.Append(CultureInfo.InvariantCulture, $" {ShallowDepth(d)}→{d} |");
        }

        Console.WriteLine(header);
        Console.WriteLine("|---|" + string.Concat(Enumerable.Repeat("---:|", maxDepth - 1)));
        for (int b = 0; b < buckets; b++)
        {
            if (count[b, 0, 1] == 0)
            {
                continue;
            }

            var line = new StringBuilder(string.Create(CultureInfo.InvariantCulture, $"| {b * BucketDiscs}-{b * BucketDiscs + BucketDiscs - 1} |"));
            for (int d = 2; d <= maxDepth; d++)
            {
                int s = ShallowDepth(d);
                line.Append(count[b, s, d] >= 20 ? string.Create(CultureInfo.InvariantCulture, $" {Sigma(b, s, d):0.00} |") : " |");
            }

            Console.WriteLine(line);
        }

        // Least squares: σ ≈ c0 + c1 x + c2 x² + c3 s + c4 d with x = discs / 64, over every cell with enough data,
        // weighted by its count.
        var features = new List<double[]>();
        var targets = new List<double>();
        var weights = new List<double>();
        for (int b = 0; b < buckets; b++)
        {
            for (int d = 2; d <= maxDepth; d++)
            {
                int s = ShallowDepth(d);
                if (count[b, s, d] >= 20)
                {
                    double x = (b * BucketDiscs + BucketDiscs / 2.0) / 64.0;
                    features.Add([1, x, x * x, s, d]);
                    targets.Add(Sigma(b, s, d));
                    weights.Add(count[b, s, d]);
                }
            }
        }

        if (features.Count < 5)
        {
            Console.WriteLine("Too few positions per cell to fit (at least 20 per group of 4 disc counts are needed).");
            return;
        }

        double[] c = LeastSquares(features, targets, weights);
        (double avgRel, double worstRel) = RelativeFitError(c, features, targets, weights);

        Console.WriteLine();
        Console.WriteLine(string.Create(CultureInfo.InvariantCulture,
            $"Fit: σ = {c[0]:0.0000} + {c[1]:0.0000} x + {c[2]:0.0000} x² + {c[3]:0.0000} s + {c[4]:0.0000} d  (x = discs / 64, s and d in plies)"));
        Console.WriteLine(string.Create(CultureInfo.InvariantCulture,
            $"Relative error: {avgRel:P1} on average, {worstRel:P1} at worst, over {features.Count} cells."));
        Console.WriteLine(string.Create(CultureInfo.InvariantCulture,
            $"Mean of deep − shallow over all cells: {Enumerable.Range(0, buckets).Sum(b => Enumerable.Range(2, maxDepth - 1).Sum(d => sum[b, ShallowDepth(d), d])) / Enumerable.Range(0, buckets).Sum(b => Enumerable.Range(2, maxDepth - 1).Sum(d => count[b, ShallowDepth(d), d])):0.00} discs"));

        var midSamples = new List<(double Err, double ShippedSigma, double FittedSigma)>();
        foreach ((int discs, int[] values) in rows)
        {
            double x = discs / 64.0;
            for (int deep = 2; deep < values.Length; deep++)
            {
                int shallow = ShallowDepth(deep);
                if (Math.Abs(values[deep]) >= GameEnd || Math.Abs(values[shallow]) >= GameEnd)
                {
                    continue;
                }

                double err = Math.Abs((values[deep] - values[shallow]) / 100.0);
                double shipped = Math.Max(0.5, 0.9972 + 5.1252 * x - 2.8746 * x * x - 0.5219 * shallow + 0.2280 * deep);
                double fitted = Math.Max(0.5, c[0] + c[1] * x + c[2] * x * x + c[3] * shallow + c[4] * deep);
                midSamples.Add((err, shipped, fitted));
            }
        }

        PrintTailExceedances("Midgame tail exceedance (active ShallowDepth)", midSamples.Count,
            [
                ("shipped engine.cpp", midSamples.Select(m => (m.Err, m.ShippedSigma))),
                ("fitted", midSamples.Select(m => (m.Err, m.FittedSigma))),
            ]);

        Console.WriteLine();
        Console.WriteLine("Per-(shallow, deep) linear fits: σ ≈ a + b x  (x = discs / 64, d >= 2)");
        for (int d = 2; d <= maxDepth; d++)
        {
            int s = ShallowDepth(d);
            var pairFeatures = new List<double[]>();
            var pairTargets = new List<double>();
            var pairWeights = new List<double>();
            for (int b = 0; b < buckets; b++)
            {
                if (count[b, s, d] >= 20)
                {
                    double x = (b * BucketDiscs + BucketDiscs / 2.0) / 64.0;
                    pairFeatures.Add([1, x]);
                    pairTargets.Add(Sigma(b, s, d));
                    pairWeights.Add(count[b, s, d]);
                }
            }

            if (pairFeatures.Count < 2)
            {
                continue;
            }

            double[] pc = LeastSquares(pairFeatures, pairTargets, pairWeights);
            double pairTotal = 0;
            double pairWorst = 0;
            for (int i = 0; i < pairFeatures.Count; i++)
            {
                double predicted = pc[0] + pc[1] * pairFeatures[i][1];
                double relative = Math.Abs(predicted - pairTargets[i]) / pairTargets[i];
                pairWorst = Math.Max(pairWorst, relative);
                pairTotal += relative * pairWeights[i];
            }

            Console.WriteLine(string.Create(CultureInfo.InvariantCulture,
                $"  d={d,2} ({s,2}→{d,2}): a = {pc[0]:0.0000}, b = {pc[1]:0.0000}  (avg {pairTotal / pairWeights.Sum():P1}, worst {pairWorst:P1}, {pairFeatures.Count} cells)"));
        }
    }

    private static (double AvgRelativeError, double WorstRelativeError) RelativeFitError(
        double[] coeffs, List<double[]> features, List<double> targets, List<double> weights)
    {
        double total = 0;
        double worst = 0;
        double wSum = weights.Sum();
        for (int i = 0; i < features.Count; i++)
        {
            double predicted = 0;
            for (int k = 0; k < coeffs.Length; k++)
            {
                predicted += coeffs[k] * features[i][k];
            }

            double relative = Math.Abs(predicted - targets[i]) / targets[i];
            worst = Math.Max(worst, relative);
            total += relative * weights[i];
        }

        return (wSum > 0 ? total / wSum : 0, worst);
    }

    private static void PrintTailExceedances(
        string title,
        int n,
        (string Name, IEnumerable<(double Err, double Sigma)> Items)[] series)
    {
        if (n <= 0)
        {
            return;
        }

        double[] thresholds = [1.65, 1.96, 2.33, 2.58];
        Console.WriteLine();
        Console.WriteLine($"{title} (n = {n:N0}, |err| > t*σ for t = 1.65 / 1.96 / 2.33 / 2.58):");
        foreach ((string name, IEnumerable<(double Err, double Sigma)> items) in series)
        {
            var counts = new int[thresholds.Length];
            foreach ((double err, double sigma) in items)
            {
                for (int ti = 0; ti < thresholds.Length; ti++)
                {
                    if (err > thresholds[ti] * sigma)
                    {
                        counts[ti]++;
                    }
                }
            }

            string pcts = string.Join(" / ", counts.Select(c => string.Create(CultureInfo.InvariantCulture, $"{100.0 * c / n:0.00} %")));
            Console.WriteLine($"  {name,-20}: {pcts}");
        }
    }

    private static double[] LeastSquares(List<double[]> features, List<double> targets, List<double> weights)
    {
        int n = features[0].Length;
        var a = new double[n, n + 1];
        for (int i = 0; i < features.Count; i++)
        {
            for (int j = 0; j < n; j++)
            {
                for (int k = 0; k < n; k++)
                {
                    a[j, k] += weights[i] * features[i][j] * features[i][k];
                }

                a[j, n] += weights[i] * features[i][j] * targets[i];
            }
        }

        // Gaussian elimination with partial pivoting.
        for (int col = 0; col < n; col++)
        {
            int pivot = col;
            for (int row = col + 1; row < n; row++)
            {
                if (Math.Abs(a[row, col]) > Math.Abs(a[pivot, col]))
                {
                    pivot = row;
                }
            }

            for (int k = 0; k <= n; k++)
            {
                (a[col, k], a[pivot, k]) = (a[pivot, k], a[col, k]);
            }

            for (int row = 0; row < n; row++)
            {
                if (row != col)
                {
                    double factor = a[row, col] / a[col, col];
                    for (int k = col; k <= n; k++)
                    {
                        a[row, k] -= factor * a[col, k];
                    }
                }
            }
        }

        return Enumerable.Range(0, n).Select(i => a[i, n] / a[i, i]).ToArray();
    }
}
