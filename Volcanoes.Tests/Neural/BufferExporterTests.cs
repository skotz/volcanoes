using System.Buffers.Binary;
using System.Text;
using FluentAssertions;
using Newtonsoft.Json;
using Volcano.Engine;
using Volcano.Game;
using Volcano.Neural;

namespace Volcanoes.Tests.Neural
{
    public class BufferExporterTests
    {
        private const string Transcript = "N26 N10 G N28 S39 G N12 S37 G N19 N18 G S17 N27 G N19+ N38 G N11 N40 G N11";

        [Fact]
        public void Export_InvalidInputDoesNotReplaceExistingOutput()
        {
            var directory = CreateDirectory();
            try
            {
                var input = Path.Combine(directory, "buffer.dat");
                File.WriteAllText(input, "{\"States\":[{\"Tiles\":[1]}]}");
                var output = Path.Combine(directory, "distillation-dataset.bin");
                File.WriteAllText(output, "original");

                Action export = () => BufferExporter.Export(input, directory, directory, _ => throw new Exception("must not evaluate"), new FixedRandom(0));
                export.Should().Throw<JsonSerializationException>();
                File.ReadAllText(output).Should().Be("original");
                Directory.GetFiles(directory, "*.tmp").Should().BeEmpty();
            }
            finally
            {
                Directory.Delete(directory, true);
            }
        }

        [Fact]
        public void EvaluateRaw_ChangesPerspectiveToPlayerOne()
        {
            var board = new Board { Player = Player.Two, Turn = 4 };
            board.Tiles[0] = -2;
            board.Tiles[4] = 1;
            var engine = new AlphaZeroGraphEngine(VolcanoGraphZeroVersion.V2);
            var expected = engine.EvaluateRaw(new[] { new GameRule().ChangePerspective(board, Player.One) })[0];

            var actual = engine.EvaluateRaw(new[] { board })[0];

            actual.Value.Should().BeApproximately(expected.Value, 1e-5f);
            for (int i = 0; i < 80; i++)
                actual.Logits[i].Should().BeApproximately(expected.Logits[i], 1e-5f);
        }

        [Fact]
        public void Export_WritesHeaderAndRecordLayout()
        {
            var directory = CreateDirectory();
            try
            {
                var board = new Board { Player = Player.Two, Turn = 4 };
                board.Tiles[0] = -2;
                board.Tiles[4] = 1;
                board.Tiles[79] = 4;
                var input = WriteBuffer(directory, new[] { board });
                var seen = new List<Board>();

                BufferExporter.Export(input, directory, directory, boards =>
                {
                    seen.AddRange(boards);
                    return FakeRawEvaluate(boards);
                }, new FixedRandom(0));

                var bytes = File.ReadAllBytes(Path.Combine(directory, "distillation-dataset.bin"));
                var sampleCount = BinaryPrimitives.ReadUInt64LittleEndian(bytes.AsSpan(8));
                sampleCount.Should().BeGreaterThan(0UL);
                bytes.Should().HaveCount((int)(32 + 336 * sampleCount));
                Encoding.ASCII.GetString(bytes, 0, 4).Should().Be("DST1");
                BinaryPrimitives.ReadUInt32LittleEndian(bytes.AsSpan(4)).Should().Be(1u);
                BinaryPrimitives.ReadUInt32LittleEndian(bytes.AsSpan(16)).Should().Be(80u);
                BinaryPrimitives.ReadUInt32LittleEndian(bytes.AsSpan(20)).Should().Be(9u);
                bytes.AsSpan(24, 8).ToArray().Should().OnlyContain(b => b == 0);

                var game = new GameRule();
                var neutral = game.ChangePerspective(board, Player.One);
                var legal = game.GetValidMoves(neutral);
                seen[0].Player.Should().Be(Player.One);

                var record = bytes.AsSpan(32, 336);
                for (int tile = 0; tile < 80; tile++)
                {
                    ((sbyte)record[tile]).Should().Be((sbyte)neutral.Tiles[tile]);
                    record[80 + tile].Should().Be(legal[tile] ? (byte)1 : (byte)0);
                    var logit = BitConverter.UInt16BitsToHalf(BinaryPrimitives.ReadUInt16LittleEndian(record.Slice(160 + tile * 2, 2)));
                    ((float)logit).Should().Be(tile - 40f);
                }
                var value = BitConverter.UInt16BitsToHalf(BinaryPrimitives.ReadUInt16LittleEndian(record.Slice(320, 2)));
                ((float)value).Should().Be(-0.5f);
                record[322].Should().Be(neutral.GetMoveTypeForTurn(neutral.Turn + 1) == MoveType.AllGrow ? (byte)1 : (byte)0);
                record[323].Should().Be((byte)0);
                BinaryPrimitives.ReadUInt16LittleEndian(record.Slice(324, 2)).Should().Be((ushort)3);
                record.Slice(326, 10).ToArray().Should().OnlyContain(b => b == 0);

                var readme = File.ReadAllText(Path.Combine(directory, "distillation-readme.md"));
                readme.Should().Contain("`distillation-dataset.bin` is written by").And.Contain("| 324 | 2 | uint16 | TurnNumber |");
                readme.Should().Contain("| Replay buffer (last 20 iterations) | 1 |");
            }
            finally
            {
                Directory.Delete(directory, true);
            }
        }

        [Fact]
        public void Export_NonFiniteTeacherOutput_WritesNothing()
        {
            var directory = CreateDirectory();
            try
            {
                var input = WriteBuffer(directory, new[] { new Board { Player = Player.Two, Turn = 4 } });
                Func<IReadOnlyList<Board>, AlphaZeroRawEval[]> evaluate = boards => boards
                    .Select(_ => new AlphaZeroRawEval { Logits = Enumerable.Repeat(float.NaN, 80).ToArray(), Value = 0f })
                    .ToArray();

                Action export = () => BufferExporter.Export(input, directory, directory, evaluate, new FixedRandom(0));

                export.Should().Throw<InvalidDataException>();
                File.Exists(Path.Combine(directory, "distillation-dataset.bin")).Should().BeFalse();
                Directory.GetFiles(directory, "*.tmp").Should().BeEmpty();
            }
            finally
            {
                Directory.Delete(directory, true);
            }
        }

        [Fact]
        public void Export_SubsamplesEarlyPlies()
        {
            var directory = CreateDirectory();
            try
            {
                var opening = new Board();
                var later = new Board { Player = Player.Two, Turn = 4 };
                var input = WriteBuffer(directory, new[] { opening, later });

                BufferExporter.Export(input, directory, directory, FakeRawEvaluate, new FixedRandom(0.99));

                var bytes = File.ReadAllBytes(Path.Combine(directory, "distillation-dataset.bin"));
                BinaryPrimitives.ReadUInt64LittleEndian(bytes.AsSpan(8)).Should().Be(1UL);
                BinaryPrimitives.ReadUInt16LittleEndian(bytes.AsSpan(32 + 324, 2)).Should().Be((ushort)3);
            }
            finally
            {
                Directory.Delete(directory, true);
            }
        }

        [Fact]
        public void Export_ReplaysOnlyDataCsvTranscriptsThatLoad()
        {
            var directory = CreateDirectory();
            var replay = Path.Combine(directory, "replay");
            Directory.CreateDirectory(replay);
            try
            {
                var input = WriteBuffer(directory);
                var header = "Id,Name,Score,Date,Seed,Mode,Start,Transcript";
                var dataFile = Path.Combine(replay, "Bot-data-1.csv");
                var summaryFile = Path.Combine(replay, "Bot-summary.csv");
                File.WriteAllLines(dataFile, new[] { header, "1,a,2,3,4,5,6,N99 N99", "2,a,2,3,4,5,6," + Transcript, "3,a,2,3" });
                File.WriteAllLines(summaryFile, new[] { header, "1,a,2,3,4,5,6," + Transcript });

                BufferExporter.Export(input, replay, directory, FakeRawEvaluate, new FixedRandom(0));
                var withSummary = File.ReadAllBytes(Path.Combine(directory, "distillation-dataset.bin"));
                var countWithSummary = BinaryPrimitives.ReadUInt64LittleEndian(withSummary.AsSpan(8));
                countWithSummary.Should().BeGreaterThan(0UL);
                for (int i = 0; i < (int)countWithSummary; i++)
                    withSummary[32 + i * 336 + 323].Should().Be((byte)1);

                File.Delete(summaryFile);
                BufferExporter.Export(input, replay, directory, FakeRawEvaluate, new FixedRandom(0));
                var dataOnly = File.ReadAllBytes(Path.Combine(directory, "distillation-dataset.bin"));
                BinaryPrimitives.ReadUInt64LittleEndian(dataOnly.AsSpan(8)).Should().Be(countWithSummary);
            }
            finally
            {
                Directory.Delete(directory, true);
            }
        }

        private static AlphaZeroRawEval[] FakeRawEvaluate(IReadOnlyList<Board> boards)
        {
            return boards
                .Select(_ => new AlphaZeroRawEval { Logits = Enumerable.Range(0, 80).Select(i => i - 40f).ToArray(), Value = -0.5f })
                .ToArray();
        }

        private static string CreateDirectory()
        {
            var directory = Path.Combine(Path.GetTempPath(), "volcano-buffer-test-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(directory);
            return directory;
        }

        private static string WriteBuffer(string directory, params Board[][] iterations)
        {
            var path = Path.Combine(directory, "buffer.dat");
            File.WriteAllLines(path, iterations.Select(states => JsonConvert.SerializeObject(new
            {
                States = states,
                Probs = states.Select(_ => new double[80]),
                Values = states.Select(_ => 0f)
            })));
            return path;
        }

        private sealed class FixedRandom(double value) : Random
        {
            public override double NextDouble() => value;
        }
    }
}