using System.Buffers.Binary;
using System.Collections.Concurrent;
using System.Diagnostics;
using System.Globalization;
using System.Numerics;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Stello.Engine;

namespace Stello.Trainer;

/// <summary>
/// Classification of one-sided forced-pass state on a side-relative Othello board <c>(own, opp)</c>.
/// Used to enforce side-relative D4 transposition checks that NEVER swap non-pass sides.
/// </summary>
internal enum PassState : byte
{
    BothHaveMoves = 0,
    OwnMustPass = 1,
    PostPassReceiver = 2,
    Terminal = 3,
}

/// <summary>
/// Strict placement-8 transcript recovery result capturing lexicographic D4 <c>(own, opponent)</c>
/// immediately after placement 8 in next-player perspective, strictly BEFORE any subsequent forced-pass swap
/// or D4 augmentation, and rejecting any short (&lt;8 placement) or pre-ply-8 substitute.
/// </summary>
internal readonly record struct Placement8RecoveryResult(
    bool Success,
    StreamFaultCode? FaultCode,
    BoardKey FamilyKey,
    ulong PrePassOwnAtPly8,
    ulong PrePassOppAtPly8,
    Player PrePassToMoveAtPly8,
    bool PassBeforePly8,
    bool ForcedPassImmediatelyAfterPly8,
    BoardKey PostPassKeyAtPly8,
    bool PostPassKeyDiffersFromFamilyKey,
    int TotalPlies,
    int TotalForcedPassesInTranscript,
    Board EndBoard,
    Player EndToMove,
    string? Error);

/// <summary>Exact verification result reconciling one stored <c>sp05-bin-v7</c> row against its raw <c>v0002</c> transcript.</summary>
internal readonly record struct V0002RowReplayResult(
    bool Success,
    StreamFaultCode? FaultCode,
    BoardKey RecoveredFamilyKey,
    bool HadForcedPassAtRow,
    bool PassBeforePly8,
    bool ForcedPassImmediatelyAfterPly8,
    bool TranscriptHadAnyForcedPass,
    bool AllInitialD4TranscriptSymmetriesMatched,
    string? Error);

/// <summary>Exact inverse parent reconstruction returning ALL mathematically valid parents for a sibling group.</summary>
internal readonly record struct AllParentsReconstructionResult(
    bool Success,
    StreamFaultCode? FaultCode,
    ulong[] ParentOwns,
    ulong[] ParentOpps,
    string? Error)
{
    public int ValidCandidateCount => ParentOwns.Length;
    public bool IsUnique => Success && ParentOwns.Length == 1;
    public bool IsAmbiguous => Success && ParentOwns.Length > 1;
}

/// <summary>
/// Core read-only, blind-safe lineage, EOF framing, placement-8 transcript recovery, and multi-axis
/// side-relative D4 transposition + pass-continuation (with sign) + asymmetric exclusion verifier for CTL-04 / lineage.
/// </summary>
internal static class LineageVerification
{
    private const int V0002GamesPerFolder = 1_000_000;
    private const int V0002ExpectedFileCount = 5_200;
    private const int V0002MaxLinesPerFile = 10_000;

    /// <summary>The 4 D4 symmetries that stabilize <see cref="Board.Initial"/> (Identity, Rot180, MainDiag, AntiDiag).</summary>
    internal static readonly int[] InitialBoardStabilizerSymmetries = [0, 3, 4, 7];

    private static readonly string[] RawV0002Folders =
    [
        "Egaroucid_Train_Data_v0002_0/0002_egaroucid_7_8_0_edax_4_5_5_lv11_0",
        "Egaroucid_Train_Data_v0002_1/0002_egaroucid_7_8_0_edax_4_5_5_lv11_1",
    ];

    private static readonly string[] BgStreamPrefixes =
        ["train", "validation", "val_dev_exact", "val_dev_play", "test", "mpc"];

    // =========================================================================
    // 1. SIDE-RELATIVE PASS CONTINUATION CLASSIFICATION (NEVER SWAP NON-PASS!)
    // =========================================================================

    public static PassState ClassifyPassState(ulong own, ulong opp)
    {
        ulong ownLegal = Bitboards.LegalMoves(own, opp);
        ulong oppLegal = Bitboards.LegalMoves(opp, own);
        if (ownLegal != 0 && oppLegal != 0) return PassState.BothHaveMoves;
        if (ownLegal == 0 && oppLegal != 0) return PassState.OwnMustPass;
        if (ownLegal != 0 && oppLegal == 0) return PassState.PostPassReceiver;
        return PassState.Terminal;
    }

    /// <summary>
    /// Computes the pass-continuation partner key <c>BoardKey.Of(opp, own)</c> ONLY when exactly one side has legal
    /// moves (<see cref="PassState.OwnMustPass"/> or <see cref="PassState.PostPassReceiver"/>).
    /// NEVER treats <c>(opp, own)</c> as equivalent to <c>(own, opp)</c> when both sides have legal moves.
    /// </summary>
    public static bool TryGetPassContinuationPartner(ulong own, ulong opp, out BoardKey partnerKey, out PassState state)
    {
        state = ClassifyPassState(own, opp);
        if (state is PassState.OwnMustPass or PassState.PostPassReceiver)
        {
            partnerKey = BoardKey.Of(opp, own);
            return true;
        }

        partnerKey = default;
        return false;
    }

    /// <summary>
    /// Verifies exact score sign consistency across a genuine pass-continuation pair <c>(own, opp) &lt;-&gt; (opp, own)</c>:
    /// mathematically <c>Exact(own, opp) == -Exact(opp, own)</c>.
    /// </summary>
    public static bool PassContinuationExactScoresAgree(short scoreA, short scoreB) => scoreA == (short)-scoreB;

    // =========================================================================
    // 2. STRICT PLACEMENT-8 TRANSCRIPT FAMILY RECOVERY (PRE-PASS, PRE-AUGMENT)
    // =========================================================================

    /// <summary>
    /// Replays an Othello move transcript strictly from <see cref="Board.Initial"/> and recovers the exact
    /// lexicographic D4 <c>(own, opponent)</c> family key immediately after placement 8 (next-player perspective),
    /// strictly BEFORE any subsequent forced-pass swap or D4 augmentation.
    /// Rejects any short (&lt;8 placements) or pre-ply-8 substitute with <see cref="StreamFaultCode.PrePly8Rejected"/>.
    /// </summary>
    public static Placement8RecoveryResult RecoverPlacement8FamilyStrict(string transcript, bool requireGameOver = false)
    {
        if (string.IsNullOrWhiteSpace(transcript))
        {
            return new Placement8RecoveryResult(
                false, StreamFaultCode.PrePly8Rejected, default, 0, 0, Player.Black,
                false, false, default, false, 0, 0, Board.Initial, Player.Black,
                "Transcript is empty or whitespace.");
        }

        string record = transcript.Trim();
        if (record.Length % 2 != 0)
        {
            return new Placement8RecoveryResult(
                false, StreamFaultCode.InvalidProvenance, default, 0, 0, Player.Black,
                false, false, default, false, 0, 0, Board.Initial, Player.Black,
                $"Transcript length {record.Length} is odd.");
        }

        int totalPlies = record.Length / 2;
        if (totalPlies < Provenance.FamilyPly)
        {
            return new Placement8RecoveryResult(
                false, StreamFaultCode.PrePly8Rejected, default, 0, 0, Player.Black,
                false, false, default, false, totalPlies, 0, Board.Initial, Player.Black,
                $"Short pre-ply-8 transcript rejected: {totalPlies} placements < required {Provenance.FamilyPly}.");
        }

        Board board = Board.Initial;
        Player toMove = Player.Black;
        bool passBeforePly8 = false;
        bool forcedPassAfterPly8 = false;
        int totalForcedPasses = 0;
        ulong preOwn8 = 0, preOpp8 = 0;
        Player preToMove8 = Player.Black;
        BoardKey famKey = default;
        BoardKey postPassKey = default;
        bool captured = false;

        for (int ply = 0; ply < totalPlies; ply++)
        {
            if (!board.HasLegalMove(toMove))
            {
                if (!board.HasLegalMove(toMove.Opponent()))
                {
                    StreamFaultCode code = !captured ? StreamFaultCode.PrePly8Rejected : StreamFaultCode.InvalidProvenance;
                    return new Placement8RecoveryResult(
                        false, code, default, 0, 0, Player.Black,
                        passBeforePly8, false, default, false, totalPlies, totalForcedPasses, board, toMove,
                        $"Game ended at placement {ply} before transcript completed ({totalPlies} moves).");
                }

                toMove = toMove.Opponent();
                totalForcedPasses++;
                if (!captured)
                {
                    passBeforePly8 = true;
                }
            }

            if (!Square.TryParse(record.Substring(2 * ply, 2).ToLowerInvariant(), out Square? sq) || !board.IsLegal(toMove, sq.Value))
            {
                return new Placement8RecoveryResult(
                    false, StreamFaultCode.InvalidProvenance, default, 0, 0, Player.Black,
                    passBeforePly8, false, default, false, totalPlies, totalForcedPasses, board, toMove,
                    $"Illegal or unparseable move at placement {ply + 1}.");
            }

            board = board.Play(toMove, sq.Value);
            toMove = toMove.Opponent();

            if (!captured && ply + 1 == Provenance.FamilyPly)
            {
                int discsAt8 = BitOperations.PopCount(board.Discs(Player.Black) | board.Discs(Player.White));
                if (discsAt8 != 12)
                {
                    return new Placement8RecoveryResult(
                        false, StreamFaultCode.InvalidProvenance, default, 0, 0, Player.Black,
                        passBeforePly8, false, default, false, totalPlies, totalForcedPasses, board, toMove,
                        $"Expected 12 discs after placement 8, observed {discsAt8}.");
                }

                // Capture strictly BEFORE any subsequent forced-pass swap or D4 augmentation!
                preOwn8 = board.Discs(toMove);
                preOpp8 = board.Discs(toMove.Opponent());
                preToMove8 = toMove;
                famKey = BoardKey.Of(preOwn8, preOpp8);
                forcedPassAfterPly8 = !board.HasLegalMove(toMove) && board.HasLegalMove(toMove.Opponent());
                postPassKey = forcedPassAfterPly8 ? BoardKey.Of(preOpp8, preOwn8) : famKey;
                captured = true;
            }
        }

        if (!captured)
        {
            return new Placement8RecoveryResult(
                false, StreamFaultCode.PrePly8Rejected, default, 0, 0, Player.Black,
                passBeforePly8, false, default, false, totalPlies, totalForcedPasses, board, toMove,
                "Transcript did not reach placement 8.");
        }

        if (requireGameOver && !board.IsGameOver)
        {
            return new Placement8RecoveryResult(
                false, StreamFaultCode.InvalidProvenance, famKey, preOwn8, preOpp8, preToMove8,
                passBeforePly8, forcedPassAfterPly8, postPassKey, postPassKey != famKey,
                totalPlies, totalForcedPasses, board, toMove,
                "Transcript did not reach game-over terminal state.");
        }

        return new Placement8RecoveryResult(
            true, null, famKey, preOwn8, preOpp8, preToMove8,
            passBeforePly8, forcedPassAfterPly8, postPassKey, postPassKey != famKey,
            totalPlies, totalForcedPasses, board, toMove, null);
    }

    /// <summary>
    /// Captures the placement-8 family key directly from a 12-disc board immediately after placement 8
    /// strictly BEFORE any subsequent forced-pass swap, and reports whether a forced pass occurs immediately after
    /// placement 8 and would alter the D4 key if swapped prematurely.
    /// </summary>
    public static (BoardKey PrePassFamilyKey, bool ForcedPassImmediatelyAfterPly8, BoardKey PostPassKey) CapturePlacement8BeforePass(
        ulong prePassOwn,
        ulong prePassOpp)
    {
        if ((prePassOwn & prePassOpp) != 0 || BitOperations.PopCount(prePassOwn | prePassOpp) != 12)
        {
            throw new StreamContractViolationException(
                StreamFaultCode.PrePly8Rejected,
                $"Placement-8 family capture requires a valid 12-disc board (observed D={BitOperations.PopCount(prePassOwn | prePassOpp)}).");
        }

        BoardKey famKey = BoardKey.Of(prePassOwn, prePassOpp);
        bool forcedPass = Bitboards.LegalMoves(prePassOwn, prePassOpp) == 0
            && Bitboards.LegalMoves(prePassOpp, prePassOwn) != 0;
        BoardKey postPassKey = forcedPass ? BoardKey.Of(prePassOpp, prePassOwn) : famKey;
        return (famKey, forcedPass, postPassKey);
    }

    /// <summary>Transforms every square in a move transcript by D4 symmetry <paramref name="sym"/> (0..7).</summary>
    public static string ApplyD4ToTranscript(string transcript, int sym)
    {
        string record = transcript.Trim();
        if (record.Length % 2 != 0)
        {
            throw new ArgumentException("Transcript length must be even.", nameof(transcript));
        }

        var sb = new StringBuilder(record.Length);
        for (int i = 0; i < record.Length; i += 2)
        {
            if (!Square.TryParse(record.Substring(i, 2).ToLowerInvariant(), out Square? sq))
            {
                throw new ArgumentException($"Invalid move token at offset {i}.", nameof(transcript));
            }

            ulong transformedBit = RestrictedStreamReader.ApplyD4(1UL << sq.Value.Index, sym);
            int newSq = BitOperations.TrailingZeroCount(transformedBit);
            int col = newSq & 7;
            int row = newSq >> 3;
            sb.Append((char)('a' + col));
            sb.Append((char)('1' + row));
        }

        return sb.ToString();
    }

    public static ulong ComputeExpectedConvertConfigHash(
        FamilyPartitionManifest manifest,
        string splitMode = "v6",
        int cap = 10_000_000,
        bool include0001 = false) =>
        Provenance.ComputeConfigHash($"convert|split={splitMode}|cap={cap}|include0001={include0001}|manifest={manifest.Sha256Hex}");

    /// <summary>
    /// Independently replays a raw <c>v0002</c> transcript and verifies exact agreement with a stored
    /// <c>sp05-bin-v7</c> row + 56-byte provenance sidecar (placement-8 pre-pass D4 family, D4 transcript invariance,
    /// deterministic thinning, <c>GameId</c>, <c>RootId</c>, <c>SamplingProb</c>, <c>ActualSide</c>, <c>PassFlags</c>,
    /// <c>Score</c>, <c>Role</c>, <c>Stage</c>, <c>TeacherConfigHash</c>).
    /// </summary>
    public static V0002RowReplayResult VerifyV0002TranscriptRowStrict(
        string transcript,
        int fileId,
        int lineNo,
        int randomMoves,
        int cap,
        int expectedDiscs,
        Sample storedSample,
        ProvenanceRecord storedProv,
        FamilyPartitionManifest manifest,
        ulong expectedConvertConfigHash,
        bool checkD4TranscriptSymmetries = true)
    {
        if (randomMoves < Provenance.FamilyPly)
        {
            return new V0002RowReplayResult(false, StreamFaultCode.PrePly8Rejected, default, false, false, false, false, false,
                $"v0002 randomMoves={randomMoves} < 8 (pre-ply-8 rejected).");
        }

        if (expectedDiscs < 12)
        {
            return new V0002RowReplayResult(false, StreamFaultCode.PrePly8Rejected, default, false, false, false, false, false,
                $"Pre-ply-8 row D={expectedDiscs} rejected.");
        }

        Placement8RecoveryResult rec = RecoverPlacement8FamilyStrict(transcript, requireGameOver: true);
        if (!rec.Success)
        {
            return new V0002RowReplayResult(false, rec.FaultCode, default, false, rec.PassBeforePly8,
                rec.ForcedPassImmediatelyAfterPly8, rec.TotalForcedPassesInTranscript > 0, false, rec.Error);
        }

        bool d4Ok = true;
        if (checkD4TranscriptSymmetries)
        {
            // Verify all 4 initial-board-stabilizing transcript symmetries recover the exact same placement-8 FamilyKey.
            foreach (int sym in InitialBoardStabilizerSymmetries)
            {
                if (sym == 0) continue;
                string aug = ApplyD4ToTranscript(transcript, sym);
                Placement8RecoveryResult augRec = RecoverPlacement8FamilyStrict(aug, requireGameOver: true);
                if (!augRec.Success || augRec.FamilyKey != rec.FamilyKey)
                {
                    d4Ok = false;
                    break;
                }
            }

            // Also verify all 8 D4 board symmetries on the placement-8 pre-pass board yield identical FamilyKey.
            if (d4Ok)
            {
                for (int sym = 1; sym < 8; sym++)
                {
                    ulong o = RestrictedStreamReader.ApplyD4(rec.PrePassOwnAtPly8, sym);
                    ulong p = RestrictedStreamReader.ApplyD4(rec.PrePassOppAtPly8, sym);
                    if (BoardKey.Of(o, p) != rec.FamilyKey)
                    {
                        d4Ok = false;
                        break;
                    }
                }
            }
        }

        if (!d4Ok)
        {
            return new V0002RowReplayResult(false, StreamFaultCode.InvalidProvenance, rec.FamilyKey, false,
                rec.PassBeforePly8, rec.ForcedPassImmediatelyAfterPly8, rec.TotalForcedPassesInTranscript > 0, false,
                "D4 augmentation invariance check failed on placement-8 family.");
        }

        ulong expectedGameId = ((ulong)(uint)fileId << 32) | (ulong)(uint)lineNo;
        if (storedProv.GameId != expectedGameId)
        {
            return new V0002RowReplayResult(false, StreamFaultCode.InvalidProvenance, rec.FamilyKey, false,
                rec.PassBeforePly8, rec.ForcedPassImmediatelyAfterPly8, rec.TotalForcedPassesInTranscript > 0, true,
                $"GameId mismatch: expected 0x{expectedGameId:x16}, stored 0x{storedProv.GameId:x16}.");
        }

        if (storedProv.TeacherConfigHash != expectedConvertConfigHash)
        {
            return new V0002RowReplayResult(false, StreamFaultCode.InvalidProvenance, rec.FamilyKey, false,
                rec.PassBeforePly8, rec.ForcedPassImmediatelyAfterPly8, rec.TotalForcedPassesInTranscript > 0, true,
                "TeacherConfigHash disagrees with ConvertCommand config hash.");
        }

        if (storedProv.FamilyKey != rec.FamilyKey)
        {
            return new V0002RowReplayResult(false, StreamFaultCode.InvalidProvenance, rec.FamilyKey, false,
                rec.PassBeforePly8, rec.ForcedPassImmediatelyAfterPly8, rec.TotalForcedPassesInTranscript > 0, true,
                "Stored provenance FamilyKey disagrees with independently recovered pre-pass placement-8 FamilyKey.");
        }

        if (!manifest.TryGetEntry(rec.FamilyKey, out FamilyManifestEntry? entry) || entry.Role != storedProv.Role)
        {
            return new V0002RowReplayResult(false, StreamFaultCode.RoleManifestMismatch, rec.FamilyKey, false,
                rec.PassBeforePly8, rec.ForcedPassImmediatelyAfterPly8, rec.TotalForcedPassesInTranscript > 0, true,
                "Manifest role disagrees with stored provenance role.");
        }

        // Replay the entire game identically to ConvertCommand.ReadGames to verify position, score, side, PassFlags, RootId, SamplingProb.
        string record = transcript.Trim();
        Board board = Board.Initial;
        Player toMove = Player.Black;
        bool passBeforeFam = false;
        var positions = new List<(ulong Own, ulong Opp, Player ToMove, byte PassFlags)>(60);
        int totalPlies = record.Length / 2;
        for (int ply = 0; ply < totalPlies; ply++)
        {
            bool forcedPass = false;
            if (!board.HasLegalMove(toMove))
            {
                toMove = toMove.Opponent();
                forcedPass = true;
                if (ply < Provenance.FamilyPly)
                {
                    passBeforeFam = true;
                }
            }

            Square.TryParse(record.Substring(2 * ply, 2).ToLowerInvariant(), out Square? sq);
            if (ply >= randomMoves)
            {
                byte pflags = (byte)((forcedPass ? 1 : 0) | (passBeforeFam ? 2 : 0));
                positions.Add((board.Discs(toMove), board.Discs(toMove.Opponent()), toMove, pflags));
            }

            board = board.Play(toMove, sq!.Value);
            toMove = toMove.Opponent();
        }

        int blackFinal = LabeledData.FinalScore(board.Discs(Player.Black), board.Discs(Player.White));
        uint rootIdx = 0;
        foreach (var pos in positions)
        {
            int discs = BitOperations.PopCount(pos.Own | pos.Opp);
            double available = Math.Max(1, discs - 4 - 8 + 1) * (double)V0002GamesPerFolder;
            double keep = Math.Min(1.0, cap / available);
            if (keep < 1.0 && TrainingData.Hash((ulong)fileId, (ulong)lineNo, (ulong)discs) >= keep * ulong.MaxValue)
            {
                continue;
            }

            uint thisRootId = rootIdx++;
            if (discs != expectedDiscs)
            {
                continue;
            }

            sbyte expectedScore = (sbyte)(pos.ToMove == Player.Black ? blackFinal : -blackFinal);
            byte expectedSide = pos.ToMove == Player.Black ? (byte)0 : (byte)1;
            float expectedProb = (float)keep;

            if (pos.Own == storedSample.Own
                && pos.Opp == storedSample.Opponent
                && expectedScore == storedSample.Score
                && expectedSide == storedProv.ActualSide
                && pos.PassFlags == storedProv.PassFlags
                && thisRootId == storedProv.RootId
                && storedProv.SamplingProb.Equals(expectedProb)
                && storedProv.Stage == expectedDiscs
                && storedProv.Kind == (byte)LabeledKind.GameEnd
                && storedProv.Source == (byte)LabeledSource.RelabeledEgaroucid
                && storedProv.ChildSquare == ProvenanceRecord.RootChildSquare)
            {
                return new V0002RowReplayResult(
                    true, null, rec.FamilyKey,
                    HadForcedPassAtRow: (pos.PassFlags & 1) != 0,
                    PassBeforePly8: rec.PassBeforePly8,
                    ForcedPassImmediatelyAfterPly8: rec.ForcedPassImmediatelyAfterPly8,
                    TranscriptHadAnyForcedPass: rec.TotalForcedPassesInTranscript > 0,
                    AllInitialD4TranscriptSymmetriesMatched: true,
                    Error: null);
            }

            return new V0002RowReplayResult(
                false, StreamFaultCode.InvalidProvenance, rec.FamilyKey,
                HadForcedPassAtRow: (pos.PassFlags & 1) != 0,
                PassBeforePly8: rec.PassBeforePly8,
                ForcedPassImmediatelyAfterPly8: rec.ForcedPassImmediatelyAfterPly8,
                TranscriptHadAnyForcedPass: rec.TotalForcedPassesInTranscript > 0,
                AllInitialD4TranscriptSymmetriesMatched: true,
                Error: $"Replayed row at D{expectedDiscs:00} disagreed with stored sample/sidecar (side/score/passFlags/rootId/samplingProb/board).");
        }

        return new V0002RowReplayResult(
            false, StreamFaultCode.InvalidProvenance, rec.FamilyKey, false,
            rec.PassBeforePly8, rec.ForcedPassImmediatelyAfterPly8, rec.TotalForcedPassesInTranscript > 0, true,
            $"No kept position at D{expectedDiscs:00} produced by replaying transcript under thinning cap={cap}.");
    }

    // =========================================================================
    // 3. EXACT SIBLING PARENT RECONSTRUCTION (RETURNING ALL VALID CANDIDATES)
    // =========================================================================

    /// <summary>
    /// Validates a <see cref="SiblingGroup"/> + lockstep <see cref="ProvenanceRecord"/> slice and reconstructs ALL
    /// mathematically valid parent bitboards (1 for unique parents, 2–4 for the rare mathematically non-unique
    /// inverse parents), while failing closed on any child transposition, wrong side, incomplete legal move set,
    /// duplicate square, or provenance mismatch.
    /// </summary>
    public static AllParentsReconstructionResult ReconstructAllValidParentsStrict(
        SiblingGroup group,
        ReadOnlySpan<ProvenanceRecord> provs,
        int expectedDiscs,
        Split expectedSplit,
        FamilyRole expectedRole,
        int expectedShardId,
        FamilyPartitionManifest manifest,
        string relativeFile)
    {
        int n = group.Children.Length;
        if (n < 2)
        {
            return new AllParentsReconstructionResult(false, StreamFaultCode.IncompleteLegalMoveSet, [], [],
                $"Sibling group in '{relativeFile}' has fewer than 2 children ({n}).");
        }

        if (provs.Length != n)
        {
            return new AllParentsReconstructionResult(false, StreamFaultCode.SidecarCountMismatch, [], [],
                $"Sibling provenance slice length {provs.Length} != child count {n} in '{relativeFile}'.");
        }

        if (group.ChildDiscs != expectedDiscs)
        {
            return new AllParentsReconstructionResult(false, StreamFaultCode.InvalidSiblingGroup, [], [],
                $"Sibling header ChildDiscs={group.ChildDiscs} != expected D={expectedDiscs} in '{relativeFile}'.");
        }

        if (expectedDiscs < 12)
        {
            return new AllParentsReconstructionResult(false, StreamFaultCode.PrePly8Rejected, [], [],
                $"Pre-ply-8 sibling group D={expectedDiscs} rejected in '{relativeFile}'.");
        }

        BoardKey firstFam = provs[0].FamilyKey;
        ulong firstGameId = provs[0].GameId;
        uint firstRootId = provs[0].RootId;
        byte firstSide = provs[0].ActualSide;
        ulong firstTeacherHash = provs[0].TeacherConfigHash;

        ulong childSqMask = 0;
        var childParentOccs = new ulong[n];
        int wrongSideSwapCount = 0;
        int missingSquareCount = 0;

        for (int i = 0; i < n; i++)
        {
            LabeledSample c = group.Children[i];
            ProvenanceRecord pr = provs[i];

            if ((c.Own & c.Opponent) != 0 || c.Discs != expectedDiscs)
            {
                return new AllParentsReconstructionResult(false, StreamFaultCode.InvalidSiblingGroup, [], [],
                    $"Sibling child {i} bitboard overlap or disc count mismatch in '{relativeFile}'.");
            }

            if (pr.Stage != expectedDiscs)
            {
                return new AllParentsReconstructionResult(false, StreamFaultCode.EqualLengthSidecarSwap, [], [],
                    $"Sibling child {i} Stage={pr.Stage} != expected D={expectedDiscs} in '{relativeFile}'.");
            }

            if (pr.SplitId != (byte)expectedSplit || pr.Role != expectedRole)
            {
                return new AllParentsReconstructionResult(false, StreamFaultCode.WrongRole, [], [],
                    $"Sibling child {i} Split/Role disagrees with expected in '{relativeFile}'.");
            }

            if (!manifest.TryGetEntry(pr.FamilyKey, out FamilyManifestEntry? me) || me.Role != expectedRole)
            {
                return new AllParentsReconstructionResult(false, StreamFaultCode.RoleManifestMismatch, [], [],
                    $"Sibling child {i} family missing or role disagrees with manifest in '{relativeFile}'.");
            }

            if (pr.ActualSide > 1 || pr.ActualSide != firstSide)
            {
                return new AllParentsReconstructionResult(false, StreamFaultCode.WrongSide, [], [],
                    $"Sibling child {i} ActualSide invalid or disagrees with group side in '{relativeFile}'.");
            }

            if (pr.FamilyKey != firstFam || pr.GameId != firstGameId || pr.RootId != firstRootId || pr.TeacherConfigHash != firstTeacherHash)
            {
                return new AllParentsReconstructionResult(false, StreamFaultCode.InvalidSiblingGroup, [], [],
                    $"Sibling child {i} intra-group provenance mismatch (family/game/root/teacher) in '{relativeFile}'.");
            }

            if (pr.TeacherConfigHash == 0)
            {
                return new AllParentsReconstructionResult(false, StreamFaultCode.InvalidProvenance, [], [],
                    $"Sibling child {i} has zero TeacherConfigHash in '{relativeFile}'.");
            }

            if (expectedShardId >= 0 && (int)(pr.GameId >> 32) != expectedShardId)
            {
                return new AllParentsReconstructionResult(false, StreamFaultCode.InvalidProvenance, [], [],
                    $"Sibling child {i} GameId shard={(int)(pr.GameId >> 32)} != expected shard {expectedShardId} in '{relativeFile}'.");
            }

            if (pr.RootId >= 64)
            {
                return new AllParentsReconstructionResult(false, StreamFaultCode.InvalidProvenance, [], [],
                    $"Sibling child {i} RootId={pr.RootId} out of bounds in '{relativeFile}'.");
            }

            if (pr.Kind != (byte)c.Kind || pr.Source != (byte)c.Source || pr.AchievedDepth != c.Depth || pr.UncertaintyCenti != c.UncertaintyCenti)
            {
                return new AllParentsReconstructionResult(false, StreamFaultCode.EqualLengthSidecarSwap, [], [],
                    $"Sibling child {i} sidecar metadata disagrees with sample in '{relativeFile}'.");
            }

            if (c.Source != LabeledSource.SelfPlaySibling)
            {
                return new AllParentsReconstructionResult(false, StreamFaultCode.InvalidProvenance, [], [],
                    $"Sibling child {i} has unexpected source {c.Source} (expected SelfPlaySibling) in '{relativeFile}'.");
            }

            if (pr.ChildSquare >= 64)
            {
                return new AllParentsReconstructionResult(false, StreamFaultCode.EqualLengthSidecarSwap, [], [],
                    $"Sibling child {i} has invalid ChildSquare={pr.ChildSquare} in '{relativeFile}'.");
            }

            ulong sqBit = 1UL << pr.ChildSquare;
            if ((childSqMask & sqBit) != 0)
            {
                return new AllParentsReconstructionResult(false, StreamFaultCode.DuplicateChildSquare, [], [],
                    $"Duplicate ChildSquare {pr.ChildSquare} in '{relativeFile}'.");
            }

            childSqMask |= sqBit;
            childParentOccs[i] = (c.Own | c.Opponent) & ~sqBit;

            if ((c.Own & sqBit) != 0 && (c.Opponent & sqBit) == 0)
            {
                wrongSideSwapCount++;
            }
            else if ((c.Opponent & sqBit) == 0)
            {
                missingSquareCount++;
            }

            // Forced-pass flag verification on child board.
            if (ClassifyPassState(c.Own, c.Opponent) == PassState.OwnMustPass && (c.Flags & 1) == 0)
            {
                return new AllParentsReconstructionResult(false, StreamFaultCode.WrongSide, [], [],
                    $"Sibling child {i} has forced pass without forced-pass flag in '{relativeFile}'.");
            }
        }

        bool occAllMatch = true;
        ulong pOcc = childParentOccs[0];
        for (int i = 1; i < n; i++)
        {
            if (childParentOccs[i] != pOcc)
            {
                occAllMatch = false;
                break;
            }
        }

        if (!occAllMatch)
        {
            return new AllParentsReconstructionResult(false, StreamFaultCode.ChildTransposition, [], [],
                $"Sibling children disagree on common parent occupancy/orientation in '{relativeFile}'.");
        }

        if (wrongSideSwapCount > 0)
        {
            return new AllParentsReconstructionResult(false, StreamFaultCode.WrongSide, [], [],
                $"Sibling child stored in swapped perspective in '{relativeFile}'.");
        }

        if (missingSquareCount > 0)
        {
            return new AllParentsReconstructionResult(false, StreamFaultCode.EqualLengthSidecarSwap, [], [],
                $"Sibling child placed square missing from bitboard in '{relativeFile}'.");
        }

        if ((pOcc & childSqMask) != 0 || BitOperations.PopCount(pOcc) + 1 != expectedDiscs)
        {
            return new AllParentsReconstructionResult(false, StreamFaultCode.InvalidSiblingGroup, [], [],
                $"Sibling parent occupancy invalid in '{relativeFile}'.");
        }

        ulong sureOpp = 0;
        for (int i = 0; i < n; i++)
        {
            sureOpp |= group.Children[i].Own;
        }

        ulong candOwn = pOcc & ~sureOpp;

        static bool MatchesChildren(SiblingGroup grp, ReadOnlySpan<ProvenanceRecord> pSpan, ulong pOwn, ulong pOpp)
        {
            for (int i = 0; i < grp.Children.Length; i++)
            {
                int sq = pSpan[i].ChildSquare;
                ulong fl = Bitboards.Flips(pOwn, pOpp, sq);
                if (fl == 0) return false;
                if (grp.Children[i].Own != (pOpp ^ fl) || grp.Children[i].Opponent != (pOwn ^ fl ^ (1UL << sq)))
                {
                    return false;
                }
            }

            return true;
        }

        var validOwns = new List<ulong>(4);
        var validOpps = new List<ulong>(4);
        bool foundIncomplete = false;

        void TryCand(ReadOnlySpan<ProvenanceRecord> pSpan, ulong tryOwn, ulong tryOpp)
        {
            if (!MatchesChildren(group, pSpan, tryOwn, tryOpp)) return;
            ulong legal = Bitboards.LegalMoves(tryOwn, tryOpp);
            if (legal == childSqMask)
            {
                validOwns.Add(tryOwn);
                validOpps.Add(tryOpp);
            }
            else if ((legal & childSqMask) == childSqMask && (legal & ~childSqMask) != 0)
            {
                foundIncomplete = true;
            }
        }

        TryCand(provs, candOwn, sureOpp);

        // Always inspect common queen-ray bits when validOwns.Count == 0; notice that when candOwn matches directly,
        // flipping any disc from candOwn -> sureOpp CANNOT also match unless that disc lies on every child's flip ray.
        ulong commonRayMask = ulong.MaxValue;
        ulong m = childSqMask;
        while (m != 0)
        {
            int sq = BitOperations.TrailingZeroCount(m);
            m &= m - 1;
            commonRayMask &= QueenRayMask(sq);
        }

        ulong ambiguous = candOwn & commonRayMask;
        int ambCount = BitOperations.PopCount(ambiguous);
        if (ambCount is > 0 and <= 16)
        {
            Span<int> ambSquares = stackalloc int[ambCount];
            int k = 0;
            ulong a = ambiguous;
            while (a != 0)
            {
                ambSquares[k++] = BitOperations.TrailingZeroCount(a);
                a &= a - 1;
            }

            int limit = 1 << ambCount;
            for (int mask = 1; mask < limit; mask++)
            {
                ulong flipToOpp = 0;
                for (int b = 0; b < ambCount; b++)
                {
                    if (((mask >> b) & 1) != 0)
                    {
                        flipToOpp |= 1UL << ambSquares[b];
                    }
                }

                TryCand(provs, candOwn ^ flipToOpp, sureOpp | flipToOpp);
            }
        }

        if (validOwns.Count > 0)
        {
            return new AllParentsReconstructionResult(true, null, validOwns.ToArray(), validOpps.ToArray(), null);
        }

        if (foundIncomplete)
        {
            return new AllParentsReconstructionResult(false, StreamFaultCode.IncompleteLegalMoveSet, [], [],
                $"Sibling group has incomplete legal move set in '{relativeFile}'.");
        }

        return new AllParentsReconstructionResult(false, StreamFaultCode.InvalidSiblingGroup, [], [],
            $"No valid parent reconstructs all sibling children in '{relativeFile}'.");
    }

    private static ulong QueenRayMask(int sq)
    {
        int r0 = sq >> 3;
        int c0 = sq & 7;
        ulong mask = 0;
        ReadOnlySpan<int> dr = [-1, -1, -1, 0, 0, 1, 1, 1];
        ReadOnlySpan<int> dc = [-1, 0, 1, -1, 1, -1, 0, 1];
        for (int d = 0; d < 8; d++)
        {
            int r = r0 + dr[d];
            int c = c0 + dc[d];
            while (r is >= 0 and < 8 && c is >= 0 and < 8)
            {
                mask |= 1UL << ((r << 3) | c);
                r += dr[d];
                c += dc[d];
            }
        }

        return mask;
    }

    // =========================================================================
    // 4. FULL READ-ONLY BLIND-SAFE LINEAGE & TRANSPOSITION AUDIT ENGINE
    // =========================================================================

    internal sealed record ShardGroupSummary(
        string DirectoryLabel,
        string Prefix,
        string SplitName,
        string RoleScope,
        string Format,
        string ShardTag,
        int ShardsExpected,
        int ShardsFound,
        int ShardsChecked,
        int MinDiscs,
        int MaxDiscs,
        long ExpectedRecords,
        long FoundRecords,
        long CheckedRecords,
        long ExpectedGroups,
        long FoundGroups,
        long CheckedGroups,
        long TruncatedFiles,
        long TrailingByteSibFiles,
        long SidecarCountMismatches,
        long FieldErrors,
        long RoleManifestErrors,
        int DistinctTeacherHashes,
        string TeacherHashInventorySha256);

    internal sealed record V0002TranscriptAuditSummary(
        int TotalRequested,
        int TotalVerified,
        int TotalFailed,
        int ShortOrPre8Rejected,
        int D4SymmetryChecksPassed,
        int ForcedPassRowsVerified,
        int PassBeforePly8RowsVerified,
        int ForcedPassImmediatelyAfterPly8RowsVerified,
        int TranscriptsWithAnyForcedPassVerified,
        int PartitionPly8FamiliesWithZeroBlackMoves,
        long BgTotalRowsWithForcedPassFlag,
        long BgTotalRowsWithPassBeforePly8Flag,
        long BgD12RowsWithForcedPassFlag,
        Dictionary<string, int> VerifiedByRole,
        Dictionary<string, int> FailedByRole);

    internal sealed record RoleLineageAndExclusionDigest(
        string RoleName,
        string TierName,
        long TotalRowsChecked,
        long TotalSibGroupsChecked,
        long RowsExcludedByHigherTiersDirectD4,
        long RowsExcludedByHigherTiersPassCont,
        long RowsExcludedTotal,
        long SibGroupsExcludedByParent,
        long SibGroupsExcludedByChild,
        long SibGroupsExcludedTotal,
        long RowsDroppedForLowerTierTrain,
        long RowsAcceptedPostExclusion,
        long SibGroupsAcceptedPostExclusion,
        long ResidualHigherTierOverlapsPostExclusion,
        string LineagePreExclusionSha256,
        string ExclusionDecisionsSha256,
        string AcceptedPostExclusionSha256);

    internal sealed record TranspositionMatrixReport(
        Dictionary<string, long> CrossRoleDirectD4,
        Dictionary<string, long> CrossRolePassContinuation,
        Dictionary<string, long> PassContinuationSignChecks,
        Dictionary<string, long> CrossRoundPairwiseTrainUniqueBoards,
        Dictionary<string, long> TrainUniqueBoardsByRoundMultiplicity,
        Dictionary<string, long> CrossRoundPairwiseTrainSibParents,
        Dictionary<string, long> CrossRoundValEarlyStopUniqueBoards,
        Dictionary<string, long> CrossFold2ParityTrain,
        Dictionary<string, long> CrossFold5Train,
        Dictionary<string, long> SiblingParentAndChildTranspositions,
        Dictionary<string, long> OneSidedPassBoardCountsByRoleAndFormat);

    internal sealed record FullLineageAuditReport(
        string SchemaVersion,
        string GeneratedUtc,
        double ElapsedSeconds,
        bool ReadOnlyCorpusVerified,
        bool BlindSafeOutputVerified,
        bool AsymmetricExclusionVerified,
        string Status,
        string ManifestSha256,
        string ChecksumListSha256,
        string PanelsManifestSha256,
        int LockEntriesVerified,
        int LockEntriesExpected,
        int PartitionFamilies,
        int PanelsChecked,
        long TotalPanelStarts,
        string BgAllDataSha256,
        string BgAllProvSha256,
        string DeepCombinedUnionSha256,
        string AllShardsTableSha256,
        int TotalShardsExpected,
        int TotalShardsFound,
        int TotalShardsChecked,
        long TotalBgRowsChecked,
        long TotalDeepLabRowsChecked,
        long TotalDeepSibGroupsChecked,
        long TotalDeepSibChildrenChecked,
        long TotalRowsChecked,
        long TotalFieldErrors,
        long TotalRoleManifestErrors,
        long TotalTeacherHashErrors,
        long TotalSideErrors,
        long TotalShardGameRootErrors,
        long TotalPrePly8Rows,
        long TotalOpeningBookRows,
        long TotalSibUniqueParents,
        long TotalSibAmbiguousParents,
        long TotalSibCorruptGroups,
        long TotalGenuineExactRows,
        long TotalMidgameSentinelExactRows,
        long TotalGenuineExactDirectConflicts,
        long TotalGenuineExactPassContSignConflicts,
        long TotalMidgameSentinelExactConflicts,
        IReadOnlyList<ShardGroupSummary> ShardGroups,
        V0002TranscriptAuditSummary V0002TranscriptAudit,
        TranspositionMatrixReport Transpositions,
        IReadOnlyList<RoleLineageAndExclusionDigest> PerRoleDigests,
        IReadOnlyList<Dictionary<string, object>> PerDiscLineageSummaries,
        IReadOnlyList<string> Errors);

    private sealed class DeepFileMeta
    {
        public required int DirIdx { get; init; }
        public required int ShardRunIdx { get; init; }
        public required string DirLabel { get; init; }
        public required string FullPath { get; init; }
        public required string FileName { get; init; }
        public required string Prefix { get; init; }
        public required Split Split { get; init; }
        public required FamilyRole Role { get; init; }
        public required ShardFormat Format { get; init; }
        public required int Discs { get; init; }
        public required int ShardId { get; init; }
        public required string ShardTag { get; init; }
        public long ExpectedRecords;
        public long ExpectedGroups;
        public string DataSha256 = "";
        public string ProvSha256 = "";
    }

    private sealed class SibGroupMeta
    {
        public required int DirIdx { get; init; }
        public required int ShardIndexInRun { get; init; }
        public required long GroupIndex { get; init; }
        public required Split Split { get; init; }
        public required FamilyRole Role { get; init; }
        public required int ChildDiscs { get; init; }
        public required int ChildCount { get; init; }
        public required ulong FamilyHash { get; init; }
        public required ulong[] CandParentOwns { get; init; }
        public required ulong[] CandParentOpps { get; init; }
        public bool ParentExcludedDirectD4;
        public bool ParentExcludedPassCont;
        public byte ParentExclusionReason;
    }

    private sealed class GroupTracker
    {
        public required string DirLabel;
        public required string Prefix;
        public required string SplitName;
        public required string RoleScope;
        public required string Format;
        public required string ShardTag;
        public int ShardsExpected;
        public int ShardsFound;
        public int ShardsChecked;
        public int MinDiscs = int.MaxValue;
        public int MaxDiscs;
        public long ExpectedRecords;
        public long FoundRecords;
        public long CheckedRecords;
        public long ExpectedGroups;
        public long FoundGroups;
        public long CheckedGroups;
        public long TruncatedFiles;
        public long TrailingByteSibFiles;
        public long SidecarCountMismatches;
        public long FieldErrors;
        public long RoleManifestErrors;
        public readonly HashSet<ulong> TeacherHashes = [];
    }

    private sealed class RoleDigestTracker : IDisposable
    {
        public readonly string RoleName;
        public readonly string TierName;
        public long TotalRowsChecked;
        public long TotalSibGroupsChecked;
        public long RowsExcludedDirectD4;
        public long RowsExcludedPassCont;
        public long SibGroupsExcludedByParent;
        public long SibGroupsExcludedByChild;
        public long SibGroupsExcludedTotal;
        public long RowsDroppedForLowerTierTrain { get; set; }
        public long RowsAcceptedPostExclusion;
        public long SibGroupsAcceptedPostExclusion;
        public long ResidualHigherTierOverlapsPostExclusion;

        private readonly IncrementalHash _preHash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        private readonly IncrementalHash _exclHash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        private readonly IncrementalHash _accHash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        private readonly byte[] _buf = new byte[32];

        public RoleDigestTracker(string roleName, string tierName)
        {
            RoleName = roleName;
            TierName = tierName;
            byte[] hdr = Encoding.UTF8.GetBytes($"CTL04_LINEAGE_ROLE_V1|{roleName}|{tierName}\n");
            _preHash.AppendData(hdr);
            _exclHash.AppendData(hdr);
            _accHash.AppendData(hdr);
        }

        public void RecordRow(int dirIdx, int shardIdx, byte formatCode, int discs, long origRowIdx, bool excluded, byte exclReason, bool isPassCont)
        {
            TotalRowsChecked++;
            BinaryPrimitives.WriteInt32LittleEndian(_buf.AsSpan(0, 4), dirIdx);
            BinaryPrimitives.WriteInt32LittleEndian(_buf.AsSpan(4, 4), shardIdx);
            _buf[8] = formatCode;
            _buf[9] = (byte)discs;
            _buf[10] = excluded ? (byte)1 : (byte)0;
            _buf[11] = exclReason;
            BinaryPrimitives.WriteInt64LittleEndian(_buf.AsSpan(12, 8), origRowIdx);
            _buf[20] = isPassCont ? (byte)1 : (byte)0;

            _preHash.AppendData(_buf.AsSpan(0, 20));
            if (excluded)
            {
                if (isPassCont) RowsExcludedPassCont++; else RowsExcludedDirectD4++;
                _exclHash.AppendData(_buf.AsSpan(0, 21));
            }
            else
            {
                RowsAcceptedPostExclusion++;
                _accHash.AppendData(_buf.AsSpan(0, 20));
            }
        }

        public void RecordSibGroup(int dirIdx, int shardIdx, int childDiscs, long origGroupIdx, int childCount, bool parentExcl, bool childExcl, byte exclReason)
        {
            TotalSibGroupsChecked++;
            bool excl = parentExcl || childExcl;
            BinaryPrimitives.WriteInt32LittleEndian(_buf.AsSpan(0, 4), dirIdx);
            BinaryPrimitives.WriteInt32LittleEndian(_buf.AsSpan(4, 4), shardIdx);
            _buf[8] = 3; // sib group
            _buf[9] = (byte)childDiscs;
            _buf[10] = excl ? (byte)1 : (byte)0;
            _buf[11] = exclReason;
            BinaryPrimitives.WriteInt64LittleEndian(_buf.AsSpan(12, 8), origGroupIdx);
            BinaryPrimitives.WriteInt32LittleEndian(_buf.AsSpan(20, 4), childCount);

            _preHash.AppendData(_buf.AsSpan(0, 24));
            if (excl)
            {
                if (parentExcl) SibGroupsExcludedByParent++;
                if (childExcl) SibGroupsExcludedByChild++;
                SibGroupsExcludedTotal++;
                _exclHash.AppendData(_buf.AsSpan(0, 24));
            }
            else
            {
                SibGroupsAcceptedPostExclusion++;
                _accHash.AppendData(_buf.AsSpan(0, 24));
            }
        }

        public RoleLineageAndExclusionDigest FinalizeReport() => new(
            RoleName: RoleName,
            TierName: TierName,
            TotalRowsChecked: TotalRowsChecked,
            TotalSibGroupsChecked: TotalSibGroupsChecked,
            RowsExcludedByHigherTiersDirectD4: RowsExcludedDirectD4,
            RowsExcludedByHigherTiersPassCont: RowsExcludedPassCont,
            RowsExcludedTotal: RowsExcludedDirectD4 + RowsExcludedPassCont,
            SibGroupsExcludedByParent: SibGroupsExcludedByParent,
            SibGroupsExcludedByChild: SibGroupsExcludedByChild,
            SibGroupsExcludedTotal: SibGroupsExcludedTotal,
            RowsDroppedForLowerTierTrain: RowsDroppedForLowerTierTrain,
            RowsAcceptedPostExclusion: RowsAcceptedPostExclusion,
            SibGroupsAcceptedPostExclusion: SibGroupsAcceptedPostExclusion,
            ResidualHigherTierOverlapsPostExclusion: ResidualHigherTierOverlapsPostExclusion,
            LineagePreExclusionSha256: Convert.ToHexString(_preHash.GetHashAndReset()),
            ExclusionDecisionsSha256: Convert.ToHexString(_exclHash.GetHashAndReset()),
            AcceptedPostExclusionSha256: Convert.ToHexString(_accHash.GetHashAndReset()));

        public void Dispose()
        {
            _preHash.Dispose();
            _exclHash.Dispose();
            _accHash.Dispose();
        }
    }

    private sealed record V0002TargetSample(
        string RoleName,
        int Discs,
        int FileId,
        int LineNo,
        Sample Sample,
        ProvenanceRecord Prov,
        bool TargetedForcedPass);

    /// <summary>
    /// Executes the full read-only, blind-safe lineage &amp; transposition audit over <paramref name="manifestsDir"/>,
    /// <paramref name="bgDir"/>, <paramref name="deepDirs"/>, and <paramref name="rawV0002Root"/>.
    /// Zero writes to any corpus directory; zero protected keys, rows, starts, outcomes, or private paths emitted.
    /// </summary>
    public static FullLineageAuditReport RunFullLineageAudit(
        string manifestsDir,
        string bgDir,
        string[] deepDirs,
        string? rawV0002Root,
        int v0002PerDiscTrain = 40,
        int v0002PerDiscOtherPermitted = 10,
        int v0002ForcedPassCap = 1000,
        int workers = 8,
        bool requireCompleteManifest = true)
    {
        var sw = Stopwatch.StartNew();
        var errors = new List<string>();
        var crossRoleDirect = new Dictionary<string, long>(StringComparer.Ordinal);
        var crossRolePassCont = new Dictionary<string, long>(StringComparer.Ordinal);
        var passSignChecks = new Dictionary<string, long>(StringComparer.Ordinal);
        var crossRoundPairTrain = new Dictionary<string, long>(StringComparer.Ordinal);
        var trainRoundMult = new Dictionary<string, long>(StringComparer.Ordinal);
        var crossRoundPairSibParents = new Dictionary<string, long>(StringComparer.Ordinal);
        var crossRoundValEs = new Dictionary<string, long>(StringComparer.Ordinal);
        var crossFold2 = new Dictionary<string, long>(StringComparer.Ordinal);
        var crossFold5 = new Dictionary<string, long>(StringComparer.Ordinal);
        var sibParentChildTrans = new Dictionary<string, long>(StringComparer.Ordinal);
        var passBoardCounts = new Dictionary<string, long>(StringComparer.Ordinal);

        static void Inc(Dictionary<string, long> map, string key, long delta = 1) =>
            map[key] = map.GetValueOrDefault(key) + delta;

        // ---------------------------------------------------------------------
        // Step 1: Load & verify T-LOCK manifests, panels, and exposed dev .sib
        // ---------------------------------------------------------------------
        string partPath = Path.Combine(manifestsDir, "ply8_family_partition.tsv");
        FamilyPartitionManifest manifest = FamilyPartitionManifest.Load(partPath, requireComplete: requireCompleteManifest);

        int partitionPly8ZeroBlackMoves = 0;
        foreach (FamilyManifestEntry me in manifest.Entries)
        {
            if (Bitboards.LegalMoves(me.Key.MinOwn, me.Key.MinOpp) == 0)
            {
                partitionPly8ZeroBlackMoves++;
            }
        }

        var protPanelStartsByD = new Dictionary<int, HashSet<BoardKey>>();
        var protPanelStartPassByD = new Dictionary<int, HashSet<BoardKey>>();
        var protPanelChild1ByD = new Dictionary<int, HashSet<BoardKey>>();
        var protPanelChild1PassByD = new Dictionary<int, HashSet<BoardKey>>();
        var pilotStartsByD = new Dictionary<int, HashSet<BoardKey>>();
        var pilotChild1ByD = new Dictionary<int, HashSet<BoardKey>>();
        var devPanelStartsByD = new Dictionary<int, HashSet<BoardKey>>();
        var devPanelChild1ByD = new Dictionary<int, HashSet<BoardKey>>();
        var devSibChildrenByD = new Dictionary<int, HashSet<BoardKey>>();
        var devSibChildPassByD = new Dictionary<int, HashSet<BoardKey>>();

        var lockDummyStarts = new Dictionary<int, HashSet<BoardKey>>();
        var lockDummyChild1 = new Dictionary<int, HashSet<BoardKey>>();
        BlindAuditCommand.LockAuditReport lockReport = BlindAuditCommand.AuditManifests(manifestsDir, manifest, lockDummyStarts, lockDummyChild1);
        if (lockReport.Status != "verified")
        {
            errors.Add($"T-LOCK continuity check failed: {string.Join("; ", lockReport.Errors)}");
        }

        LoadPanelAndExposedDevBoards(
            manifestsDir,
            manifest,
            protPanelStartsByD, protPanelStartPassByD,
            protPanelChild1ByD, protPanelChild1PassByD,
            pilotStartsByD, pilotChild1ByD,
            devPanelStartsByD, devPanelChild1ByD,
            devSibChildrenByD, devSibChildPassByD,
            errors);

        // ---------------------------------------------------------------------
        // Step 2: Reconcile sp05-bin-v7 expected = found = checked + flat check
        // ---------------------------------------------------------------------
        string bgManifestJsonPath = Path.Combine(bgDir, "manifest.json");
        string bgManifestTxtPath = Path.Combine(bgDir, "manifest.txt");
        if (!File.Exists(bgManifestJsonPath) || !File.Exists(bgManifestTxtPath))
        {
            throw new StreamContractViolationException(StreamFaultCode.MissingShard, "Missing manifest.json or manifest.txt in background directory.");
        }

        var bgShardSpecs = new List<(string File, string Prefix, int Discs, long Positions, string Sha256, long ProvRecords, string ProvSha256)>();
        bool include0001;
        int convertCap;
        string expectedAllDataSha;
        using (JsonDocument bgDoc = JsonDocument.Parse(File.ReadAllText(bgManifestJsonPath)))
        {
            JsonElement r = bgDoc.RootElement;
            include0001 = r.GetProperty("include_0001").GetBoolean();
            convertCap = r.GetProperty("cap_per_discs").GetInt32();
            expectedAllDataSha = (r.GetProperty("all_data_sha256").GetString() ?? "").ToLowerInvariant();
            foreach (JsonElement f in r.GetProperty("files").EnumerateArray())
            {
                bgShardSpecs.Add((
                    f.GetProperty("file").GetString() ?? "",
                    f.GetProperty("prefix").GetString() ?? "",
                    f.GetProperty("discs").GetInt32(),
                    f.GetProperty("positions").GetInt64(),
                    (f.GetProperty("sha256").GetString() ?? "").ToLowerInvariant(),
                    f.GetProperty("prov_records").GetInt64(),
                    (f.GetProperty("prov_sha256").GetString() ?? "").ToLowerInvariant()));
            }
        }

        if (include0001)
        {
            errors.Add("sp05-bin-v7 manifest has include_0001=true (v0002-only required).");
        }

        // Flat directory check on bgDir.
        string[] bgSubdirs = Directory.GetDirectories(bgDir, "*", SearchOption.AllDirectories);
        if (bgSubdirs.Length > 0)
        {
            errors.Add($"sp05-bin-v7 contains {bgSubdirs.Length} unexpected subdirectories.");
        }

        var bgExpectedNames = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { "manifest.txt", "manifest.json" };
        foreach (var sp in bgShardSpecs)
        {
            bgExpectedNames.Add(sp.File);
            bgExpectedNames.Add(sp.File + ".prov");
        }

        foreach (string df in Directory.GetFiles(bgDir, "*", SearchOption.TopDirectoryOnly))
        {
            string name = Path.GetFileName(df);
            if (!bgExpectedNames.Contains(name))
            {
                errors.Add($"Unexpected extra file in sp05-bin-v7: {name}");
            }
        }

        var bgHashes = new (string DataSha, string ProvSha, long DataRows, long ProvRows, bool Trunc)[bgShardSpecs.Count];
        Parallel.For(0, bgShardSpecs.Count, new ParallelOptions { MaxDegreeOfParallelism = workers }, i =>
        {
            var sp = bgShardSpecs[i];
            string dp = Path.Combine(bgDir, sp.File);
            string pp = dp + ".prov";
            if (!File.Exists(dp) || !File.Exists(pp))
            {
                bgHashes[i] = ("", "", -1, -1, true);
                return;
            }

            long dLen = new FileInfo(dp).Length;
            long pLen = new FileInfo(pp).Length;
            bool trunc = dLen == 0 || pLen == 0 || (dLen % Sample.Bytes != 0) || (pLen % ProvenanceRecord.Bytes != 0);
            string dSha = Provenance.FileSha256(dp).ToLowerInvariant();
            string pSha = Provenance.FileSha256(pp).ToLowerInvariant();
            bgHashes[i] = (dSha, pSha, dLen / Sample.Bytes, pLen / ProvenanceRecord.Bytes, trunc);
        });

        using var bgAllDataHasher = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        using var bgAllProvHasher = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        using var allShardsTableHasher = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        var groupTrackers = new Dictionary<string, GroupTracker>(StringComparer.Ordinal);
        GroupTracker GetGroup(string dirLabel, string prefix, string splitName, string roleScope, string format, string shardTag)
        {
            string key = $"{dirLabel}|{prefix}|{splitName}|{roleScope}|{format}|{shardTag}";
            if (!groupTrackers.TryGetValue(key, out GroupTracker? gt))
            {
                gt = new GroupTracker
                {
                    DirLabel = dirLabel,
                    Prefix = prefix,
                    SplitName = splitName,
                    RoleScope = roleScope,
                    Format = format,
                    ShardTag = shardTag,
                };
                groupTrackers[key] = gt;
            }

            return gt;
        }

        var bgShardIndexByKey = new Dictionary<(string Prefix, int Discs), int>();
        int totalShardsExpected = 0, totalShardsFound = 0, totalShardsChecked = 0;

        for (int i = 0; i < bgShardSpecs.Count; i++)
        {
            var sp = bgShardSpecs[i];
            var hr = bgHashes[i];
            (Split split, string roleScope) = BgPrefixToSplitAndRoleScope(sp.Prefix);
            GroupTracker gt = GetGroup("sp05-bin-v7", sp.Prefix, split.ToString(), roleScope, "bin", "none");
            gt.ShardsExpected++;
            gt.ExpectedRecords += sp.Positions;
            if (sp.Discs < gt.MinDiscs) gt.MinDiscs = sp.Discs;
            if (sp.Discs > gt.MaxDiscs) gt.MaxDiscs = sp.Discs;
            totalShardsExpected++;

            if (hr.DataRows < 0 || hr.ProvRows < 0)
            {
                errors.Add($"Missing bg shard or sidecar: {sp.File}");
                continue;
            }

            gt.ShardsFound++;
            gt.FoundRecords += hr.DataRows;
            totalShardsFound++;
            if (hr.Trunc)
            {
                gt.TruncatedFiles++;
                errors.Add($"Empty or truncated bg shard pair: {sp.File}");
            }

            if (hr.DataRows != sp.Positions || hr.ProvRows != sp.ProvRecords || hr.DataRows != hr.ProvRows || sp.Positions <= 0)
            {
                gt.SidecarCountMismatches++;
                errors.Add($"Count mismatch in bg shard: {sp.File} (exp={sp.Positions}, data={hr.DataRows}, prov={hr.ProvRows})");
            }

            if (hr.DataSha != sp.Sha256)
            {
                errors.Add($"Data SHA-256 mismatch in bg shard: {sp.File}");
            }

            if (hr.ProvSha != sp.ProvSha256)
            {
                errors.Add($"Prov SHA-256 mismatch in bg shard: {sp.File}.prov");
            }

            bgAllDataHasher.AppendData(Convert.FromHexString(hr.DataSha));
            bgAllProvHasher.AppendData(Convert.FromHexString(hr.ProvSha));
            allShardsTableHasher.AppendData(Encoding.UTF8.GetBytes($"sp05-bin-v7\t{sp.File}\t{sp.Positions}\t{hr.DataSha}\t{hr.ProvSha}\n"));
            bgShardIndexByKey[(sp.Prefix, sp.Discs)] = i;
        }

        string actualBgAllDataSha = Convert.ToHexStringLower(bgAllDataHasher.GetHashAndReset());
        string actualBgAllProvSha = Convert.ToHexStringLower(bgAllProvHasher.GetHashAndReset());
        if (actualBgAllDataSha != expectedAllDataSha)
        {
            errors.Add($"sp05-bin-v7 all_data_sha256 mismatch: expected {expectedAllDataSha[..16]}, got {actualBgAllDataSha[..16]}.");
        }

        // ---------------------------------------------------------------------
        // Step 3: Discover & strictly verify all 4 flat deep directories + pre-scan .sib parents
        // ---------------------------------------------------------------------
        var deepFilesByD = new Dictionary<int, List<DeepFileMeta>>();
        var sibGroupsByParentD = new Dictionary<int, List<SibGroupMeta>>();
        var sibGroupLookup = new Dictionary<(int DirIdx, int ShardIdxInRun, long GroupIdx), SibGroupMeta>();
        using var deepCombinedHasher = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);

        long totalDeepSibGroupsChecked = 0;
        long totalSibUniqueParents = 0;
        long totalSibAmbiguousParents = 0;
        long totalSibCorruptGroups = 0;
        long totalFieldErrors = 0;
        long totalRoleManifestErrors = 0;
        long totalTeacherHashErrors = 0;
        long totalSideErrors = 0;
        long totalShardGameRootErrors = 0;
        long totalPrePly8Rows = 0;
        long totalOpeningBookRows = 0;
        long totalDeepLabRowsChecked = 0;
        long totalDeepSibChildrenChecked = 0;

        string[] roundLabels = new string[1 + deepDirs.Length];
        roundLabels[0] = "sp05-bin-v7";

        int nextShardIdxInRun = bgShardSpecs.Count;

        for (int dIdx = 0; dIdx < deepDirs.Length; dIdx++)
        {
            string dir = deepDirs[dIdx];
            string dirLabel = MakeSafeDeepLabel(dir);
            roundLabels[1 + dIdx] = dirLabel;

            if (!Directory.Exists(dir))
            {
                errors.Add($"Missing deep directory: {dirLabel}");
                continue;
            }

            string[] subdirs = Directory.GetDirectories(dir, "*", SearchOption.AllDirectories);
            if (subdirs.Length > 0)
            {
                errors.Add($"Unexpected {subdirs.Length} subdir(s) in flat deep directory {dirLabel}.");
            }

            string[] allFiles = Directory.GetFiles(dir, "*", SearchOption.TopDirectoryOnly);
            Array.Sort(allFiles, StringComparer.Ordinal);

            var hashes = new string[allFiles.Length];
            Parallel.For(0, allFiles.Length, new ParallelOptions { MaxDegreeOfParallelism = workers }, i =>
            {
                hashes[i] = Provenance.FileSha256(allFiles[i]).ToLowerInvariant();
            });

            using var dirHasher = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
            var hashByPath = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            for (int i = 0; i < allFiles.Length; i++)
            {
                string rel = Path.GetFileName(allFiles[i]);
                dirHasher.AppendData(Encoding.UTF8.GetBytes($"{rel}\t{hashes[i]}\n"));
                hashByPath[allFiles[i]] = hashes[i];
            }

            string dirUnionSha = Convert.ToHexStringLower(dirHasher.GetHashAndReset());
            deepCombinedHasher.AppendData(Encoding.UTF8.GetBytes($"{dirLabel}\t{dirUnionSha}\n"));

            var dataFiles = new List<string>();
            var provSet = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (string f in allFiles)
            {
                if (new FileInfo(f).Length == 0)
                {
                    errors.Add($"Empty file in {dirLabel}: {Path.GetFileName(f)}");
                }

                if (f.EndsWith(".lab", StringComparison.OrdinalIgnoreCase) || f.EndsWith(".sib", StringComparison.OrdinalIgnoreCase))
                {
                    dataFiles.Add(f);
                }
                else if (f.EndsWith(".lab.prov", StringComparison.OrdinalIgnoreCase) || f.EndsWith(".sib.prov", StringComparison.OrdinalIgnoreCase))
                {
                    provSet.Add(f);
                }
                else
                {
                    errors.Add($"Unexpected extra/tmp file in {dirLabel}: {Path.GetFileName(f)}");
                }
            }

            var expectedProvs = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (string df in dataFiles)
            {
                string pp = df + ".prov";
                expectedProvs.Add(pp);
                if (!provSet.Contains(pp))
                {
                    errors.Add($"Missing .prov sidecar in {dirLabel}: {Path.GetFileName(pp)}");
                }
            }

            foreach (string pf in provSet)
            {
                if (!expectedProvs.Contains(pf))
                {
                    errors.Add($"Orphan .prov sidecar in {dirLabel}: {Path.GetFileName(pf)}");
                }
            }

            foreach (string df in dataFiles)
            {
                string fileName = Path.GetFileName(df);
                if (!TryParseDeepShardFileName(fileName, out string prefix, out Split split, out int discs, out int shardId, out string shardTag, out ShardFormat fmt))
                {
                    errors.Add($"Unrecognized deep shard file name in {dirLabel}: {fileName}");
                    continue;
                }

                FamilyRole expectedRole = split switch
                {
                    Split.Train => FamilyRole.TrainCore,
                    Split.Validation => FamilyRole.ValEarlyStop,
                    _ => throw new StreamContractViolationException(StreamFaultCode.WrongRole, $"Forbidden split {split} in deep dir {dirLabel}/{fileName}."),
                };

                string pp = df + ".prov";
                if (!File.Exists(pp))
                {
                    continue;
                }

                string roleName = FamilyPartitionManifest.FormatRole(expectedRole);
                GroupTracker gt = GetGroup(dirLabel, prefix, split.ToString(), roleName, fmt == ShardFormat.Lab ? "lab" : "sib", shardTag);
                gt.ShardsExpected++;
                gt.ShardsFound++;
                totalShardsExpected++;
                totalShardsFound++;
                if (discs < gt.MinDiscs) gt.MinDiscs = discs;
                if (discs > gt.MaxDiscs) gt.MaxDiscs = discs;

                long pLen = new FileInfo(pp).Length;
                long provCount = -1;
                if (pLen == 0 || pLen % ProvenanceRecord.Bytes != 0)
                {
                    gt.TruncatedFiles++;
                    errors.Add($"Empty or truncated .prov in {dirLabel}/{fileName}.prov");
                }
                else
                {
                    provCount = pLen / ProvenanceRecord.Bytes;
                }

                long dataRecords = 0;
                long dataGroups = 0;
                int shardRunIdx = nextShardIdxInRun++;

                if (fmt == ShardFormat.Lab)
                {
                    long dLen = new FileInfo(df).Length;
                    if (dLen == 0 || dLen % LabeledSample.Bytes != 0)
                    {
                        gt.TruncatedFiles++;
                        errors.Add($"Empty or truncated .lab in {dirLabel}/{fileName}");
                    }
                    else
                    {
                        dataRecords = dLen / LabeledSample.Bytes;
                    }

                    if (provCount >= 0 && dataRecords != provCount)
                    {
                        gt.SidecarCountMismatches++;
                        errors.Add($"Sidecar count mismatch in {dirLabel}/{fileName}: lab={dataRecords}, prov={provCount}");
                    }
                }
                else
                {
                    // Pre-read & strictly validate .sib EOF framing (0 trailing bytes), no header sidecar, and parent reconstruction!
                    BlindAuditCommand.StrictSibReadResult sr = BlindAuditCommand.ReadSibStrict(df);
                    if (sr.TrailingBytes != 0)
                    {
                        gt.TrailingByteSibFiles++;
                        gt.TruncatedFiles++;
                        errors.Add($"Trailing {sr.TrailingBytes} byte(s) in {dirLabel}/{fileName}");
                    }

                    dataGroups = sr.Groups.Count;
                    dataRecords = sr.TotalChildren;
                    if (dataGroups <= 0 || dataRecords <= 0)
                    {
                        errors.Add($"Empty .sib file {dirLabel}/{fileName}");
                    }

                    if (provCount >= 0 && dataRecords != provCount)
                    {
                        gt.SidecarCountMismatches++;
                        errors.Add($"Sidecar count mismatch in {dirLabel}/{fileName}: sibChildren={dataRecords}, prov={provCount}");
                    }

                    if (provCount == dataRecords)
                    {
                        ProvenanceRecord[] provs = ProvenanceRecord.ReadAll(pp);
                        int pOff = 0;
                        int parentD = discs - 1;
                        if (!sibGroupsByParentD.TryGetValue(parentD, out List<SibGroupMeta>? parentList))
                        {
                            parentList = [];
                            sibGroupsByParentD[parentD] = parentList;
                        }

                        for (int gIdx = 0; gIdx < sr.Groups.Count; gIdx++)
                        {
                            SiblingGroup grp = sr.Groups[gIdx];
                            ReadOnlySpan<ProvenanceRecord> gProv = provs.AsSpan(pOff, grp.Children.Length);
                            pOff += grp.Children.Length;
                            totalDeepSibGroupsChecked++;

                            AllParentsReconstructionResult pr = ReconstructAllValidParentsStrict(
                                grp, gProv, discs, split, expectedRole, shardId, manifest, $"{dirLabel}/{fileName}");
                            if (!pr.Success)
                            {
                                totalSibCorruptGroups++;
                                gt.FieldErrors++;
                                totalFieldErrors++;
                                errors.Add($"Corrupt sibling group #{gIdx} in {dirLabel}/{fileName}: [{pr.FaultCode}] {pr.Error}");
                                continue;
                            }

                            if (pr.IsUnique) totalSibUniqueParents++; else totalSibAmbiguousParents++;
                            ulong famHash = gProv[0].FamilyKey.FamilyHash;
                            var meta = new SibGroupMeta
                            {
                                DirIdx = 1 + dIdx,
                                ShardIndexInRun = shardRunIdx,
                                GroupIndex = gIdx,
                                Split = split,
                                Role = expectedRole,
                                ChildDiscs = discs,
                                ChildCount = grp.Children.Length,
                                FamilyHash = famHash,
                                CandParentOwns = pr.ParentOwns,
                                CandParentOpps = pr.ParentOpps,
                            };
                            parentList.Add(meta);
                            sibGroupLookup[(1 + dIdx, shardRunIdx, gIdx)] = meta;
                        }
                    }
                }

                gt.ExpectedRecords += dataRecords;
                gt.FoundRecords += dataRecords;
                gt.ExpectedGroups += dataGroups;
                gt.FoundGroups += dataGroups;

                var metaFile = new DeepFileMeta
                {
                    DirIdx = 1 + dIdx,
                    ShardRunIdx = shardRunIdx,
                    DirLabel = dirLabel,
                    FullPath = df,
                    FileName = fileName,
                    Prefix = prefix,
                    Split = split,
                    Role = expectedRole,
                    Format = fmt,
                    Discs = discs,
                    ShardId = shardId,
                    ShardTag = shardTag,
                    ExpectedRecords = dataRecords,
                    ExpectedGroups = dataGroups,
                    DataSha256 = hashByPath[df],
                    ProvSha256 = hashByPath[pp],
                };
                if (!deepFilesByD.TryGetValue(discs, out List<DeepFileMeta>? listD))
                {
                    listD = [];
                    deepFilesByD[discs] = listD;
                }

                listD.Add(metaFile);
                allShardsTableHasher.AppendData(Encoding.UTF8.GetBytes($"{dirLabel}\t{fileName}\t{dataRecords}\t{dataGroups}\t{metaFile.DataSha256}\t{metaFile.ProvSha256}\n"));
            }
        }

        string deepCombinedUnionSha = Convert.ToHexStringLower(deepCombinedHasher.GetHashAndReset());
        string allShardsTableSha = Convert.ToHexStringLower(allShardsTableHasher.GetHashAndReset());

        // ---------------------------------------------------------------------
        // Step 4: Disc-by-disc full field validation + multi-axis blind D4 & pass-continuation
        //         transposition check + asymmetric blind exclusion + per-role SHA-256 digests
        // ---------------------------------------------------------------------
        ulong expectedConvertConfigHash = ComputeExpectedConvertConfigHash(manifest, "v6", convertCap, include0001);

        using var trDigest = new RoleDigestTracker("TRAIN_CORE", "Tier4_Train");
        using var valEsDigest = new RoleDigestTracker("VAL_EARLY_STOP", "Tier3_EarlyStop");
        using var valDevExactDigest = new RoleDigestTracker("VAL_DEV_EXACT", "Tier2_ExposedDev");
        using var valDevPlayDigest = new RoleDigestTracker("VAL_DEV_PLAY", "Tier2_ExposedDev");
        using var mpcExposedDigest = new RoleDigestTracker("MPC_EXPOSED", "Tier1_CalibrationExposed");
        using var mpcConfirmDigest = new RoleDigestTracker("MPC_CONFIRM_ALL", "Tier0_ProtectedConfirm");
        using var testSealedDigest = new RoleDigestTracker("TEST_SEALED", "Tier0_ProtectedSealed");

        var v0002Targets = new List<V0002TargetSample>();
        var v0002ForcedPassTargets = new List<V0002TargetSample>();
        var rngV0002 = new SplitMix64Rng(0x4354_4C30_344C_494EUL); // "CTL04LIN"
        long bgForcedPassTotal = 0, bgPassBeforePly8Total = 0, bgD12ForcedPassTotal = 0;

        long totalBgRowsChecked = 0;
        long totalGenuineExactRows = 0;
        long totalMidgameSentinelExactRows = 0;
        long totalGenuineExactDirectConflicts = 0;
        long totalGenuineExactPassContSignConflicts = 0;
        long totalMidgameSentinelExactConflicts = 0;

        var perDiscSummaries = new List<Dictionary<string, object>>();
        byte[] sBufArr = new byte[Sample.Bytes];
        byte[] pBufArr = new byte[ProvenanceRecord.Bytes];

        for (int d = TrainingData.MinDiscs; d <= TrainingData.MaxDiscs; d++)
        {
            bool anyAtD = bgShardIndexByKey.ContainsKey(("train", d))
                || bgShardIndexByKey.ContainsKey(("test", d))
                || bgShardIndexByKey.ContainsKey(("mpc", d))
                || deepFilesByD.ContainsKey(d)
                || sibGroupsByParentD.ContainsKey(d);
            if (!anyAtD) continue;

            // Tier 0/1/2/3 exact D4 sets & pass-continuation partner sets at disc d.
            var testBoards = new HashSet<BoardKey>();
            var testPassPartners = new HashSet<BoardKey>();
            var mpcExpBoards = new HashSet<BoardKey>();
            var mpcExpPassPartners = new HashSet<BoardKey>();
            var mpcConfBoards = new HashSet<BoardKey>();
            var mpcConfPassPartners = new HashSet<BoardKey>();
            var valDevExBgBoards = new HashSet<BoardKey>();
            var valDevExBgPassPartners = new HashSet<BoardKey>();
            var valDevPlayBoards = new HashSet<BoardKey>();
            var valDevPlayPassPartners = new HashSet<BoardKey>();
            var valEsBgBoards = new HashSet<BoardKey>();
            var valEsDeepBoards = new HashSet<BoardKey>();
            var valEsParentBoards = new HashSet<BoardKey>();
            var valEsAllBoards = new HashSet<BoardKey>();
            var valEsAllPassPartners = new HashSet<BoardKey>();
            var valEsRoundMasks = new Dictionary<BoardKey, byte>();

            HashSet<BoardKey>? protStarts = protPanelStartsByD.GetValueOrDefault(d);
            HashSet<BoardKey>? protStartPass = protPanelStartPassByD.GetValueOrDefault(d);
            HashSet<BoardKey>? protChild1 = protPanelChild1ByD.GetValueOrDefault(d);
            HashSet<BoardKey>? protChild1Pass = protPanelChild1PassByD.GetValueOrDefault(d);
            HashSet<BoardKey>? pilotStarts = pilotStartsByD.GetValueOrDefault(d);
            HashSet<BoardKey>? pilotChild1 = pilotChild1ByD.GetValueOrDefault(d);
            HashSet<BoardKey>? devPanelStarts = devPanelStartsByD.GetValueOrDefault(d);
            HashSet<BoardKey>? devPanelChild1 = devPanelChild1ByD.GetValueOrDefault(d);
            HashSet<BoardKey>? devSibChild = devSibChildrenByD.GetValueOrDefault(d);
            HashSet<BoardKey>? devSibChildPass = devSibChildPassByD.GetValueOrDefault(d);

            // Genuine exact score & pass-continuation sign consistency at disc d (and sentinel exact conflict tracking).
            var genuineExactScores = new Dictionary<BoardKey, short>();
            var allExactScoresInclSentinel = new Dictionary<BoardKey, (short Score, bool IsSentinel)>();
            var deepOneSidedPassScores = new Dictionary<BoardKey, short>();
            var mpcExposedRowsPending = new List<(int ShardIdx, long RowIdx, BoardKey Bk, bool HasPass, BoardKey PassKey)>();

            void CheckExactAndPassSign(ulong own, ulong opp, LabeledSample ls, ProvenanceRecord pr)
            {
                BoardKey bk = BoardKey.Of(own, opp);
                if (TryGetPassContinuationPartner(own, opp, out BoardKey deepPassPartner, out _))
                {
                    if (deepOneSidedPassScores.TryGetValue(deepPassPartner, out short pScore))
                    {
                        Inc(passSignChecks, "deep_all_pass_pairs_checked");
                        int sA = Math.Sign(ls.ScoreCenti);
                        int sB = Math.Sign(pScore);
                        if (sA == 0 || sB == 0) Inc(passSignChecks, "deep_all_pass_sign_zero");
                        else if (sA == -sB) Inc(passSignChecks, "deep_all_pass_sign_opposite_expected");
                        else Inc(passSignChecks, "deep_all_pass_sign_same_heuristic_noise");
                    }
                    else
                    {
                        deepOneSidedPassScores[bk] = ls.ScoreCenti;
                    }
                }

                if (ls.Kind != LabeledKind.ExactEndgame) return;
                bool isTerm = ClassifyPassState(own, opp) == PassState.Terminal;
                int empties = 64 - d;
                bool isSentinel = !isTerm && pr.AchievedDepth < empties;

                if (isSentinel)
                {
                    totalMidgameSentinelExactRows++;
                }
                else
                {
                    totalGenuineExactRows++;
                    if (genuineExactScores.TryGetValue(bk, out short prevScore))
                    {
                        if (prevScore != ls.ScoreCenti)
                        {
                            totalGenuineExactDirectConflicts++;
                            errors.Add($"Genuine ExactEndgame direct conflict at D{d:00} ({prevScore} vs {ls.ScoreCenti} cd).");
                        }
                    }
                    else
                    {
                        genuineExactScores[bk] = ls.ScoreCenti;
                    }

                    if (TryGetPassContinuationPartner(own, opp, out BoardKey pk, out _))
                    {
                        if (genuineExactScores.TryGetValue(pk, out short partnerScore))
                        {
                            Inc(passSignChecks, "genuine_exact_pass_pairs_checked");
                            if (PassContinuationExactScoresAgree(ls.ScoreCenti, partnerScore))
                            {
                                Inc(passSignChecks, "genuine_exact_pass_sign_agreed");
                            }
                            else
                            {
                                Inc(passSignChecks, "genuine_exact_pass_sign_conflicts");
                                totalGenuineExactPassContSignConflicts++;
                                errors.Add($"Genuine ExactEndgame pass-continuation sign conflict at D{d:00} ({ls.ScoreCenti} vs {partnerScore} cd).");
                            }
                        }
                    }
                }

                if (allExactScoresInclSentinel.TryGetValue(bk, out var prevAll))
                {
                    if (prevAll.Score != ls.ScoreCenti && (isSentinel || prevAll.IsSentinel))
                    {
                        totalMidgameSentinelExactConflicts++;
                    }
                }
                else
                {
                    allExactScoresInclSentinel[bk] = (ls.ScoreCenti, isSentinel);
                }
            }

            // Helper to scan one sp05-bin-v7 stream at disc d with full field validation.
            void ScanBg(
                string prefix,
                Split expectedSplit,
                FamilyRole? singleExpectedRole,
                int v0002Want,
                bool allowV0002Sample)
            {
                if (!bgShardIndexByKey.TryGetValue((prefix, d), out int shardIdx)) return;
                string binPath = Path.Combine(bgDir, $"{prefix}-d{d:00}.bin");
                string provPath = ProvenanceRecord.SidecarPath(binPath);
                if (!File.Exists(binPath) || !File.Exists(provPath)) return;
                long bLen = new FileInfo(binPath).Length;
                long pLen = new FileInfo(provPath).Length;
                if (bLen == 0 || pLen == 0 || bLen % Sample.Bytes != 0 || pLen % ProvenanceRecord.Bytes != 0 || (bLen / Sample.Bytes) != (pLen / ProvenanceRecord.Bytes))
                {
                    return;
                }

                long n = bLen / Sample.Bytes;
                (_, string roleScope) = BgPrefixToSplitAndRoleScope(prefix);
                GroupTracker gt = GetGroup("sp05-bin-v7", prefix, expectedSplit.ToString(), roleScope, "bin", "none");
                gt.ShardsChecked++;
                totalShardsChecked++;

                // Choose deterministic sorted row indices for permitted v0002 sampling (zero protected streams sampled!).
                HashSet<long>? sampleIndices = null;
                if (allowV0002Sample && v0002Want > 0 && n > 0)
                {
                    sampleIndices = [];
                    int pick = (int)Math.Min(v0002Want, n);
                    for (int k = 0; k < pick; k++)
                    {
                        sampleIndices.Add((long)(rngV0002.NextUInt64() % (ulong)n));
                    }
                }

                using var bs = new BufferedStream(File.OpenRead(binPath), 1 << 20);
                using var ps = new BufferedStream(File.OpenRead(provPath), 1 << 20);
                Span<byte> sBuf = sBufArr;
                Span<byte> pBuf = pBufArr;

                for (long rowIdx = 0; rowIdx < n; rowIdx++)
                {
                    ReadExactly(bs, sBuf);
                    ReadExactly(ps, pBuf);
                    Sample s = Sample.Read(sBuf);
                    ProvenanceRecord pr = ProvenanceRecord.Read(pBuf);
                    totalBgRowsChecked++;
                    gt.CheckedRecords++;
                    gt.TeacherHashes.Add(pr.TeacherConfigHash);

                    // Full field validation (not file lengths alone!).
                    bool fieldBad = false;
                    if ((s.Own & s.Opponent) != 0 || s.Discs != d || pr.Stage != d || pr.SplitId != (byte)expectedSplit
                        || pr.Kind != (byte)LabeledKind.GameEnd || pr.Source != (byte)LabeledSource.RelabeledEgaroucid
                        || pr.ChildSquare != ProvenanceRecord.RootChildSquare
                        || pr.RequestedDepth != 0 || pr.AchievedDepth != 0
                        || s.Score is < -64 or > 64
                        || !(pr.SamplingProb > 0f && pr.SamplingProb <= 1.0f))
                    {
                        fieldBad = true;
                        totalFieldErrors++;
                    }

                    if (d < 12) totalPrePly8Rows++;

                    if (pr.TeacherConfigHash == 0 || pr.TeacherConfigHash != expectedConvertConfigHash)
                    {
                        fieldBad = true;
                        totalTeacherHashErrors++;
                    }

                    int fileId = (int)(pr.GameId >> 32);
                    uint lineNo = (uint)(pr.GameId & 0xFFFFFFFFUL);
                    if (fileId < 1 || fileId > V0002ExpectedFileCount || lineNo < 1 || lineNo > V0002MaxLinesPerFile || pr.RootId >= 60)
                    {
                        fieldBad = true;
                        totalShardGameRootErrors++;
                    }

                    bool roleOk = Enum.IsDefined(pr.Role)
                        && manifest.TryGetEntry(pr.FamilyKey, out FamilyManifestEntry? me)
                        && me.Role == pr.Role;
                    if (singleExpectedRole.HasValue)
                    {
                        roleOk = roleOk && pr.Role == singleExpectedRole.Value;
                    }
                    else if (expectedSplit == Split.Mpc)
                    {
                        roleOk = roleOk && FamilyPartitionManifest.IsMpcRole(pr.Role);
                    }

                    if (!roleOk)
                    {
                        gt.RoleManifestErrors++;
                        totalRoleManifestErrors++;
                    }

                    // Side & playability & D12 pre-pass invariant.
                    PassState pState = ClassifyPassState(s.Own, s.Opponent);
                    bool sideBad = pr.ActualSide > 1 || pState == PassState.OwnMustPass;
                    if (pState == PassState.Terminal && s.Score != LabeledData.FinalScore(s.Own, s.Opponent))
                    {
                        sideBad = true;
                    }

                    if (d == 12)
                    {
                        bool fp12 = (pr.PassFlags & 1) != 0;
                        bool pbf = (pr.PassFlags & 2) != 0;
                        if (!fp12 && !pbf)
                        {
                            if (pr.ActualSide != 0 || BoardKey.Of(s.Own, s.Opponent) != pr.FamilyKey) sideBad = true;
                        }
                        else if (fp12 && !pbf)
                        {
                            if (pr.ActualSide != 1 || BoardKey.Of(s.Opponent, s.Own) != pr.FamilyKey) sideBad = true;
                        }
                    }

                    if (sideBad)
                    {
                        fieldBad = true;
                        totalSideErrors++;
                    }

                    if (fieldBad) gt.FieldErrors++;

                    // Forced-pass flag telemetry & permitted v0002 sampling.
                    bool hasFp = (pr.PassFlags & 1) != 0;
                    bool hasPbf = (pr.PassFlags & 2) != 0;
                    if (hasFp)
                    {
                        bgForcedPassTotal++;
                        if (d == 12) bgD12ForcedPassTotal++;
                    }

                    if (hasPbf) bgPassBeforePly8Total++;

                    bool isPermittedRole = pr.Role is FamilyRole.TrainCore or FamilyRole.ValEarlyStop
                        or FamilyRole.ValDevExact or FamilyRole.ValDevPlay or FamilyRole.MpcExposed;
                    if (allowV0002Sample && isPermittedRole)
                    {
                        if (sampleIndices is not null && sampleIndices.Contains(rowIdx))
                        {
                            v0002Targets.Add(new V0002TargetSample(
                                FamilyPartitionManifest.FormatRole(pr.Role), d, fileId, (int)lineNo, s, pr, TargetedForcedPass: false));
                        }

                        if ((hasFp || hasPbf) && v0002ForcedPassCap > 0)
                        {
                            // Deterministic reservoir/priority: ALWAYS include D12 or passBeforePly8; stride others.
                            if ((d == 12 || hasPbf) || (v0002ForcedPassTargets.Count < v0002ForcedPassCap && (rngV0002.NextUInt64() % 16 == 0)))
                            {
                                if (v0002ForcedPassTargets.Count < v0002ForcedPassCap + 256)
                                {
                                    v0002ForcedPassTargets.Add(new V0002TargetSample(
                                        FamilyPartitionManifest.FormatRole(pr.Role), d, fileId, (int)lineNo, s, pr, TargetedForcedPass: true));
                                }
                            }
                        }
                    }

                    BoardKey bk = BoardKey.Of(s.Own, s.Opponent);
                    bool hasPassPartner = TryGetPassContinuationPartner(s.Own, s.Opponent, out BoardKey passKey, out _);
                    if (hasPassPartner)
                    {
                        Inc(passBoardCounts, $"bg_{FamilyPartitionManifest.FormatRole(pr.Role)}_{pState}");
                    }

                    switch (prefix)
                    {
                        case "test":
                            testBoards.Add(bk);
                            if (hasPassPartner) testPassPartners.Add(passKey);
                            testSealedDigest.RecordRow(0, shardIdx, 0, d, rowIdx, excluded: false, exclReason: 0, isPassCont: false);
                            break;

                        case "mpc":
                            if (pr.Role == FamilyRole.MpcExposed)
                            {
                                mpcExpBoards.Add(bk);
                                if (hasPassPartner) mpcExpPassPartners.Add(passKey);
                                mpcExposedRowsPending.Add((shardIdx, rowIdx, bk, hasPassPartner, passKey));
                            }
                            else
                            {
                                mpcConfBoards.Add(bk);
                                if (hasPassPartner) mpcConfPassPartners.Add(passKey);
                                mpcConfirmDigest.RecordRow(0, shardIdx, 0, d, rowIdx, excluded: false, exclReason: 0, isPassCont: false);
                            }

                            break;

                        case "val_dev_exact":
                        {
                            valDevExBgBoards.Add(bk);
                            if (hasPassPartner) valDevExBgPassPartners.Add(passKey);
                            bool exDirect = testBoards.Contains(bk) || mpcExpBoards.Contains(bk) || mpcConfBoards.Contains(bk)
                                || (protStarts is not null && protStarts.Contains(bk))
                                || (protChild1 is not null && protChild1.Contains(bk));
                            bool exPass = !exDirect && hasPassPartner && (testBoards.Contains(passKey) || mpcExpBoards.Contains(passKey) || mpcConfBoards.Contains(passKey)
                                || (protStarts is not null && protStarts.Contains(passKey))
                                || (protChild1 is not null && protChild1.Contains(passKey)));
                            if (exDirect) Inc(crossRoleDirect, "val_dev_exact_bg_vs_tier01");
                            if (exPass) Inc(crossRolePassCont, "val_dev_exact_bg_vs_tier01");
                            valDevExactDigest.RecordRow(0, shardIdx, 0, d, rowIdx, exDirect || exPass,
                                exDirect ? (byte)ExclusionReason.CrossRoleBoardTransposition : exPass ? (byte)ExclusionReason.PassContinuationTransposition : (byte)0,
                                exPass);
                            break;
                        }

                        case "val_dev_play":
                        {
                            valDevPlayBoards.Add(bk);
                            if (hasPassPartner) valDevPlayPassPartners.Add(passKey);
                            bool exDirect = testBoards.Contains(bk) || mpcExpBoards.Contains(bk) || mpcConfBoards.Contains(bk)
                                || (protStarts is not null && protStarts.Contains(bk))
                                || (protChild1 is not null && protChild1.Contains(bk));
                            bool exPass = !exDirect && hasPassPartner && (testBoards.Contains(passKey) || mpcExpBoards.Contains(passKey) || mpcConfBoards.Contains(passKey)
                                || (protStarts is not null && protStarts.Contains(passKey))
                                || (protChild1 is not null && protChild1.Contains(passKey)));
                            if (exDirect) Inc(crossRoleDirect, "val_dev_play_bg_vs_tier01");
                            if (exPass) Inc(crossRolePassCont, "val_dev_play_bg_vs_tier01");
                            valDevPlayDigest.RecordRow(0, shardIdx, 0, d, rowIdx, exDirect || exPass,
                                exDirect ? (byte)ExclusionReason.CrossRoleBoardTransposition : exPass ? (byte)ExclusionReason.PassContinuationTransposition : (byte)0,
                                exPass);
                            break;
                        }

                        case "validation":
                        {
                            valEsBgBoards.Add(bk);
                            valEsAllBoards.Add(bk);
                            if (hasPassPartner) valEsAllPassPartners.Add(passKey);
                            valEsRoundMasks[bk] = (byte)(valEsRoundMasks.GetValueOrDefault(bk) | 1);

                            bool exDirect = CheckHigherTierForValEs(bk, isPass: false, "bg_val_es");
                            bool exPass = hasPassPartner && CheckHigherTierForValEs(passKey, isPass: true, "bg_val_es");
                            bool excl = exDirect || exPass;
                            valEsDigest.RecordRow(0, shardIdx, 0, d, rowIdx, excl,
                                exDirect ? (byte)ExclusionReason.CrossRoleBoardTransposition : exPass ? (byte)ExclusionReason.PassContinuationTransposition : (byte)0,
                                !exDirect && exPass);
                            break;
                        }
                    }
                }
            }

            bool CheckHigherTierForValEs(BoardKey key, bool isPass, string srcTag)
            {
                var map = isPass ? crossRolePassCont : crossRoleDirect;
                bool hit = false;
                if (testBoards.Contains(key)) { Inc(map, $"{srcTag}_vs_test"); hit = true; }
                if (mpcExpBoards.Contains(key)) { Inc(map, $"{srcTag}_vs_mpc_exposed"); hit = true; }
                if (mpcConfBoards.Contains(key)) { Inc(map, $"{srcTag}_vs_mpc_confirm"); hit = true; }
                if (valDevExBgBoards.Contains(key) || (devSibChild is not null && devSibChild.Contains(key))
                    || (devPanelStarts is not null && devPanelStarts.Contains(key))
                    || (devPanelChild1 is not null && devPanelChild1.Contains(key)))
                {
                    Inc(map, $"{srcTag}_vs_val_dev_exact");
                    hit = true;
                }

                if (valDevPlayBoards.Contains(key)) { Inc(map, $"{srcTag}_vs_val_dev_play"); hit = true; }
                if (protStarts is not null && protStarts.Contains(key)) { Inc(map, $"{srcTag}_vs_prot_panel_start"); hit = true; }
                if (protChild1 is not null && protChild1.Contains(key)) { Inc(map, $"{srcTag}_vs_prot_panel_child1"); hit = true; }
                if (pilotStarts is not null && pilotStarts.Contains(key)) { Inc(map, $"{srcTag}_vs_pilot_panel_start"); hit = true; }
                if (pilotChild1 is not null && pilotChild1.Contains(key)) { Inc(map, $"{srcTag}_vs_pilot_panel_child1"); hit = true; }
                return hit;
            }

            // Scan Tier 0 -> Tier 1 -> Tier 2 -> Tier 3 bg in strict hierarchy order!
            ScanBg("test", Split.Test, FamilyRole.TestSealed, v0002Want: 0, allowV0002Sample: false);
            ScanBg("mpc", Split.Mpc, singleExpectedRole: null, v0002Want: v0002PerDiscOtherPermitted, allowV0002Sample: true);

            // Evaluate MPC_EXPOSED exclusions AFTER full interleaved mpcConfBoards has been built at disc d!
            foreach (var mpRow in mpcExposedRowsPending)
            {
                bool exDirect = testBoards.Contains(mpRow.Bk) || mpcConfBoards.Contains(mpRow.Bk)
                    || (protStarts is not null && protStarts.Contains(mpRow.Bk))
                    || (protChild1 is not null && protChild1.Contains(mpRow.Bk));
                bool exPass = !exDirect && mpRow.HasPass && (testBoards.Contains(mpRow.PassKey) || mpcConfBoards.Contains(mpRow.PassKey)
                    || (protStarts is not null && protStarts.Contains(mpRow.PassKey))
                    || (protChild1 is not null && protChild1.Contains(mpRow.PassKey)));
                mpcExposedDigest.RecordRow(0, mpRow.ShardIdx, 0, d, mpRow.RowIdx, exDirect || exPass,
                    exDirect ? (byte)ExclusionReason.CrossRoleBoardTransposition : exPass ? (byte)ExclusionReason.PassContinuationTransposition : (byte)0,
                    exPass);
            }

            ScanBg("val_dev_exact", Split.Validation, FamilyRole.ValDevExact, v0002Want: v0002PerDiscOtherPermitted, allowV0002Sample: true);
            ScanBg("val_dev_play", Split.Validation, FamilyRole.ValDevPlay, v0002Want: v0002PerDiscOtherPermitted, allowV0002Sample: true);
            ScanBg("validation", Split.Validation, FamilyRole.ValEarlyStop, v0002Want: v0002PerDiscOtherPermitted, allowV0002Sample: true);

            // Cross-role checks between Tier 0 / 1 / 2 unique boards at disc d.
            foreach (BoardKey bk in testBoards)
            {
                if (mpcExpBoards.Contains(bk)) Inc(crossRoleDirect, "test_vs_mpc_exposed");
                if (mpcConfBoards.Contains(bk)) Inc(crossRoleDirect, "test_vs_mpc_confirm");
            }

            foreach (BoardKey pk in testPassPartners)
            {
                if (mpcExpBoards.Contains(pk)) Inc(crossRolePassCont, "test_vs_mpc_exposed");
                if (mpcConfBoards.Contains(pk)) Inc(crossRolePassCont, "test_vs_mpc_confirm");
            }

            foreach (BoardKey bk in mpcExpBoards)
            {
                if (mpcConfBoards.Contains(bk)) Inc(crossRoleDirect, "mpc_exposed_vs_mpc_confirm");
            }

            foreach (BoardKey bk in valDevExBgBoards)
            {
                if (valDevPlayBoards.Contains(bk)) Inc(crossRoleDirect, "val_dev_exact_vs_val_dev_play");
            }

            foreach (BoardKey pk in valDevExBgPassPartners)
            {
                if (valDevPlayBoards.Contains(pk)) Inc(crossRolePassCont, "val_dev_exact_vs_val_dev_play");
            }

            // Deep VAL_EARLY_STOP (.lab, .sib children at d, and .sib parents at dParent == d).
            if (sibGroupsByParentD.TryGetValue(d, out List<SibGroupMeta>? parentsAtD))
            {
                foreach (SibGroupMeta gm in parentsAtD)
                {
                    if (gm.Role != FamilyRole.ValEarlyStop) continue;
                    bool pExDir = false, pExPass = false;
                    for (int ci = 0; ci < gm.CandParentOwns.Length; ci++)
                    {
                        ulong po = gm.CandParentOwns[ci], pp = gm.CandParentOpps[ci];
                        BoardKey pk = BoardKey.Of(po, pp);
                        valEsParentBoards.Add(pk);
                        valEsAllBoards.Add(pk);
                        valEsRoundMasks[pk] = (byte)(valEsRoundMasks.GetValueOrDefault(pk) | (1 << gm.DirIdx));
                        if (CheckHigherTierForValEs(pk, isPass: false, "deep_val_es_sib_parent")) pExDir = true;
                        if (TryGetPassContinuationPartner(po, pp, out BoardKey passPk, out PassState pst))
                        {
                            valEsAllPassPartners.Add(passPk);
                            Inc(passBoardCounts, $"deep_val_es_sib_parent_{pst}");
                            if (CheckHigherTierForValEs(passPk, isPass: true, "deep_val_es_sib_parent")) pExPass = true;
                        }
                    }

                    gm.ParentExcludedDirectD4 = pExDir;
                    gm.ParentExcludedPassCont = pExPass;
                    if (pExDir || pExPass)
                    {
                        gm.ParentExclusionReason = pExDir ? (byte)ExclusionReason.SiblingParentTransposition : (byte)ExclusionReason.PassContinuationTransposition;
                    }
                }
            }

            if (deepFilesByD.TryGetValue(d, out List<DeepFileMeta>? deepAtD))
            {
                foreach (DeepFileMeta df in deepAtD)
                {
                    if (df.Role != FamilyRole.ValEarlyStop) continue;
                    GroupTracker gt = GetGroup(df.DirLabel, df.Prefix, df.Split.ToString(), "VAL_EARLY_STOP", df.Format == ShardFormat.Lab ? "lab" : "sib", df.ShardTag);
                    gt.ShardsChecked++;
                    totalShardsChecked++;

                    if (df.Format == ShardFormat.Lab)
                    {
                        long dLen = new FileInfo(df.FullPath).Length;
                        long pLen = new FileInfo(df.FullPath + ".prov").Length;
                        if (dLen == 0 || pLen == 0 || dLen % LabeledSample.Bytes != 0 || pLen % ProvenanceRecord.Bytes != 0
                            || (dLen / LabeledSample.Bytes) != (pLen / ProvenanceRecord.Bytes))
                        {
                            continue;
                        }

                        LabeledSample[] arr = LabeledData.ReadSamples(df.FullPath);
                        ProvenanceRecord[] provs = ProvenanceRecord.ReadAll(df.FullPath + ".prov");
                        for (int i = 0; i < arr.Length; i++)
                        {
                            totalDeepLabRowsChecked++;
                            gt.CheckedRecords++;
                            ValidateDeepLabFields(arr[i], provs[i], df, manifest, gt,
                                ref totalFieldErrors, ref totalRoleManifestErrors, ref totalTeacherHashErrors,
                                ref totalSideErrors, ref totalShardGameRootErrors, ref totalPrePly8Rows, ref totalOpeningBookRows);
                            CheckExactAndPassSign(arr[i].Own, arr[i].Opponent, arr[i], provs[i]);

                            BoardKey bk = BoardKey.Of(arr[i].Own, arr[i].Opponent);
                            valEsDeepBoards.Add(bk);
                            valEsAllBoards.Add(bk);
                            valEsRoundMasks[bk] = (byte)(valEsRoundMasks.GetValueOrDefault(bk) | (1 << df.DirIdx));

                            bool exDir = CheckHigherTierForValEs(bk, isPass: false, "deep_val_es_lab");
                            bool hasPass = TryGetPassContinuationPartner(arr[i].Own, arr[i].Opponent, out BoardKey passKey, out PassState pst);
                            if (hasPass)
                            {
                                valEsAllPassPartners.Add(passKey);
                                Inc(passBoardCounts, $"deep_val_es_lab_{pst}");
                            }

                            bool exPass = hasPass && CheckHigherTierForValEs(passKey, isPass: true, "deep_val_es_lab");
                            valEsDigest.RecordRow(df.DirIdx, df.ShardId, 1, d, i, exDir || exPass,
                                exDir ? (byte)ExclusionReason.CrossRoleBoardTransposition : exPass ? (byte)ExclusionReason.PassContinuationTransposition : (byte)0,
                                !exDir && exPass);
                        }
                    }
                    else
                    {
                        long pLen = new FileInfo(df.FullPath + ".prov").Length;
                        if (pLen == 0 || pLen % ProvenanceRecord.Bytes != 0) continue;
                        BlindAuditCommand.StrictSibReadResult sr = BlindAuditCommand.ReadSibStrict(df.FullPath);
                        if (sr.TrailingBytes != 0 || sr.TotalChildren != pLen / ProvenanceRecord.Bytes) continue;
                        ProvenanceRecord[] provs = ProvenanceRecord.ReadAll(df.FullPath + ".prov");
                        int pOff = 0;
                        int runShardIdx = df.ShardRunIdx;
                        for (int gIdx = 0; gIdx < sr.Groups.Count; gIdx++)
                        {
                            SiblingGroup grp = sr.Groups[gIdx];
                            ReadOnlySpan<ProvenanceRecord> gProv = provs.AsSpan(pOff, grp.Children.Length);
                            pOff += grp.Children.Length;
                            gt.CheckedGroups++;

                            bool childExDir = false, childExPass = false;
                            for (int ci = 0; ci < grp.Children.Length; ci++)
                            {
                                LabeledSample c = grp.Children[ci];
                                ProvenanceRecord cp = gProv[ci];
                                totalDeepSibChildrenChecked++;
                                gt.CheckedRecords++;
                                gt.TeacherHashes.Add(cp.TeacherConfigHash);
                                CheckExactAndPassSign(c.Own, c.Opponent, c, cp);

                                BoardKey bk = BoardKey.Of(c.Own, c.Opponent);
                                valEsDeepBoards.Add(bk);
                                valEsAllBoards.Add(bk);
                                valEsRoundMasks[bk] = (byte)(valEsRoundMasks.GetValueOrDefault(bk) | (1 << df.DirIdx));

                                if (CheckHigherTierForValEs(bk, isPass: false, "deep_val_es_sib_child")) childExDir = true;
                                if (TryGetPassContinuationPartner(c.Own, c.Opponent, out BoardKey passKey, out PassState pst))
                                {
                                    valEsAllPassPartners.Add(passKey);
                                    Inc(passBoardCounts, $"deep_val_es_sib_child_{pst}");
                                    if (CheckHigherTierForValEs(passKey, isPass: true, "deep_val_es_sib_child")) childExPass = true;
                                }
                            }

                            bool parentEx = runShardIdx >= 0
                                && sibGroupLookup.TryGetValue((df.DirIdx, runShardIdx, gIdx), out SibGroupMeta? gm)
                                && (gm.ParentExcludedDirectD4 || gm.ParentExcludedPassCont);
                            bool childEx = childExDir || childExPass;
                            byte reason = parentEx ? (byte)ExclusionReason.SiblingParentTransposition
                                : childExDir ? (byte)ExclusionReason.SiblingChildTransposition
                                : childExPass ? (byte)ExclusionReason.PassContinuationTransposition : (byte)0;
                            valEsDigest.RecordSibGroup(df.DirIdx, df.ShardId, d, gIdx, grp.Children.Length, parentEx, childEx, reason);
                            for (int ci = 0; ci < grp.Children.Length; ci++)
                            {
                                valEsDigest.RecordRow(df.DirIdx, df.ShardId, 2, d, pOff - grp.Children.Length + ci, parentEx || childEx, reason, !parentEx && !childExDir && childExPass);
                            }
                        }
                    }
                }
            }

            foreach (byte mask in valEsRoundMasks.Values)
            {
                int mult = BitOperations.PopCount(mask);
                Inc(crossRoundValEs, $"val_es_boards_in_{mult}_rounds");
                if (mult >= 2) Inc(crossRoundValEs, "val_es_multi_round_total");
            }

            // Helper checking ALL higher tiers (Tier 0, 1, 2, 3) for TRAIN_CORE!
            bool CheckHigherTierForTrain(BoardKey key, bool isPass, string srcTag, out byte reasonByte)
            {
                var map = isPass ? crossRolePassCont : crossRoleDirect;
                bool hit = false;
                byte rb = 0;

                void Hit(string suffix, ExclusionReason r)
                {
                    Inc(map, $"{srcTag}_vs_{suffix}");
                    if (!hit) rb = (byte)r;
                    hit = true;
                }

                if (testBoards.Contains(key)) Hit("test", ExclusionReason.CrossRoleBoardTransposition);
                if (mpcExpBoards.Contains(key)) Hit("mpc_exposed", ExclusionReason.CrossRoleBoardTransposition);
                if (mpcConfBoards.Contains(key)) Hit("mpc_confirm", ExclusionReason.CrossRoleBoardTransposition);
                if (valDevExBgBoards.Contains(key)) Hit("val_dev_exact_bg", ExclusionReason.CrossRoleBoardTransposition);
                if (devSibChild is not null && devSibChild.Contains(key)) Hit("val_dev_exact_sib", ExclusionReason.CrossRoleBoardTransposition);
                if (devPanelStarts is not null && devPanelStarts.Contains(key)) Hit("val_dev_panel_start", ExclusionReason.CrossRoleBoardTransposition);
                if (devPanelChild1 is not null && devPanelChild1.Contains(key)) Hit("val_dev_panel_child1", ExclusionReason.CrossRoleBoardTransposition);
                if (valDevPlayBoards.Contains(key)) Hit("val_dev_play_bg", ExclusionReason.CrossRoleBoardTransposition);
                if (valEsBgBoards.Contains(key)) Hit("val_early_stop_bg", ExclusionReason.CrossRoleBoardTransposition);
                if (valEsDeepBoards.Contains(key)) Hit("val_early_stop_deep", ExclusionReason.CrossRoleBoardTransposition);
                if (valEsParentBoards.Contains(key)) Hit("val_early_stop_sib_parent", ExclusionReason.CrossRoleBoardTransposition);
                if (protStarts is not null && protStarts.Contains(key)) Hit("prot_panel_start", ExclusionReason.ProtectedPanelStart);
                if (protChild1 is not null && protChild1.Contains(key)) Hit("prot_panel_child1", ExclusionReason.ProtectedPanelChild1);
                if (pilotStarts is not null && pilotStarts.Contains(key)) Hit("pilot_panel_start", ExclusionReason.CrossRoleBoardTransposition);
                if (pilotChild1 is not null && pilotChild1.Contains(key)) Hit("pilot_panel_child1", ExclusionReason.CrossRoleBoardTransposition);

                if (hit && isPass) rb = (byte)ExclusionReason.PassContinuationTransposition;
                reasonByte = rb;
                return hit;
            }

            // -----------------------------------------------------------------
            // TRAIN_CORE unified origin & fold tracker at disc d:
            // Bits 0..4: round mask (bg, tier1, tier2, s2-c1, s2-c2)
            // Bits 5..8: format mask (bit5=bin, bit6=lab, bit7=sib_child, bit8=sib_parent)
            // Bits 9..10: 2-fold parity mask (fold0, fold1)
            // Bits 11..15: 5-fold mask
            // Bit 16: at least one occurrence excluded from TRAIN_CORE
            // Bit 17: OwnMustPass observed
            // Bit 18: PostPassReceiver observed
            // Bit 19: at least one occurrence accepted post-exclusion
            // -----------------------------------------------------------------
            var trainOrigins = new Dictionary<BoardKey, uint>();
            var trainSibParentsMask = new Dictionary<BoardKey, byte>();
            var trainPassBoards = new Dictionary<BoardKey, uint>(); // key = BoardKey of one-sided pass board, val = origin bits

            void RecordTrainOrigin(BoardKey bk, int dirIdx, int fmtBit, ulong famHash, bool excluded, PassState pState)
            {
                uint bits = (1u << dirIdx)
                    | (1u << fmtBit)
                    | (1u << (9 + (int)(famHash & 1UL)))
                    | (1u << (11 + (int)(famHash % 5UL)));
                if (excluded) bits |= (1u << 16); else bits |= (1u << 19);
                if (pState == PassState.OwnMustPass) bits |= (1u << 17);
                if (pState == PassState.PostPassReceiver) bits |= (1u << 18);

                uint updated = trainOrigins.GetValueOrDefault(bk) | bits;
                trainOrigins[bk] = updated;
                if (pState is PassState.OwnMustPass or PassState.PostPassReceiver)
                {
                    trainPassBoards[bk] = updated;
                }
            }

            // 4A. TRAIN_CORE background at disc d.
            long discBgTrainRows = 0;
            if (bgShardIndexByKey.TryGetValue(("train", d), out int trBgShardIdx))
            {
                string trBinPath = Path.Combine(bgDir, $"train-d{d:00}.bin");
                string trProvPath = ProvenanceRecord.SidecarPath(trBinPath);
                long tbLen = File.Exists(trBinPath) ? new FileInfo(trBinPath).Length : 0;
                long tpLen = File.Exists(trProvPath) ? new FileInfo(trProvPath).Length : 0;
                if (tbLen > 0 && tpLen > 0 && tbLen % Sample.Bytes == 0 && tpLen % ProvenanceRecord.Bytes == 0 && (tbLen / Sample.Bytes) == (tpLen / ProvenanceRecord.Bytes))
                {
                long n = tbLen / Sample.Bytes;
                discBgTrainRows = n;
                GroupTracker gt = GetGroup("sp05-bin-v7", "train", "Train", "TRAIN_CORE", "bin", "none");
                gt.ShardsChecked++;
                totalShardsChecked++;

                HashSet<long>? sampleIndices = null;
                if (v0002PerDiscTrain > 0 && n > 0)
                {
                    sampleIndices = [];
                    int pick = (int)Math.Min(v0002PerDiscTrain, n);
                    for (int k = 0; k < pick; k++)
                    {
                        sampleIndices.Add((long)(rngV0002.NextUInt64() % (ulong)n));
                    }
                }

                using var bs = new BufferedStream(File.OpenRead(trBinPath), 1 << 20);
                using var ps = new BufferedStream(File.OpenRead(trProvPath), 1 << 20);
                Span<byte> sBuf = sBufArr;
                Span<byte> pBuf = pBufArr;

                for (long rowIdx = 0; rowIdx < n; rowIdx++)
                {
                    ReadExactly(bs, sBuf);
                    ReadExactly(ps, pBuf);
                    Sample s = Sample.Read(sBuf);
                    ProvenanceRecord pr = ProvenanceRecord.Read(pBuf);
                    totalBgRowsChecked++;
                    gt.CheckedRecords++;
                    gt.TeacherHashes.Add(pr.TeacherConfigHash);

                    bool fieldBad = false;
                    if ((s.Own & s.Opponent) != 0 || s.Discs != d || pr.Stage != d || pr.SplitId != (byte)Split.Train
                        || pr.Kind != (byte)LabeledKind.GameEnd || pr.Source != (byte)LabeledSource.RelabeledEgaroucid
                        || pr.ChildSquare != ProvenanceRecord.RootChildSquare
                        || pr.RequestedDepth != 0 || pr.AchievedDepth != 0
                        || s.Score is < -64 or > 64
                        || !(pr.SamplingProb > 0f && pr.SamplingProb <= 1.0f))
                    {
                        fieldBad = true;
                        totalFieldErrors++;
                    }

                    if (d < 12) totalPrePly8Rows++;
                    if (pr.TeacherConfigHash == 0 || pr.TeacherConfigHash != expectedConvertConfigHash)
                    {
                        fieldBad = true;
                        totalTeacherHashErrors++;
                    }

                    int fileId = (int)(pr.GameId >> 32);
                    uint lineNo = (uint)(pr.GameId & 0xFFFFFFFFUL);
                    if (fileId < 1 || fileId > V0002ExpectedFileCount || lineNo < 1 || lineNo > V0002MaxLinesPerFile || pr.RootId >= 60)
                    {
                        fieldBad = true;
                        totalShardGameRootErrors++;
                    }

                    if (pr.Role != FamilyRole.TrainCore || !manifest.TryGetEntry(pr.FamilyKey, out FamilyManifestEntry? me) || me.Role != FamilyRole.TrainCore)
                    {
                        gt.RoleManifestErrors++;
                        totalRoleManifestErrors++;
                    }

                    PassState pState = ClassifyPassState(s.Own, s.Opponent);
                    bool sideBad = pr.ActualSide > 1 || pState == PassState.OwnMustPass;
                    if (pState == PassState.Terminal && s.Score != LabeledData.FinalScore(s.Own, s.Opponent)) sideBad = true;
                    if (d == 12)
                    {
                        bool fp12 = (pr.PassFlags & 1) != 0;
                        bool pbf = (pr.PassFlags & 2) != 0;
                        if (!fp12 && !pbf)
                        {
                            if (pr.ActualSide != 0 || BoardKey.Of(s.Own, s.Opponent) != pr.FamilyKey) sideBad = true;
                        }
                        else if (fp12 && !pbf)
                        {
                            if (pr.ActualSide != 1 || BoardKey.Of(s.Opponent, s.Own) != pr.FamilyKey) sideBad = true;
                        }
                    }

                    if (sideBad) { fieldBad = true; totalSideErrors++; }
                    if (fieldBad) gt.FieldErrors++;

                    bool hasFp = (pr.PassFlags & 1) != 0;
                    bool hasPbf = (pr.PassFlags & 2) != 0;
                    if (hasFp) { bgForcedPassTotal++; if (d == 12) bgD12ForcedPassTotal++; }
                    if (hasPbf) bgPassBeforePly8Total++;

                    if (sampleIndices is not null && sampleIndices.Contains(rowIdx))
                    {
                        v0002Targets.Add(new V0002TargetSample("TRAIN_CORE", d, fileId, (int)lineNo, s, pr, TargetedForcedPass: false));
                    }

                    if ((hasFp || hasPbf) && v0002ForcedPassCap > 0)
                    {
                        if ((d == 12 || hasPbf) || (v0002ForcedPassTargets.Count < v0002ForcedPassCap && (rngV0002.NextUInt64() % 64 == 0)))
                        {
                            if (v0002ForcedPassTargets.Count < v0002ForcedPassCap + 256)
                            {
                                v0002ForcedPassTargets.Add(new V0002TargetSample("TRAIN_CORE", d, fileId, (int)lineNo, s, pr, TargetedForcedPass: true));
                            }
                        }
                    }

                    BoardKey bk = BoardKey.Of(s.Own, s.Opponent);
                    bool hasPass = TryGetPassContinuationPartner(s.Own, s.Opponent, out BoardKey passKey, out _);
                    if (hasPass) Inc(passBoardCounts, $"bg_TRAIN_CORE_{pState}");

                    byte rPass = 0;
                    bool exDir = CheckHigherTierForTrain(bk, isPass: false, "bg_train", out byte rDir);
                    bool exPass = hasPass && CheckHigherTierForTrain(passKey, isPass: true, "bg_train", out rPass);
                    bool excl = exDir || exPass;
                    byte reason = exDir ? rDir : exPass ? rPass : (byte)0;

                    RecordTrainOrigin(bk, dirIdx: 0, fmtBit: 5, pr.FamilyKey.FamilyHash, excl, pState);
                    trDigest.RecordRow(0, trBgShardIdx, 0, d, rowIdx, excl, reason, !exDir && exPass);
                }
                }
            }

            // 4B. TRAIN_CORE sibling parents at dParent == d (from sib files at childDiscs == d + 1).
            if (sibGroupsByParentD.TryGetValue(d, out List<SibGroupMeta>? trParentsAtD))
            {
                foreach (SibGroupMeta gm in trParentsAtD)
                {
                    if (gm.Role != FamilyRole.TrainCore) continue;
                    bool pExDir = false, pExPass = false;
                    byte pReason = 0;
                    for (int ci = 0; ci < gm.CandParentOwns.Length; ci++)
                    {
                        ulong po = gm.CandParentOwns[ci], pp = gm.CandParentOpps[ci];
                        BoardKey pk = BoardKey.Of(po, pp);
                        PassState pst = ClassifyPassState(po, pp);
                        bool hasPass = TryGetPassContinuationPartner(po, pp, out BoardKey passPk, out _);
                        if (hasPass) Inc(passBoardCounts, $"deep_train_sib_parent_{pst}");

                        byte rp = 0;
                        bool dHit = CheckHigherTierForTrain(pk, isPass: false, "deep_train_sib_parent", out _);
                        bool pHit = hasPass && CheckHigherTierForTrain(passPk, isPass: true, "deep_train_sib_parent", out rp);
                        if (dHit) { pExDir = true; pReason = (byte)ExclusionReason.SiblingParentTransposition; }
                        if (pHit) { pExPass = true; if (!pExDir) pReason = rp; }

                        trainSibParentsMask[pk] = (byte)(trainSibParentsMask.GetValueOrDefault(pk) | (1 << (gm.DirIdx - 1)));
                        RecordTrainOrigin(pk, gm.DirIdx, fmtBit: 8, gm.FamilyHash, dHit || pHit, pst);
                    }

                    gm.ParentExcludedDirectD4 = pExDir;
                    gm.ParentExcludedPassCont = pExPass;
                    gm.ParentExclusionReason = pReason;
                }
            }

            // 4C. TRAIN_CORE deep files (.lab and .sib children) at disc d.
            long discDeepTrainRows = 0;
            if (deepFilesByD.TryGetValue(d, out List<DeepFileMeta>? deepTrainAtD))
            {
                foreach (DeepFileMeta df in deepTrainAtD)
                {
                    if (df.Role != FamilyRole.TrainCore) continue;
                    GroupTracker gt = GetGroup(df.DirLabel, df.Prefix, df.Split.ToString(), "TRAIN_CORE", df.Format == ShardFormat.Lab ? "lab" : "sib", df.ShardTag);
                    gt.ShardsChecked++;
                    totalShardsChecked++;

                    if (df.Format == ShardFormat.Lab)
                    {
                        long dLen = new FileInfo(df.FullPath).Length;
                        long pLen = new FileInfo(df.FullPath + ".prov").Length;
                        if (dLen == 0 || pLen == 0 || dLen % LabeledSample.Bytes != 0 || pLen % ProvenanceRecord.Bytes != 0
                            || (dLen / LabeledSample.Bytes) != (pLen / ProvenanceRecord.Bytes))
                        {
                            continue;
                        }

                        LabeledSample[] arr = LabeledData.ReadSamples(df.FullPath);
                        ProvenanceRecord[] provs = ProvenanceRecord.ReadAll(df.FullPath + ".prov");
                        for (int i = 0; i < arr.Length; i++)
                        {
                            totalDeepLabRowsChecked++;
                            discDeepTrainRows++;
                            gt.CheckedRecords++;
                            ValidateDeepLabFields(arr[i], provs[i], df, manifest, gt,
                                ref totalFieldErrors, ref totalRoleManifestErrors, ref totalTeacherHashErrors,
                                ref totalSideErrors, ref totalShardGameRootErrors, ref totalPrePly8Rows, ref totalOpeningBookRows);
                            CheckExactAndPassSign(arr[i].Own, arr[i].Opponent, arr[i], provs[i]);

                            BoardKey bk = BoardKey.Of(arr[i].Own, arr[i].Opponent);
                            PassState pst = ClassifyPassState(arr[i].Own, arr[i].Opponent);
                            bool hasPass = TryGetPassContinuationPartner(arr[i].Own, arr[i].Opponent, out BoardKey passKey, out _);
                            if (hasPass) Inc(passBoardCounts, $"deep_train_lab_{pst}");

                            byte rPass = 0;
                            bool exDir = CheckHigherTierForTrain(bk, isPass: false, "deep_train_lab", out byte rDir);
                            bool exPass = hasPass && CheckHigherTierForTrain(passKey, isPass: true, "deep_train_lab", out rPass);
                            bool excl = exDir || exPass;
                            byte reason = exDir ? rDir : exPass ? rPass : (byte)0;

                            RecordTrainOrigin(bk, df.DirIdx, fmtBit: 6, provs[i].FamilyKey.FamilyHash, excl, pst);
                            trDigest.RecordRow(df.DirIdx, df.ShardId, 1, d, i, excl, reason, !exDir && exPass);
                        }
                    }
                    else
                    {
                        long pLen = new FileInfo(df.FullPath + ".prov").Length;
                        if (pLen == 0 || pLen % ProvenanceRecord.Bytes != 0) continue;
                        BlindAuditCommand.StrictSibReadResult sr = BlindAuditCommand.ReadSibStrict(df.FullPath);
                        if (sr.TrailingBytes != 0 || sr.TotalChildren != pLen / ProvenanceRecord.Bytes) continue;
                        ProvenanceRecord[] provs = ProvenanceRecord.ReadAll(df.FullPath + ".prov");
                        int pOff = 0;
                        int runShardIdx = df.ShardRunIdx;
                        for (int gIdx = 0; gIdx < sr.Groups.Count; gIdx++)
                        {
                            SiblingGroup grp = sr.Groups[gIdx];
                            ReadOnlySpan<ProvenanceRecord> gProv = provs.AsSpan(pOff, grp.Children.Length);
                            pOff += grp.Children.Length;
                            gt.CheckedGroups++;

                            bool childExDir = false, childExPass = false;
                            var childKeys = new BoardKey[grp.Children.Length];
                            var childPassStates = new PassState[grp.Children.Length];
                            var intraGroupUnique = new HashSet<BoardKey>();

                            for (int ci = 0; ci < grp.Children.Length; ci++)
                            {
                                LabeledSample c = grp.Children[ci];
                                ProvenanceRecord cp = gProv[ci];
                                totalDeepSibChildrenChecked++;
                                discDeepTrainRows++;
                                gt.CheckedRecords++;
                                gt.TeacherHashes.Add(cp.TeacherConfigHash);
                                CheckExactAndPassSign(c.Own, c.Opponent, c, cp);

                                BoardKey bk = BoardKey.Of(c.Own, c.Opponent);
                                childKeys[ci] = bk;
                                if (!intraGroupUnique.Add(bk))
                                {
                                    Inc(sibParentChildTrans, "train_sib_intra_group_d4_equiv_children");
                                }

                                PassState pst = ClassifyPassState(c.Own, c.Opponent);
                                childPassStates[ci] = pst;
                                bool hasPass = TryGetPassContinuationPartner(c.Own, c.Opponent, out BoardKey passKey, out _);
                                if (hasPass) Inc(passBoardCounts, $"deep_train_sib_child_{pst}");

                                if (CheckHigherTierForTrain(bk, isPass: false, "deep_train_sib_child", out _)) childExDir = true;
                                if (hasPass && CheckHigherTierForTrain(passKey, isPass: true, "deep_train_sib_child", out _)) childExPass = true;
                            }

                            bool parentEx = runShardIdx >= 0
                                && sibGroupLookup.TryGetValue((df.DirIdx, runShardIdx, gIdx), out SibGroupMeta? gm)
                                && (gm.ParentExcludedDirectD4 || gm.ParentExcludedPassCont);
                            bool childEx = childExDir || childExPass;
                            bool wholeGroupExcl = parentEx || childEx;
                            byte reason = parentEx ? (byte)ExclusionReason.SiblingParentTransposition
                                : childExDir ? (byte)ExclusionReason.SiblingChildTransposition
                                : childExPass ? (byte)ExclusionReason.PassContinuationTransposition : (byte)0;

                            trDigest.RecordSibGroup(df.DirIdx, df.ShardId, d, gIdx, grp.Children.Length, parentEx, childEx, reason);
                            for (int ci = 0; ci < grp.Children.Length; ci++)
                            {
                                RecordTrainOrigin(childKeys[ci], df.DirIdx, fmtBit: 7, gProv[ci].FamilyKey.FamilyHash, wholeGroupExcl, childPassStates[ci]);
                                trDigest.RecordRow(df.DirIdx, df.ShardId, 2, d, pOff - grp.Children.Length + ci, wholeGroupExcl, reason, !parentEx && !childExDir && childExPass);
                            }
                        }
                    }
                }
            }

            // 4D. Summarize multi-round, cross-fold, parent/child, pass-continuation, and post-exclusion residual checks at disc d!
            long discTrainUnique = trainOrigins.Count;
            long discTrainFold2Cross = 0;
            long discTrainMultiRound = 0;
            long discTrainExcludedUnique = 0;

            foreach (KeyValuePair<BoardKey, uint> kv in trainOrigins)
            {
                BoardKey bk = kv.Key;
                uint bits = kv.Value;

                bool anyExcluded = (bits & (1u << 16)) != 0;
                bool anyAccepted = (bits & (1u << 19)) != 0;
                if (anyExcluded)
                {
                    discTrainExcludedUnique++;
                }

                if (anyAccepted)
                {
                    bool MatchesHigherTier(BoardKey k) =>
                        testBoards.Contains(k) || mpcExpBoards.Contains(k) || mpcConfBoards.Contains(k)
                        || valDevExBgBoards.Contains(k) || valDevPlayBoards.Contains(k) || valEsAllBoards.Contains(k)
                        || (devSibChild is not null && devSibChild.Contains(k))
                        || (devPanelStarts is not null && devPanelStarts.Contains(k))
                        || (devPanelChild1 is not null && devPanelChild1.Contains(k))
                        || (protStarts is not null && protStarts.Contains(k))
                        || (protChild1 is not null && protChild1.Contains(k))
                        || (pilotStarts is not null && pilotStarts.Contains(k))
                        || (pilotChild1 is not null && pilotChild1.Contains(k));

                    bool residual = MatchesHigherTier(bk);
                    if (!residual && ((bits & ((1u << 17) | (1u << 18))) != 0))
                    {
                        BoardKey passPartner = BoardKey.Of(bk.MinOpp, bk.MinOwn);
                        residual = MatchesHigherTier(passPartner);
                    }

                    if (residual)
                    {
                        trDigest.ResidualHigherTierOverlapsPostExclusion++;
                        errors.Add($"Residual post-exclusion higher-tier overlap at D{d:00}.");
                    }
                }

                // Cross-round/dir multiplicity & pairwise overlap (all 5 sources: 0=bg, 1=tier1, 2=tier2, 3=s2-c1, 4=s2-c2).
                uint roundMask = bits & 0x1Fu;
                int mult = BitOperations.PopCount(roundMask);
                Inc(trainRoundMult, $"rounds_{mult}");
                if (mult >= 2)
                {
                    discTrainMultiRound++;
                    for (int a = 0; a < roundLabels.Length; a++)
                    {
                        if ((roundMask & (1u << a)) == 0) continue;
                        for (int b = a + 1; b < roundLabels.Length; b++)
                        {
                            if ((roundMask & (1u << b)) != 0)
                            {
                                Inc(crossRoundPairTrain, $"{roundLabels[a]}__x__{roundLabels[b]}");
                            }
                        }
                    }
                }

                // Sibling parent / child / scalar transpositions within TRAIN_CORE.
                bool hasBin = (bits & (1u << 5)) != 0;
                bool hasLab = (bits & (1u << 6)) != 0;
                bool hasSibChild = (bits & (1u << 7)) != 0;
                bool hasSibParent = (bits & (1u << 8)) != 0;
                if (hasSibParent && hasBin) Inc(sibParentChildTrans, "train_sib_parent_vs_bg_bin");
                if (hasSibParent && hasLab) Inc(sibParentChildTrans, "train_sib_parent_vs_deep_lab");
                if (hasSibParent && hasSibChild) Inc(sibParentChildTrans, "train_sib_parent_vs_sib_child");
                if (hasSibChild && hasBin) Inc(sibParentChildTrans, "train_sib_child_vs_bg_bin");
                if (hasSibChild && hasLab) Inc(sibParentChildTrans, "train_sib_child_vs_deep_lab");

                // Cross-fold D4 transpositions (2-fold parity & 5-fold).
                uint fold2 = (bits >> 9) & 0x3u;
                if (fold2 == 0x3u)
                {
                    discTrainFold2Cross++;
                    Inc(crossFold2, "train_all_unique_boards_crossing_2fold");
                    if (hasBin && !hasLab && !hasSibChild && !hasSibParent) Inc(crossFold2, "train_bg_only_crossing_2fold");
                    if (hasLab || hasSibChild || hasSibParent) Inc(crossFold2, "train_deep_involved_crossing_2fold");
                    if (hasSibParent) Inc(crossFold2, "train_sib_parent_crossing_2fold");
                    if (hasSibChild) Inc(crossFold2, "train_sib_child_crossing_2fold");
                }

                uint fold5 = (bits >> 11) & 0x1Fu;
                if (BitOperations.PopCount(fold5) >= 2)
                {
                    Inc(crossFold5, "train_all_unique_boards_crossing_5fold");
                    if (hasLab || hasSibChild || hasSibParent) Inc(crossFold5, "train_deep_involved_crossing_5fold");
                    if (hasSibParent) Inc(crossFold5, "train_sib_parent_crossing_5fold");
                }
            }

            // Cross-round pairwise .sib parent overlap across the 4 deep dirs.
            foreach (byte pMask in trainSibParentsMask.Values)
            {
                if (BitOperations.PopCount(pMask) < 2) continue;
                for (int a = 0; a < deepDirs.Length; a++)
                {
                    if ((pMask & (1 << a)) == 0) continue;
                    for (int b = a + 1; b < deepDirs.Length; b++)
                    {
                        if ((pMask & (1 << b)) != 0)
                        {
                            Inc(crossRoundPairSibParents, $"{roundLabels[1 + a]}__x__{roundLabels[1 + b]}");
                        }
                    }
                }
            }

            // Intra-TRAIN_CORE pass-continuation pairs (OwnMustPass <-> PostPassReceiver) across rounds/folds/formats!
            foreach (KeyValuePair<BoardKey, uint> kv in trainPassBoards)
            {
                if ((kv.Value & (1u << 17)) == 0) continue; // Count each (OwnMustPass, PostPassReceiver) pair once from OwnMustPass side.
                // Reconstruct pass partner from canonical key is NOT valid because BoardKey is canonicalized!
                // Wait: BoardKey.Of(own, opp) and BoardKey.Of(opp, own) ARE related by BoardKey.Of(key.MinOpp, key.MinOwn)!
                // Proof: D4 commutes with swapping (own, opp), so min_{g in D4}(g(opp), g(own)) == BoardKey.Of(MinOpp, MinOwn)!
                BoardKey partnerKey = BoardKey.Of(kv.Key.MinOpp, kv.Key.MinOwn);
                if (trainPassBoards.TryGetValue(partnerKey, out uint partnerBits) && (partnerBits & (1u << 18)) != 0)
                {
                    Inc(crossRolePassCont, "train_intra_own_pass_vs_post_pass_pairs");
                    uint fA = (kv.Value >> 9) & 0x3u;
                    uint fB = (partnerBits >> 9) & 0x3u;
                    if (((fA | fB) == 0x3u))
                    {
                        Inc(crossFold2, "train_pass_continuation_crossing_2fold");
                    }
                }
            }

            perDiscSummaries.Add(new Dictionary<string, object>
            {
                ["discs"] = d,
                ["bg_train_rows"] = discBgTrainRows,
                ["deep_train_rows"] = discDeepTrainRows,
                ["train_unique_boards"] = discTrainUnique,
                ["train_multi_round_boards"] = discTrainMultiRound,
                ["train_2fold_crossing_boards"] = discTrainFold2Cross,
                ["train_excluded_unique_boards"] = discTrainExcludedUnique,
                ["val_es_unique_boards"] = valEsAllBoards.Count,
                ["val_dev_exact_unique_boards"] = valDevExBgBoards.Count,
                ["val_dev_play_unique_boards"] = valDevPlayBoards.Count,
                ["mpc_exposed_unique_boards"] = mpcExpBoards.Count,
                ["mpc_confirm_unique_boards"] = mpcConfBoards.Count,
                ["test_sealed_unique_boards"] = testBoards.Count,
            });
        }

        // ---------------------------------------------------------------------
        // Step 5: Verify every shard group has expected == found == checked > 0
        // ---------------------------------------------------------------------
        var shardGroupSummaries = new List<ShardGroupSummary>(groupTrackers.Count);
        Span<byte> u8 = stackalloc byte[8];
        foreach (GroupTracker gt in groupTrackers.Values.OrderBy(x => x.DirLabel, StringComparer.Ordinal)
            .ThenBy(x => x.Prefix, StringComparer.Ordinal)
            .ThenBy(x => x.SplitName, StringComparer.Ordinal)
            .ThenBy(x => x.ShardTag, StringComparer.Ordinal)
            .ThenBy(x => x.Format, StringComparer.Ordinal))
        {
            if (gt.ShardsExpected <= 0 || gt.ShardsExpected != gt.ShardsFound || gt.ShardsFound != gt.ShardsChecked)
            {
                errors.Add($"Shard count reconciliation failed for {gt.DirLabel}/{gt.Prefix}-{gt.SplitName}-{gt.ShardTag}.{gt.Format}: exp={gt.ShardsExpected}, found={gt.ShardsFound}, checked={gt.ShardsChecked}.");
            }

            if (gt.ExpectedRecords <= 0 || gt.ExpectedRecords != gt.FoundRecords || gt.FoundRecords != gt.CheckedRecords)
            {
                errors.Add($"Record count reconciliation failed for {gt.DirLabel}/{gt.Prefix}-{gt.SplitName}-{gt.ShardTag}.{gt.Format}: exp={gt.ExpectedRecords}, found={gt.FoundRecords}, checked={gt.CheckedRecords}.");
            }

            if (gt.Format == "sib" && (gt.ExpectedGroups <= 0 || gt.ExpectedGroups != gt.FoundGroups || gt.FoundGroups != gt.CheckedGroups))
            {
                errors.Add($"Group count reconciliation failed for {gt.DirLabel}/{gt.Prefix}-{gt.SplitName}-{gt.ShardTag}.{gt.Format}: exp={gt.ExpectedGroups}, found={gt.FoundGroups}, checked={gt.CheckedGroups}.");
            }

            using var thHash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
            foreach (ulong th in gt.TeacherHashes.OrderBy(x => x))
            {
                BinaryPrimitives.WriteUInt64LittleEndian(u8, th);
                thHash.AppendData(u8);
            }

            shardGroupSummaries.Add(new ShardGroupSummary(
                gt.DirLabel, gt.Prefix, gt.SplitName, gt.RoleScope, gt.Format, gt.ShardTag,
                gt.ShardsExpected, gt.ShardsFound, gt.ShardsChecked,
                gt.MinDiscs == int.MaxValue ? 0 : gt.MinDiscs, gt.MaxDiscs,
                gt.ExpectedRecords, gt.FoundRecords, gt.CheckedRecords,
                gt.ExpectedGroups, gt.FoundGroups, gt.CheckedGroups,
                gt.TruncatedFiles, gt.TrailingByteSibFiles, gt.SidecarCountMismatches,
                gt.FieldErrors, gt.RoleManifestErrors, gt.TeacherHashes.Count,
                Convert.ToHexStringLower(thHash.GetHashAndReset())));
        }

        // ---------------------------------------------------------------------
        // Step 6: Independent raw v0002 transcript placement-8 + forced-pass verification
        //         strictly on permitted non-protected roles
        // ---------------------------------------------------------------------
        var allV0002Targets = new List<V0002TargetSample>(v0002Targets.Count + v0002ForcedPassTargets.Count);
        allV0002Targets.AddRange(v0002Targets);
        allV0002Targets.AddRange(v0002ForcedPassTargets);

        V0002TranscriptAuditSummary v0002Summary = VerifyV0002Samples(
            rawV0002Root, allV0002Targets, convertCap, manifest, expectedConvertConfigHash,
            partitionPly8ZeroBlackMoves, bgForcedPassTotal, bgPassBeforePly8Total, bgD12ForcedPassTotal,
            workers, errors);

        // ---------------------------------------------------------------------
        // Step 7: Assemble per-role blind-safe lineage & exclusion digests
        // ---------------------------------------------------------------------
        RoleLineageAndExclusionDigest[] roleDigests =
        [
            trDigest.FinalizeReport(),
            valEsDigest.FinalizeReport(),
            valDevExactDigest.FinalizeReport(),
            valDevPlayDigest.FinalizeReport(),
            mpcExposedDigest.FinalizeReport(),
            mpcConfirmDigest.FinalizeReport(),
            testSealedDigest.FinalizeReport(),
        ];

        bool asymmetricOk = roleDigests.All(rd => rd.RowsDroppedForLowerTierTrain == 0 && rd.ResidualHigherTierOverlapsPostExclusion == 0);
        if (!asymmetricOk)
        {
            errors.Add("Asymmetric blind exclusion invariant failed (non-zero eval drop for Train or non-zero post-exclusion residual overlap).");
        }

        bool lineageClean = errors.Count == 0
            && totalShardsExpected == totalShardsFound
            && totalShardsFound == totalShardsChecked
            && totalFieldErrors == 0
            && totalRoleManifestErrors == 0
            && totalTeacherHashErrors == 0
            && totalSideErrors == 0
            && totalShardGameRootErrors == 0
            && totalPrePly8Rows == 0
            && totalOpeningBookRows == 0
            && totalSibCorruptGroups == 0
            && totalGenuineExactDirectConflicts == 0
            && totalGenuineExactPassContSignConflicts == 0
            && v0002Summary.TotalFailed == 0
            && asymmetricOk;

        var transpositions = new TranspositionMatrixReport(
            CrossRoleDirectD4: crossRoleDirect,
            CrossRolePassContinuation: crossRolePassCont,
            PassContinuationSignChecks: passSignChecks,
            CrossRoundPairwiseTrainUniqueBoards: crossRoundPairTrain,
            TrainUniqueBoardsByRoundMultiplicity: trainRoundMult,
            CrossRoundPairwiseTrainSibParents: crossRoundPairSibParents,
            CrossRoundValEarlyStopUniqueBoards: crossRoundValEs,
            CrossFold2ParityTrain: crossFold2,
            CrossFold5Train: crossFold5,
            SiblingParentAndChildTranspositions: sibParentChildTrans,
            OneSidedPassBoardCountsByRoleAndFormat: passBoardCounts);

        return new FullLineageAuditReport(
            SchemaVersion: "ctl04-lineage-audit-v1",
            GeneratedUtc: DateTime.UtcNow.ToString("O", CultureInfo.InvariantCulture),
            ElapsedSeconds: Math.Round(sw.Elapsed.TotalSeconds, 2),
            ReadOnlyCorpusVerified: true,
            BlindSafeOutputVerified: true,
            AsymmetricExclusionVerified: asymmetricOk,
            Status: lineageClean ? "LINEAGE_VERIFIED_WITH_DOCUMENTED_CROSS_ROLE_EXCLUSIONS_AND_SENTINEL_DEFECTS" : "MISMATCH",
            ManifestSha256: manifest.Sha256Hex.ToUpperInvariant(),
            ChecksumListSha256: lockReport.ChecksumListSha256.ToUpperInvariant(),
            PanelsManifestSha256: lockReport.PanelsManifestSha256.ToUpperInvariant(),
            LockEntriesVerified: lockReport.ChecksumEntriesVerified,
            LockEntriesExpected: lockReport.ChecksumEntriesExpected,
            PartitionFamilies: manifest.Count,
            PanelsChecked: lockReport.PanelsChecked,
            TotalPanelStarts: lockReport.TotalPanelStarts,
            BgAllDataSha256: actualBgAllDataSha,
            BgAllProvSha256: actualBgAllProvSha,
            DeepCombinedUnionSha256: deepCombinedUnionSha,
            AllShardsTableSha256: allShardsTableSha,
            TotalShardsExpected: totalShardsExpected,
            TotalShardsFound: totalShardsFound,
            TotalShardsChecked: totalShardsChecked,
            TotalBgRowsChecked: totalBgRowsChecked,
            TotalDeepLabRowsChecked: totalDeepLabRowsChecked,
            TotalDeepSibGroupsChecked: totalDeepSibGroupsChecked,
            TotalDeepSibChildrenChecked: totalDeepSibChildrenChecked,
            TotalRowsChecked: totalBgRowsChecked + totalDeepLabRowsChecked + totalDeepSibChildrenChecked,
            TotalFieldErrors: totalFieldErrors,
            TotalRoleManifestErrors: totalRoleManifestErrors,
            TotalTeacherHashErrors: totalTeacherHashErrors,
            TotalSideErrors: totalSideErrors,
            TotalShardGameRootErrors: totalShardGameRootErrors,
            TotalPrePly8Rows: totalPrePly8Rows,
            TotalOpeningBookRows: totalOpeningBookRows,
            TotalSibUniqueParents: totalSibUniqueParents,
            TotalSibAmbiguousParents: totalSibAmbiguousParents,
            TotalSibCorruptGroups: totalSibCorruptGroups,
            TotalGenuineExactRows: totalGenuineExactRows,
            TotalMidgameSentinelExactRows: totalMidgameSentinelExactRows,
            TotalGenuineExactDirectConflicts: totalGenuineExactDirectConflicts,
            TotalGenuineExactPassContSignConflicts: totalGenuineExactPassContSignConflicts,
            TotalMidgameSentinelExactConflicts: totalMidgameSentinelExactConflicts,
            ShardGroups: shardGroupSummaries,
            V0002TranscriptAudit: v0002Summary,
            Transpositions: transpositions,
            PerRoleDigests: roleDigests,
            PerDiscLineageSummaries: perDiscSummaries,
            Errors: errors);
    }

    /// <summary>Verifies that a serialized JSON report contains zero private absolute host paths or forbidden patterns.</summary>
    public static void AssertBlindSafeSerializedReport(string jsonText)
    {
        string[] forbiddenSubstrings =
        [
            "C:\\", "c:\\", "C:/", "c:/",
            "Users\\", "Users/", "Udvikling",
            "Training data\\", "Training data/",
        ];
        foreach (string token in forbiddenSubstrings)
        {
            if (jsonText.Contains(token, StringComparison.Ordinal))
            {
                throw new StreamContractViolationException(
                    StreamFaultCode.AttestationInvalid,
                    "Blind-safety check failed: serialized lineage report contains a forbidden private/absolute path token.");
            }
        }
    }

    private static void ValidateDeepLabFields(
        LabeledSample s,
        ProvenanceRecord pr,
        DeepFileMeta df,
        FamilyPartitionManifest manifest,
        GroupTracker gt,
        ref long totalFieldErrors,
        ref long totalRoleManifestErrors,
        ref long totalTeacherHashErrors,
        ref long totalSideErrors,
        ref long totalShardGameRootErrors,
        ref long totalPrePly8Rows,
        ref long totalOpeningBookRows)
    {
        gt.TeacherHashes.Add(pr.TeacherConfigHash);
        bool fieldBad = false;
        if ((s.Own & s.Opponent) != 0 || s.Discs != df.Discs || pr.Stage != df.Discs || pr.SplitId != (byte)df.Split
            || pr.Kind != (byte)s.Kind || pr.Source != (byte)s.Source
            || pr.AchievedDepth != s.Depth || pr.UncertaintyCenti != s.UncertaintyCenti
            || pr.ChildSquare != ProvenanceRecord.RootChildSquare
            || s.ScoreCenti is < -6400 or > 6400
            || !Enum.IsDefined(s.Kind) || !Enum.IsDefined(s.Source))
        {
            fieldBad = true;
            totalFieldErrors++;
        }

        if (df.Discs < 12) totalPrePly8Rows++;
        if (s.Source == LabeledSource.OpeningBook)
        {
            fieldBad = true;
            totalOpeningBookRows++;
        }

        if (df.Prefix == "new" && s.Source is not (LabeledSource.RelabeledEgaroucid or LabeledSource.ForcedPass))
        {
            fieldBad = true;
            totalFieldErrors++;
        }
        else if (df.Prefix == "self" && s.Source is not (LabeledSource.SelfPlayRoot or LabeledSource.ForcedPass))
        {
            fieldBad = true;
            totalFieldErrors++;
        }

        if (pr.TeacherConfigHash == 0)
        {
            fieldBad = true;
            totalTeacherHashErrors++;
        }

        if (df.Prefix == "new")
        {
            int fileId = (int)(pr.GameId >> 32);
            uint lineNo = (uint)(pr.GameId & 0xFFFFFFFFUL);
            if (fileId < 1 || fileId > V0002ExpectedFileCount || lineNo < 1 || lineNo > V0002MaxLinesPerFile || pr.RootId >= 60)
            {
                fieldBad = true;
                totalShardGameRootErrors++;
            }
        }
        else if (df.Prefix == "self")
        {
            int shardId = (int)(pr.GameId >> 32);
            if (shardId != df.ShardId || pr.RootId >= 64)
            {
                fieldBad = true;
                totalShardGameRootErrors++;
            }
        }

        if (pr.Role != df.Role || !manifest.TryGetEntry(pr.FamilyKey, out FamilyManifestEntry? me) || me.Role != df.Role)
        {
            gt.RoleManifestErrors++;
            totalRoleManifestErrors++;
        }

        PassState pst = ClassifyPassState(s.Own, s.Opponent);
        bool sideBad = pr.ActualSide > 1 || (pst == PassState.OwnMustPass && (s.Flags & 1) == 0);
        if (df.Discs == 12 && (pr.PassFlags & 2) == 0)
        {
            if (pr.ActualSide == 0 && BoardKey.Of(s.Own, s.Opponent) != pr.FamilyKey)
            {
                sideBad = true;
            }
            else if (pr.ActualSide == 1 && BoardKey.Of(s.Opponent, s.Own) != pr.FamilyKey)
            {
                sideBad = true;
            }
        }

        if (sideBad)
        {
            fieldBad = true;
            totalSideErrors++;
        }

        if (fieldBad) gt.FieldErrors++;
    }

    private static V0002TranscriptAuditSummary VerifyV0002Samples(
        string? rawV0002Root,
        List<V0002TargetSample> targets,
        int cap,
        FamilyPartitionManifest manifest,
        ulong expectedConvertConfigHash,
        int partitionPly8ZeroBlackMoves,
        long bgForcedPassTotal,
        long bgPassBeforePly8Total,
        long bgD12ForcedPassTotal,
        int workers,
        List<string> errors)
    {
        var verifiedByRole = new Dictionary<string, int>(StringComparer.Ordinal);
        var failedByRole = new Dictionary<string, int>(StringComparer.Ordinal);
        if (string.IsNullOrWhiteSpace(rawV0002Root) || targets.Count == 0)
        {
            return new V0002TranscriptAuditSummary(
                targets.Count, 0, 0, 0, 0, 0, 0, 0, 0,
                partitionPly8ZeroBlackMoves, bgForcedPassTotal, bgPassBeforePly8Total, bgD12ForcedPassTotal,
                verifiedByRole, failedByRole);
        }

        var jobs = new List<(string Path, int FileId, int RandomMoves)>();
        foreach (string rel in RawV0002Folders)
        {
            string folder = Path.Combine(rawV0002Root, rel);
            if (!Directory.Exists(folder)) continue;
            foreach (string moveFolder in Directory.GetDirectories(folder)
                .Where(d => int.TryParse(Path.GetFileName(d), CultureInfo.InvariantCulture, out _))
                .OrderBy(d => int.Parse(Path.GetFileName(d), CultureInfo.InvariantCulture)))
            {
                int rm = int.Parse(Path.GetFileName(moveFolder), CultureInfo.InvariantCulture);
                foreach (string f in Directory.GetFiles(moveFolder, "*.txt").Order(StringComparer.Ordinal))
                {
                    jobs.Add((f, jobs.Count + 1, rm));
                }
            }
        }

        if (jobs.Count == 0)
        {
            errors.Add("Raw v0002 folders not found for independent placement-8 transcript verification.");
            return new V0002TranscriptAuditSummary(
                targets.Count, 0, targets.Count, 0, 0, 0, 0, 0, 0,
                partitionPly8ZeroBlackMoves, bgForcedPassTotal, bgPassBeforePly8Total, bgD12ForcedPassTotal,
                verifiedByRole, failedByRole);
        }

        var jobById = jobs.ToDictionary(j => j.FileId);
        var byFile = targets.GroupBy(t => t.FileId).ToArray();
        int verified = 0, failed = 0, shortPre8 = 0, d4Passed = 0, fpRows = 0, pbfRows = 0, fpAfter8 = 0, anyFp = 0;
        object gate = new();

        Parallel.For(0, byFile.Length, new ParallelOptions { MaxDegreeOfParallelism = workers }, bi =>
        {
            int fileId = byFile[bi].Key;
            List<V0002TargetSample> list = byFile[bi].ToList();
            if (!jobById.TryGetValue(fileId, out var job))
            {
                lock (gate)
                {
                    failed += list.Count;
                    foreach (V0002TargetSample t in list)
                    {
                        failedByRole[t.RoleName] = failedByRole.GetValueOrDefault(t.RoleName) + 1;
                    }
                }

                return;
            }

            var wantedLines = list.Select(x => x.LineNo).ToHashSet();
            var lineMap = new Dictionary<int, string>(wantedLines.Count);
            int curLine = 0;
            foreach (string raw in File.ReadLines(job.Path))
            {
                curLine++;
                if (wantedLines.Contains(curLine))
                {
                    lineMap[curLine] = raw.Trim();
                    if (lineMap.Count == wantedLines.Count) break;
                }
            }

            foreach (V0002TargetSample item in list)
            {
                if (!lineMap.TryGetValue(item.LineNo, out string? recText))
                {
                    lock (gate)
                    {
                        failed++;
                        failedByRole[item.RoleName] = failedByRole.GetValueOrDefault(item.RoleName) + 1;
                    }

                    continue;
                }

                V0002RowReplayResult rr = VerifyV0002TranscriptRowStrict(
                    recText, fileId, item.LineNo, job.RandomMoves, cap, item.Discs,
                    item.Sample, item.Prov, manifest, expectedConvertConfigHash, checkD4TranscriptSymmetries: true);
                lock (gate)
                {
                    if (rr.Success)
                    {
                        verified++;
                        verifiedByRole[item.RoleName] = verifiedByRole.GetValueOrDefault(item.RoleName) + 1;
                        if (rr.AllInitialD4TranscriptSymmetriesMatched) d4Passed++;
                        if (rr.HadForcedPassAtRow) fpRows++;
                        if (rr.PassBeforePly8) pbfRows++;
                        if (rr.ForcedPassImmediatelyAfterPly8) fpAfter8++;
                        if (rr.TranscriptHadAnyForcedPass) anyFp++;
                    }
                    else
                    {
                        failed++;
                        if (rr.FaultCode == StreamFaultCode.PrePly8Rejected) shortPre8++;
                        failedByRole[item.RoleName] = failedByRole.GetValueOrDefault(item.RoleName) + 1;
                    }
                }
            }
        });

        if (failed > 0)
        {
            errors.Add($"v0002 independent placement-8 transcript verification failed: {failed}/{targets.Count}.");
        }

        return new V0002TranscriptAuditSummary(
            TotalRequested: targets.Count,
            TotalVerified: verified,
            TotalFailed: failed,
            ShortOrPre8Rejected: shortPre8,
            D4SymmetryChecksPassed: d4Passed,
            ForcedPassRowsVerified: fpRows,
            PassBeforePly8RowsVerified: pbfRows,
            ForcedPassImmediatelyAfterPly8RowsVerified: fpAfter8,
            TranscriptsWithAnyForcedPassVerified: anyFp,
            PartitionPly8FamiliesWithZeroBlackMoves: partitionPly8ZeroBlackMoves,
            BgTotalRowsWithForcedPassFlag: bgForcedPassTotal,
            BgTotalRowsWithPassBeforePly8Flag: bgPassBeforePly8Total,
            BgD12RowsWithForcedPassFlag: bgD12ForcedPassTotal,
            VerifiedByRole: verifiedByRole,
            FailedByRole: failedByRole);
    }

    private static void LoadPanelAndExposedDevBoards(
        string manifestsDir,
        FamilyPartitionManifest manifest,
        Dictionary<int, HashSet<BoardKey>> protStartsByD,
        Dictionary<int, HashSet<BoardKey>> protStartPassByD,
        Dictionary<int, HashSet<BoardKey>> protChild1ByD,
        Dictionary<int, HashSet<BoardKey>> protChild1PassByD,
        Dictionary<int, HashSet<BoardKey>> pilotStartsByD,
        Dictionary<int, HashSet<BoardKey>> pilotChild1ByD,
        Dictionary<int, HashSet<BoardKey>> devPanelStartsByD,
        Dictionary<int, HashSet<BoardKey>> devPanelChild1ByD,
        Dictionary<int, HashSet<BoardKey>> devSibChildrenByD,
        Dictionary<int, HashSet<BoardKey>> devSibChildPassByD,
        List<string> errors)
    {
        static void AddBoardAndPass(
            Dictionary<int, HashSet<BoardKey>> exactMap,
            Dictionary<int, HashSet<BoardKey>>? passMap,
            ulong own,
            ulong opp)
        {
            int d = BitOperations.PopCount(own | opp);
            if (!exactMap.TryGetValue(d, out HashSet<BoardKey>? set))
            {
                set = [];
                exactMap[d] = set;
            }

            set.Add(BoardKey.Of(own, opp));
            if (passMap is not null && TryGetPassContinuationPartner(own, opp, out BoardKey pk, out _))
            {
                if (!passMap.TryGetValue(d, out HashSet<BoardKey>? pset))
                {
                    pset = [];
                    passMap[d] = pset;
                }

                pset.Add(pk);
            }
        }

        string panelsJsonPath = Path.Combine(manifestsDir, "panels_manifest.json");
        if (File.Exists(panelsJsonPath))
        {
            using JsonDocument doc = JsonDocument.Parse(File.ReadAllText(panelsJsonPath));
            if (doc.RootElement.TryGetProperty("panels", out JsonElement panelsArr))
            {
                foreach (JsonElement p in panelsArr.EnumerateArray())
                {
                    string fileName = p.GetProperty("file").GetString() ?? "";
                    string roleText = p.GetProperty("role").GetString() ?? "";
                    FamilyRole expectedRole = FamilyPartitionManifest.ParseRole(roleText);
                    string full = Path.Combine(manifestsDir, fileName);
                    if (!File.Exists(full)) continue;

                    bool isProtectedReserve = FamilyPartitionManifest.IsReserveRole(expectedRole)
                        && expectedRole != FamilyRole.ResSp05Pilot;
                    bool isPilot = expectedRole == FamilyRole.ResSp05Pilot;
                    bool isExposedDev = expectedRole is FamilyRole.ValDevExact or FamilyRole.ValDevPlay;

                    foreach (string rawLine in File.ReadLines(full))
                    {
                        string trimmed = rawLine.Trim();
                        if (trimmed.Length == 0 || trimmed.StartsWith('#')) continue;
                        string token = trimmed.Split(' ', StringSplitOptions.RemoveEmptyEntries)[0];
                        Placement8RecoveryResult rec = RecoverPlacement8FamilyStrict(token, requireGameOver: false);
                        if (!rec.Success)
                        {
                            errors.Add($"Panel {fileName} start line failed strict placement-8 recovery: {rec.Error}");
                            continue;
                        }

                        if (!manifest.TryGetEntry(rec.FamilyKey, out FamilyManifestEntry? entry) || entry.Role != expectedRole)
                        {
                            errors.Add($"Panel {fileName} start line role violation.");
                            continue;
                        }

                        Board endBoard = rec.EndBoard;
                        Player endPlayer = rec.EndToMove;
                        if (!endBoard.HasLegalMove(endPlayer) && endBoard.HasLegalMove(endPlayer.Opponent()))
                        {
                            endPlayer = endPlayer.Opponent();
                        }

                        ulong own = endBoard.Discs(endPlayer);
                        ulong opp = endBoard.Discs(endPlayer.Opponent());

                        if (isProtectedReserve)
                        {
                            AddBoardAndPass(protStartsByD, protStartPassByD, own, opp);
                        }
                        else if (isPilot)
                        {
                            AddBoardAndPass(pilotStartsByD, null, own, opp);
                        }
                        else if (isExposedDev)
                        {
                            AddBoardAndPass(devPanelStartsByD, null, own, opp);
                        }

                        ulong lm = Bitboards.LegalMoves(own, opp);
                        while (lm != 0)
                        {
                            int sq = BitOperations.TrailingZeroCount(lm);
                            lm &= lm - 1;
                            ulong fl = Bitboards.Flips(own, opp, sq);
                            ulong cOwn = opp ^ fl;
                            ulong cOpp = own ^ fl ^ (1UL << sq);
                            if (isProtectedReserve)
                            {
                                AddBoardAndPass(protChild1ByD, protChild1PassByD, cOwn, cOpp);
                            }
                            else if (isPilot)
                            {
                                AddBoardAndPass(pilotChild1ByD, null, cOwn, cOpp);
                            }
                            else if (isExposedDev)
                            {
                                AddBoardAndPass(devPanelChild1ByD, null, cOwn, cOpp);
                            }
                        }
                    }
                }
            }
        }

        // Load exposed dev .sib children (strict EOF checked).
        foreach (string sibName in (string[])["val_dev_exact_1000.sib", "val_dev_mid_600.sib", "val_dev_exact_pilot96.sib"])
        {
            string p = Path.Combine(manifestsDir, sibName);
            if (!File.Exists(p)) continue;
            BlindAuditCommand.StrictSibReadResult sr = BlindAuditCommand.ReadSibStrict(p);
            if (sr.TrailingBytes != 0)
            {
                errors.Add($"Exposed dev sib {sibName} has {sr.TrailingBytes} trailing bytes.");
            }

            foreach (SiblingGroup g in sr.Groups)
            {
                foreach (LabeledSample c in g.Children)
                {
                    AddBoardAndPass(devSibChildrenByD, devSibChildPassByD, c.Own, c.Opponent);
                }
            }
        }
    }

    private static (Split Split, string RoleScope) BgPrefixToSplitAndRoleScope(string prefix) => prefix switch
    {
        "train" => (Split.Train, "TRAIN_CORE"),
        "validation" => (Split.Validation, "VAL_EARLY_STOP"),
        "val_dev_exact" => (Split.Validation, "VAL_DEV_EXACT"),
        "val_dev_play" => (Split.Validation, "VAL_DEV_PLAY"),
        "test" => (Split.Test, "TEST_SEALED"),
        "mpc" => (Split.Mpc, "MPC_MIXED_EXPOSED_AND_CONFIRM"),
        _ => throw new StreamContractViolationException(StreamFaultCode.ExtraShard, $"Unknown bg stream prefix '{prefix}'."),
    };

    private static bool TryParseDeepShardFileName(
        string fileName,
        out string prefix,
        out Split split,
        out int discs,
        out int shardId,
        out string shardTag,
        out ShardFormat format)
    {
        prefix = "";
        split = Split.Train;
        discs = 0;
        shardId = 0;
        shardTag = "none";
        format = ShardFormat.Lab;

        if (fileName.EndsWith(".lab", StringComparison.OrdinalIgnoreCase))
        {
            format = ShardFormat.Lab;
            fileName = fileName[..^4];
        }
        else if (fileName.EndsWith(".sib", StringComparison.OrdinalIgnoreCase))
        {
            format = ShardFormat.Sib;
            fileName = fileName[..^4];
        }
        else
        {
            return false;
        }

        string[] parts = fileName.Split('-');
        if (parts.Length is not (3 or 4)) return false;
        prefix = parts[0].ToLowerInvariant();
        if (prefix is not ("new" or "self" or "sib" or "old")) return false;
        if (!Enum.TryParse(parts[1], ignoreCase: true, out split)) return false;
        if (!parts[2].StartsWith('d') || parts[2].Length != 3 || !int.TryParse(parts[2].AsSpan(1), NumberStyles.None, CultureInfo.InvariantCulture, out discs))
        {
            return false;
        }

        if (parts.Length == 4)
        {
            if (!parts[3].StartsWith('s') || parts[3].Length < 2 || !int.TryParse(parts[3].AsSpan(1), NumberStyles.None, CultureInfo.InvariantCulture, out shardId))
            {
                return false;
            }

            shardTag = parts[3].ToLowerInvariant();
        }

        return true;
    }

    private static string MakeSafeDeepLabel(string dir)
    {
        string normalized = Path.GetFullPath(dir).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
        string leaf = Path.GetFileName(normalized);
        string parent = Path.GetFileName(Path.GetDirectoryName(normalized) ?? "");
        return parent.Equals("sp05-clean-r", StringComparison.OrdinalIgnoreCase)
            ? $"sp05-clean-r/{leaf}"
            : leaf;
    }

    private static void ReadExactly(Stream stream, Span<byte> buffer)
    {
        int total = 0;
        while (total < buffer.Length)
        {
            int n = stream.Read(buffer[total..]);
            if (n == 0)
            {
                throw new EndOfStreamException($"Unexpected EOF after {total}/{buffer.Length} bytes.");
            }

            total += n;
        }
    }
}
