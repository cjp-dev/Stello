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
          mpc [--from 14] [--to 52] [--per-discs 100] [--max-depth 12] [--split auto|mpc|test] [--workers N] [--out <file.csv>] | mpc --fit <file.csv>
          mpc-end [--from 38] [--to 50] [--per-discs 100] [--max-depth 10] [--solve-s 60] [--split auto|mpc|test] [--workers N] [--out <file.csv>] | mpc-end --fit <file.csv>
                                    Search test positions without selectivity to every depth and fit the Multi-ProbCut
                                    error model (the spread of deep minus shallow values).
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
                _ => Fail(Usage),
            };
        }
        catch (ArgumentException exception)
        {
            return Fail(exception.Message);
        }
        catch (Exception exception) when (exception is InvalidDataException or FormatException or IOException or UnauthorizedAccessException)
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
