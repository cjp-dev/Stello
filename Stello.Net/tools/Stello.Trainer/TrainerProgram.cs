using System.Globalization;
using Stello.BookTool;
using Stello.Engine.Evaluation;

namespace Stello.Trainer;

/// <summary>
/// Command line tool that trains Stello's pattern evaluation from Egaroucid's training data
/// (Plans/improve-stello-strength-plan.md, phases 1 and 2).
/// </summary>
internal static class TrainerProgram
{
    private const string Usage = """
        Usage: Stello.Trainer <command> [options]

          convert [--data <folder>] [--out <folder>] [--cap 10000000] [--split-mode legacy|v6] [--workers N] [--max-files N]
                                    Convert Egaroucid's training data (default: Training data) into binary files of
                                    positions with final scores, split into training, validation, test (and mpc under v6)
                                    (default: Training data/stello-bin). Never commit or share the result.
          train --out <file> [--set classic11] [--stages 15] [--data <folder>] [--max-per-discs 2000000]
                [--min-discs 4] [--max-discs 64] [--smooth 2] [--loops 1000] [--rate 0.05] [--patience 20]
                [--units 32] [--prior 1] [--min-appear 0] [--mobility off|on] [--workers N] [--only-stage S]
                                    Train pattern weights stage by stage and write an evaluation file.
          report --model <file> [--data <folder>] [--max-per-discs N] [--name <name>]
                                    The model's error on the test positions per number of empty squares, next to
                                    Stello 1 (scaled).
          mpc --data <dir> --out <file.csv> --split mpc --family-manifest <tsv> --allowed-roles MPC_EXPOSED
              [--mpc-partition <json> --mpc-half fit|audit] [--from 14] [--to 52] [--per-discs 100] [--max-depth 12] [--workers N]
              | mpc --fit <file.csv> --fit-proof <proof.json>
          mpc-end --data <dir> --out <file.csv> --split mpc --family-manifest <tsv> --allowed-roles MPC_EXPOSED
              [--mpc-partition <json> --mpc-half fit|audit] [--from 38] [--to 50] [--per-discs 100] [--max-depth 10] [--solve-s 60] [--workers N]
              | mpc-end --fit <file.csv> --fit-proof <proof.json>
                                    Collect attested MPC_EXPOSED positions with exact original-index provenance join and
                                    fit the Multi-ProbCut error model (blocks unproved CSV shortcuts and non-Exact solves).
          relabel-a1 [options]      Relabel Stage 0 positions with Stello deep search / exact endgame.
          selfplay-a1 [options]     Generate Stage 0-split self-play roots, sibling groups, book, and forced passes.
          verify-split-v6 [options] Verify 0 D4-canonical overlaps between corpus shards and Stage 0 Split.Test.
          regret-set-v6 [options]   Build untouched Stage 0 Split.Test full-child regret benchmark (.sib).
          crosscheck-a1 [options]   Cross-check labels and sibling rank agreement vs Edax AVX and Egaroucid 8.0.0.
          eval-regret --model <f>   Measure fixed-depth selective=off move regret and static error breakdown.
          audit-mob2d [options]     Track A2 (2A/2C): joint 2D mobility residual + cheap leaf scalar audit.
          audit-shapes [options]    Track A2 (2C): egaroucid16 shape byte cost + leave-one-shape-out audit.
          audit-shape-replacements [options]
                                    Track A2 (2C): test exact-64-slot replacement candidates vs egaroucid16.
          audit-2b [options]        Track A2 (2B): rare/medium/common & odd/even/early bucket eval breakdown.
          eval-val [options]        Phase 5.1: Validation-only static, bucket, weight-range, and sibling regret audit.
          audit-stello16-val [opts] Phase 5.1: Validation-only stello16 LOO and 64-slot shape replacement audit.
          bench-gen [options]       Phase 5.1: Throughput estimator for d16 / exact data generation.
          blind-audit [options]     Read-only blind inventory, provenance, M05-JOIN, effective-yield, and ref audit.
          ctl04-faults [--json-out <file>]
                                    CTL-04 synthetic fail-closed rehearsal for restricted stream reader and blind exclusion.
          ctl04-join [--json-out <file>]
                                    CTL-04 / join synthetic boundary & fail-closed rehearsal for M05-JOIN & MPC isolation.
          ctl04-lineage --mode synthetic [--json-out <file>]
          ctl04-lineage --mode host-t [--manifests <dir>] [--bg <dir>] [--deep <d1;d2;...>] [--raw-v0002 <dir>]
                        [--v0002-train-per-disc 40] [--v0002-other-per-disc 10] [--v0002-fp-cap 1000]
                        [--workers N] [--json-out <file>]
                                    CTL-04 / lineage read-only synthetic rehearsal or HOST-T blind lineage & transposition audit.
          ctl04-labels --mode synthetic [--json-out <file>]
          ctl04-labels --mode host-t [--manifests <dir>] [--bg <dir>] [--deep <d1;d2;...>]
                       [--eg8-exe <path>] [--eg8-resources <dir>] [--edax-exe <path>] [--edax-eval <path>]
                       [--workers N] [--mid-ref-depth 10] [--max-oracle-evals 4000] [--json-out <file>]
                                    CTL-04 / labels synthetic label-replay rehearsal or HOST-T quarantine & cold oracle audit.
          ctl04-stream --mode synthetic [--json-out <file>]
          ctl04-stream --mode host-t [--manifests <dir>] [--bg <dir>] [--deep <d1;d2;...>]
                       [--workers N] [--pass2-workers N] [--json-out <file>]
                                    CTL-04 / stream synthetic consumption replay rehearsal or HOST-T two-pass deterministic replay.
          ctl05-support-join --mode synthetic [--json-out <file>]
          ctl05-support-join --mode host-t --lock-json <file> --manifests <dir> --bg <dir> --deep <d1;d2;...>
                             --exposure <f1.json;...> [--anchor-sib <f> --anchor-families <tsv> --anchor-cert <json>]
                             [--model <bin>] [--json-out <file>]
                                    CTL-05 / support 72,819-row F16/W32 + 120-pair joint support, displacement reconciliation,
                                    inverse-probability exposure join, and R06-STAT PCG64 family-clustered anchor regret join.
          ctl05-anchors --mode synthetic [--json-out <file>]
          ctl05-anchors --mode split-pilot-host-t|certify-host-t|build-rot0-host-t [options]
                                    CTL-05 / support deterministic exposed pilot split (PCG64 seed=60607) and cold dual-oracle
                                    (Egaroucid 8.0.0 == Edax 4.7) exact anchor certification & DEV_ROT_0 construction.
          ev02-rehearse --mode synthetic [--json-out <file>] [--emit-synthetic-host-t <dir>]
                                    OS-PRE-2/2B strictly synthetic rehearsal suite for EV-02 stream, optimizer/restart, L0_raw,
                                    L+ controls, independent integer anchor scorer, and synthetic HOST-T-layout fixture emitter.
          ev02-train --mode replay-only|l0|lplus-refit|lplus-f16 --manifests <dir> --bg <dir> --deep <d1;d2;...> [options]
                                    EV-02 offline HOST-T-layout multi-stage runner reusing StreamConsumptionReplay's tiered
                                    blind exclusions (locked: --max-per-discs 10000000 --smooth 0 --dedup best
                                    --pair-focus-norm parent, stello16 + 2D mobility, 60 stages, u=16, VAL_EARLY_STOP-only).
          ev02-eval --model-a <bin> --anchor-sib <sib> --anchor-families <tsv> --anchor-cert <json> --allowed-role <role>
                                    EV-02 independent reloaded integer anchor scorer (DEV_FIXED / DEV_ROT_0 h2 tie-neutral).
        """;

    public static int Main(string[] args)
    {
        CultureInfo.CurrentCulture = CultureInfo.InvariantCulture;
        if (args.Length == 0)
        {
            return Fail(Usage);
        }

        try
        {
            Options options = Options.Parse(args[1..]);
            if (options.Positional.Count != 0)
            {
                return Fail(Usage);
            }

            return args[0] switch
            {
                "convert" => ConvertCommand.Run(options),
                "train" => TrainCommand.Run(options),
                "report" => ReportCommand.Run(options),
                "size" => SizeCommand.Run(options),
                "mpc" => MpcCommand.Run(options),
                "mpc-end" => MpcCommand.RunEnd(options),
                "relabel-a1" => GenerateA1Command.Relabel(options),
                "selfplay-a1" => GenerateA1Command.SelfPlay(options),
                "verify-split-v6" => GenerateA1Command.VerifySplitCommand(options),
                "regret-set-v6" => GenerateA1Command.RegretSet(options),
                "crosscheck-a1" => GenerateA1Command.CrossCheck(options),
                "eval-regret" => RegretCommand.Run(options),
                "audit-mob2d" => A2AuditCommand.RunMob2d(options),
                "audit-shapes" => A2AuditCommand.RunShapes(options),
                "audit-shape-replacements" => A2AuditCommand.RunShapeReplacements(options),
                "audit-2b" => A2AuditCommand.RunAudit2b(options),
                "eval-val" => ValAuditCommand.RunEvalVal(options),
                "audit-stello16-val" => ValAuditCommand.RunAuditStello16Val(options),
                "bench-gen" => ValAuditCommand.RunBenchGen(options),
                "blind-audit" => BlindAuditCommand.Run(options),
                "ctl04-faults" => Ctl04FaultsCommand.Run(options),
                "ctl04-join" => Ctl04JoinCommand.Run(options),
                "ctl04-lineage" => Ctl04LineageCommand.Run(options),
                "ctl04-labels" => Ctl04LabelsCommand.Run(options),
                "ctl04-stream" => Ctl04StreamCommand.Run(options),
                "ctl05-support-join" => Ctl05SupportJoinCommand.Run(options),
                "ctl05-anchors" => Ctl05AnchorsCommand.Run(options),
                "ev02-rehearse" => Ev02Command.RunRehearse(options),
                "ev02-train" => Ev02Command.RunTrain(options),
                "ev02-eval" => Ev02Command.RunEval(options),
                _ => Fail(Usage),
            };
        }
        catch (ArgumentException exception)
        {
            return Fail(exception.Message);
        }
        catch (Exception exception) when (exception is InvalidDataException or FormatException or IOException or UnauthorizedAccessException or StreamContractViolationException)
        {
            return Fail(exception.Message);
        }
    }

    /// <summary>Stello's evaluation, <c>Stello.Net/Book/stello-eval.bin</c>, copied to the tool's Data folder by its build.</summary>
    internal static EvalWeights DefaultEvaluation() => EvalWeights.Load(Path.Combine(AppContext.BaseDirectory, "Data", "stello-eval.bin"));

    /// <summary>The Stello repository folder: the first folder above the current folder or the tool with Stello.Net/Stello.Net.slnx.</summary>
    public static string RepositoryFolder()
    {
        foreach (string start in new[] { Environment.CurrentDirectory, AppContext.BaseDirectory })
        {
            for (DirectoryInfo? folder = new(start); folder is not null; folder = folder.Parent)
            {
                if (File.Exists(Path.Combine(folder.FullName, "Stello.Net", "Stello.Net.slnx")))
                {
                    return folder.FullName;
                }
            }
        }

        return Environment.CurrentDirectory;
    }

    private static int Fail(string message)
    {
        Console.Error.WriteLine(message);
        return 1;
    }
}
