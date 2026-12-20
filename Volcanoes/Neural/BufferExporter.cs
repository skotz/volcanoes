using Newtonsoft.Json;
using System;
using System.Buffers.Binary;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Volcano.Engine;
using Volcano.Game;

namespace Volcano.Neural
{
    internal static class BufferExporter
    {
        public const string DefaultBufferPath = @"J:\AlphaZero\20261125-gcnii-12-128-path-100i\training-buffer.dat";
        public const string DefaultReplayPath = @"C:\Users\Scott\Documents\My Games\Volcanoes\";

        private const string ReadmeFileName = "distillation-readme.md";
        private const string DistillationFileName = "distillation-dataset.bin";
        private const int ReplayIterationCount = 20;

        // Zero-based CSV column holding the transcript, matching OpeningBook.
        private const int TranscriptColumn = 7;
        private const byte ReplaySourceFlag = 0;
        private const byte ExternalSourceFlag = 1;

        private const int DistillationHeaderSize = 32;
        private const int DistillationRecordSize = 336;
        private const int BoardStateOffset = 0;
        private const int LegalMoveMaskOffset = 80;
        private const int TeacherPolicyLogitsOffset = 160;
        private const int TeacherValueOffset = 320;
        private const int NextMoveIsAllGrowOffset = 322;
        private const int SourceFlagOffset = 323;
        private const int TurnNumberOffset = 324;
        private const uint DistillationVersion = 1;
        private const uint TileChannelCount = 9;
        private const int DistillationBatchSize = 256;
        private const double EarlyPlyKeepRate = 0.125;

        public static void Export(string bufferPath = DefaultBufferPath, string replayPath = DefaultReplayPath)
        {
            var engine = new AlphaZeroGraphEngine(VolcanoGraphZeroVersion.V2);
            Export(bufferPath, replayPath, AppContext.BaseDirectory, engine.EvaluateRaw, new Random());
        }

        internal static void Export(string bufferPath, string replayPath, string outputDirectory, Func<IReadOnlyList<Board>, AlphaZeroRawEval[]> evaluateBatch, Random random)
        {
            ArgumentException.ThrowIfNullOrWhiteSpace(bufferPath);
            ArgumentException.ThrowIfNullOrWhiteSpace(replayPath);
            ArgumentException.ThrowIfNullOrWhiteSpace(outputDirectory);
            ArgumentNullException.ThrowIfNull(evaluateBatch);
            ArgumentNullException.ThrowIfNull(random);

            Directory.CreateDirectory(outputDirectory);
            string outputPath = Path.Combine(outputDirectory, DistillationFileName);
            string readmePath = Path.Combine(outputDirectory, ReadmeFileName);
            string tempPath = Path.Combine(outputDirectory, $".distillation-{Guid.NewGuid():N}.tmp");

            try
            {
                ulong sampleCount = 0;
                ulong replayPositions = 0;
                ulong recordedPositions = 0;
                using (var output = new FileStream(tempPath, FileMode.CreateNew, FileAccess.Write, FileShare.None))
                {
                    output.Write(CreateDistillationHeader(0));

                    var batch = new List<DistillationCandidate>(DistillationBatchSize);
                    foreach (var candidate in EnumerateDistillationCandidates(bufferPath, replayPath, random))
                    {
                        batch.Add(candidate);
                        if (candidate.SourceFlag == ReplaySourceFlag)
                            replayPositions++;
                        else
                            recordedPositions++;
                        if (batch.Count == DistillationBatchSize)
                        {
                            sampleCount += WriteDistillationBatch(output, batch, evaluateBatch);
                            batch.Clear();
                        }
                    }
                    sampleCount += WriteDistillationBatch(output, batch, evaluateBatch);

                    output.Seek(0, SeekOrigin.Begin);
                    output.Write(CreateDistillationHeader(sampleCount));
                }

                File.WriteAllText(readmePath, CreateReadme(replayPositions, recordedPositions));
                File.Move(tempPath, outputPath, true);
            }
            finally
            {
                if (File.Exists(tempPath))
                    File.Delete(tempPath);
            }
        }

        private static ulong WriteDistillationBatch(Stream output, List<DistillationCandidate> batch, Func<IReadOnlyList<Board>, AlphaZeroRawEval[]> evaluateBatch)
        {
            if (batch.Count == 0)
                return 0;

            AlphaZeroRawEval[] results = evaluateBatch(batch.Select(candidate => candidate.Neutral).ToList());
            if (results == null || results.Length != batch.Count)
                throw new InvalidDataException("The teacher returned a different number of results than boards.");

            var records = new byte[batch.Count * DistillationRecordSize];
            for (int i = 0; i < batch.Count; i++)
                WriteDistillationRecord(records.AsSpan(i * DistillationRecordSize, DistillationRecordSize), batch[i], results[i]);

            output.Write(records);
            return (ulong)batch.Count;
        }

        private static void WriteDistillationRecord(Span<byte> record, DistillationCandidate candidate, AlphaZeroRawEval result)
        {
            if (result?.Logits == null || result.Logits.Length != GameRule.Cells)
                throw new InvalidDataException("The teacher returned an unexpected number of policy logits.");
            if (!float.IsFinite(result.Value))
                throw new InvalidDataException("The teacher returned a non-finite value.");

            record.Clear();
            for (int tile = 0; tile < GameRule.Cells; tile++)
            {
                int tileValue = candidate.Neutral.Tiles[tile];
                if (tileValue < -4 || tileValue > 4)
                    throw new InvalidDataException($"Tile value {tileValue} is outside [-4, 4].");

                record[BoardStateOffset + tile] = unchecked((byte)(sbyte)tileValue);
                record[LegalMoveMaskOffset + tile] = candidate.LegalMoves[tile] ? (byte)1 : (byte)0;

                Half logit = (Half)result.Logits[tile];
                if (Half.IsNaN(logit) || Half.IsInfinity(logit))
                    throw new InvalidDataException("The teacher returned a non-finite policy logit.");
                BinaryPrimitives.WriteUInt16LittleEndian(record.Slice(TeacherPolicyLogitsOffset + tile * sizeof(ushort), sizeof(ushort)), BitConverter.HalfToUInt16Bits(logit));
            }

            Half teacherValue = (Half)result.Value;
            if (Half.IsNaN(teacherValue) || Half.IsInfinity(teacherValue))
                throw new InvalidDataException("The teacher returned a non-finite value.");

            BinaryPrimitives.WriteUInt16LittleEndian(record.Slice(TeacherValueOffset, sizeof(ushort)), BitConverter.HalfToUInt16Bits(teacherValue));
            record[NextMoveIsAllGrowOffset] = candidate.NextMoveIsAllGrow ? (byte)1 : (byte)0;
            record[SourceFlagOffset] = candidate.SourceFlag;
            BinaryPrimitives.WriteUInt16LittleEndian(record.Slice(TurnNumberOffset, sizeof(ushort)), (ushort)candidate.TurnNumber);
        }

        private static byte[] CreateDistillationHeader(ulong sampleCount)
        {
            var header = new byte[DistillationHeaderSize];
            "DST1"u8.CopyTo(header);
            BinaryPrimitives.WriteUInt32LittleEndian(header.AsSpan(4), DistillationVersion);
            BinaryPrimitives.WriteUInt64LittleEndian(header.AsSpan(8), sampleCount);
            BinaryPrimitives.WriteUInt32LittleEndian(header.AsSpan(16), (uint)GameRule.Cells);
            BinaryPrimitives.WriteUInt32LittleEndian(header.AsSpan(20), TileChannelCount);
            return header;
        }

        private static IEnumerable<DistillationCandidate> EnumerateDistillationCandidates(string bufferPath, string replayPath, Random random)
        {
            var game = new GameRule();

            var recentIterations = new Queue<List<Board>>();
            foreach (var iteration in ReadBufferIterations(bufferPath))
            {
                recentIterations.Enqueue(iteration);
                if (recentIterations.Count > ReplayIterationCount)
                    recentIterations.Dequeue();
            }
            foreach (var state in recentIterations.SelectMany(iteration => iteration))
            {
                foreach (var candidate in CreateCandidates(game, state, ReplaySourceFlag, random))
                    yield return candidate;
            }

            foreach (var file in Directory.EnumerateFiles(replayPath, "*.csv").OrderBy(path => path, StringComparer.OrdinalIgnoreCase))
            {
                if (!Path.GetFileName(file).Contains("-data-"))
                    continue;

                var transcripts = File.ReadLines(file).Skip(1)
                    .Select(line => line.Split(","))
                    .Where(cols => cols.Length > TranscriptColumn)
                    .Select(cols => cols[TranscriptColumn]);

                foreach (var transcript in transcripts)
                {
                    var loaded = new VolcanoGame();
                    if (!loaded.LoadTranscript(transcript))
                        continue;

                    var board = new Board();
                    foreach (int move in loaded.MoveHistory)
                    {
                        // Growth moves advance the board but are not player decisions, so they produce no samples.
                        if (move != Constants.AllGrowMove)
                        {
                            foreach (var candidate in CreateCandidates(game, board, ExternalSourceFlag, random))
                                yield return candidate;
                        }
                        board.MakeMove(move, true, false);
                    }
                    foreach (var candidate in CreateCandidates(game, board, ExternalSourceFlag, random))
                        yield return candidate;
                }
            }
        }

        private static IEnumerable<DistillationCandidate> CreateCandidates(GameRule game, Board state, byte sourceFlag, Random random)
        {
            if (state.Winner != Player.Empty)
                yield break;

            var neutral = game.ChangePerspective(state, Player.One);
            bool[] legalMoves = game.GetValidMoves(neutral);
            if (!legalMoves.Any(isLegal => isLegal))
                yield break;

            int turnNumber = neutral.GetAbsoluteTurn() - 1;
            if (turnNumber < 0 || turnNumber > ushort.MaxValue)
                throw new InvalidDataException($"Turn number {turnNumber} cannot be stored in a record.");

            if (turnNumber <= 1 && random.NextDouble() >= EarlyPlyKeepRate)
                yield break;

            bool nextMoveIsAllGrow = neutral.GetMoveTypeForTurn(neutral.Turn + 1) == MoveType.AllGrow;
            yield return new DistillationCandidate(neutral, legalMoves, nextMoveIsAllGrow, sourceFlag, turnNumber);
        }

        private static IEnumerable<List<Board>> ReadBufferIterations(string bufferPath)
        {
            using var input = File.OpenText(bufferPath);
            using var reader = new JsonTextReader(input) { SupportMultipleContent = true };
            var serializer = JsonSerializer.CreateDefault();

            while (reader.Read())
            {
                if (reader.TokenType != JsonToken.StartObject)
                    throw new JsonSerializationException("Expected a training iteration object.");

                var states = new List<Board>();
                bool foundStates = false;
                bool completedIteration = false;
                while (reader.Read())
                {
                    if (reader.TokenType == JsonToken.EndObject)
                    {
                        completedIteration = true;
                        break;
                    }
                    if (reader.TokenType != JsonToken.PropertyName)
                        throw new JsonSerializationException("Expected a training iteration property.");

                    string property = (string)reader.Value;
                    if (!reader.Read())
                        throw new JsonSerializationException("Unexpected end of training iteration.");

                    if (property != "States")
                    {
                        reader.Skip();
                        continue;
                    }
                    if (foundStates || reader.TokenType != JsonToken.StartArray)
                        throw new JsonSerializationException("Expected one States array per training iteration.");
                    foundStates = true;

                    bool completedStates = false;
                    while (reader.Read())
                    {
                        if (reader.TokenType == JsonToken.EndArray)
                        {
                            completedStates = true;
                            break;
                        }
                        if (reader.TokenType != JsonToken.StartObject)
                            throw new JsonSerializationException("Expected a board in the States array.");

                        var state = serializer.Deserialize<Board>(reader);
                        if (state?.Tiles == null || state.Tiles.Length != GameRule.Cells ||
                            state.Dormant == null || state.Dormant.Length != GameRule.Cells ||
                            state.Tiles.Any(tile => tile < -4 || tile > 4) ||
                            (state.Player != Player.One && state.Player != Player.Two))
                            throw new JsonSerializationException("Invalid board in the States array.");

                        states.Add(state);
                    }
                    if (!completedStates)
                        throw new JsonSerializationException("Unexpected end of States array.");
                }
                if (!completedIteration || !foundStates)
                    throw new JsonSerializationException("Incomplete training iteration or missing States array.");

                yield return states;
            }
        }

        private sealed record DistillationCandidate(Board Neutral, bool[] LegalMoves, bool NextMoveIsAllGrow, byte SourceFlag, int TurnNumber);

        private static string CreateReadme(ulong replayPositions, ulong recordedPositions)
        {
            return "# Distillation dataset\n\n" +
                "`distillation-dataset.bin` is written by `BufferExporter.Export`. Teacher outputs come from the V2 network " +
                "`Models/volcanozero-gcnii-v2-12r-128w-204800g.dat` through `AlphaZeroGraphEngine.EvaluateRaw`, which converts each board " +
                "to player one's perspective before the forward pass. It is a little-endian binary file: " +
                "a 32-byte header followed by SampleCount fixed-size records of 336 bytes each, so the file size is 32 + 336 * SampleCount bytes. " +
                "Fields are packed with no padding except where listed.\n\n" +
                "Sample counts:\n\n" +
                "| Source | Positions |\n| :--- | ---: |\n" +
                $"| Replay buffer (last {ReplayIterationCount} iterations) | {replayPositions} |\n" +
                $"| Recorded games (`*-data-*.csv`) | {recordedPositions} |\n" +
                $"| Total | {replayPositions + recordedPositions} |\n\n" +
                "Header (32 bytes):\n\n" +
                "| Offset | Size | Type | Field | Value |\n| ---: | ---: | :--- | :--- | :--- |\n" +
                "| 0 | 4 | char[4] | Magic | `DST1` |\n" +
                "| 4 | 4 | uint32 | Version | 1 |\n" +
                "| 8 | 8 | uint64 | SampleCount | Number of records |\n" +
                "| 16 | 4 | uint32 | TileCount | 80 |\n" +
                "| 20 | 4 | uint32 | TileChannelCount | 9 |\n" +
                "| 24 | 8 | uint8[8] | Reserved | Zero |\n\n" +
                "Tile order (zero-based; index 80 is the all-grow move and is not a tile):\n\n" +
                "| Index | Tile |\n| ---: | :--- |\n" +
                string.Join("\n", Enumerable.Range(0, GameRule.Cells).Select(i => $"| {i} | {Constants.TileNames[i]} |")) + "\n\n" +
                "Record (336 bytes, repeated SampleCount times):\n\n" +
                "| Offset | Size | Type | Field | Meaning |\n| ---: | ---: | :--- | :--- | :--- |\n" +
                "| 0 | 80 | int8[80] | BoardState | Tile values from -4 to 4 in the tile order above. Positive values belong to the player to move, negative to the opponent, and 0 is empty. Expand to a [80, 9] one-hot tensor with channel = value + 4. |\n" +
                "| 80 | 80 | uint8[80] | LegalMoveMask | 1 if the tile is a legal move this turn, otherwise 0. |\n" +
                "| 160 | 160 | float16[80] | TeacherPolicyLogits | Raw, unmasked, pre-softmax policy logits from the teacher's policy head. Apply temperature and legal-move masking during training. |\n" +
                "| 320 | 2 | float16 | TeacherValue | Teacher value head output in [-1, 1] from the player-to-move perspective. |\n" +
                "| 322 | 1 | uint8 | NextMoveIsAllGrow | 1 if this position is the player's first move of a two-move turn (the next move is all-grow), otherwise 0. |\n" +
                "| 323 | 1 | uint8 | SourceFlag | 0 = replay buffer (last 20 iterations), 1 = external top-bot match. |\n" +
                "| 324 | 2 | uint16 | TurnNumber | Zero-based ply, Board.GetAbsoluteTurn() - 1, so the starting position is 0. All-grow turns count. |\n" +
                "| 326 | 10 | uint8[10] | Padding | Zero. |\n\n" +
                "Sample semantics:\n\n" +
                "- Each record is one board state, canonicalized to the player to move as Player One. The board, legal mask, and teacher outputs all use that same perspective.\n" +
                "- No MCTS search is run during export, and game outcomes are not stored.\n" +
                "- States with no legal tile moves are skipped, as are finished games. Growth moves in recorded transcripts advance the board but are not player decisions, so they produce no samples.\n" +
                "- Ply 0 and ply 1 (TurnNumber 0 and 1) are each kept with probability 12.5%, so duplicate openings do not dominate. The sample count varies between runs.\n" +
                "- Replay samples come from the last 20 iterations of the training buffer. External samples come from every `*-data-*.csv` file in the replay folder. Column index 7 (`Transcript`) is replayed, and only transcripts that load are used.\n" +
                "- Every teacher logit and value is checked to be finite before its record is written. Export fails otherwise.\n";
        }
    }
}