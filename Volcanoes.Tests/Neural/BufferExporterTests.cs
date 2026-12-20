using FluentAssertions;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using Volcano.Engine;
using Volcano.Game;
using Volcano.Neural;

namespace Volcanoes.Tests.Neural
{
    public class BufferExporterTests
    {
        [Fact]
        public void Export_StreamsIterationsInOrderAndNormalizesPlayerPerspective()
        {
            var directory = CreateDirectory();
            try
            {
                var first = new Board();
                first.Tiles[0] = 4;
                var second = new Board { Player = Player.Two, Turn = 4 };
                second.Tiles[0] = -3;
                second.Tiles[79] = 2;
                var alreadyFlipped = new Board { Player = Player.One, Flipped = true, Turn = 7 };
                alreadyFlipped.Tiles[1] = 2;
                var input = WriteBuffer(directory, new[] { first, second }, new[] { alreadyFlipped });
                var seen = new List<Board>();

                BufferExporter.Export(input, directory, board =>
                {
                    seen.Add(board);
                    return new AlphaZeroEval { Policy = Enumerable.Range(0, 80).Select(i => i / 80f).ToArray(), Value = 0.25f };
                });

                var samples = JArray.Parse(File.ReadAllText(Path.Combine(directory, "training-buffer-translated.json")));
                samples.Should().HaveCount(3);
                samples[0]["state"]!.Values<int>().Should().Equal(first.Tiles);
                samples[1]["state"]!.Values<int>().Should().Equal(second.Tiles.Select(i => -i));
                samples[2]["state"]!.Values<int>().Should().Equal(alreadyFlipped.Tiles);
                samples.Select(sample => sample["nextMoveIsAllGrow"]!.Value<bool>()).Should().Equal(false, false, false);
                var policy = samples[1]["policy"]!.Values<float>().ToArray();
                policy[79].Should().Be(0f);
                policy[1].Should().BeApproximately(1f / 3081f, 1e-7f);
                policy[78].Should().BeApproximately(78f / 3081f, 1e-6f);
                policy.Sum().Should().BeApproximately(1f, 1e-6f);
                samples[1]["value"]!.Value<float>().Should().Be(0.25f);
                seen[1].Player.Should().Be(Player.One);
                seen[1].Turn.Should().Be(7);
                second.Tiles[0].Should().Be(-3);

                var readme = File.ReadAllText(Path.Combine(directory, "training-buffer.readme.md"));
                for (int i = 0; i < 80; i++)
                    readme.Should().Contain($"| {i} | {Constants.TileNames[i]} |");
                readme.Should().Contain("player to move").And.Contain("nextMoveIsAllGrow").And.Contain("illegal tile moves set to zero");
            }
            finally
            {
                Directory.Delete(directory, true);
            }
        }

        [Fact]
        public void Export_GrowthFlagAndNoLegalTiles_AreRepresented()
        {
            var directory = CreateDirectory();
            try
            {
                var beforeGrowth = new Board { Player = Player.Two, Turn = 2 };
                var allGrow = new Board { Player = Player.One, Turn = 3 };
                var input = WriteBuffer(directory, new[] { beforeGrowth, allGrow });

                BufferExporter.Export(input, directory, _ => new AlphaZeroEval { Policy = Enumerable.Repeat(1f / 80, 80).ToArray(), Value = 0f });

                var samples = JArray.Parse(File.ReadAllText(Path.Combine(directory, "training-buffer-translated.json")));
                samples[0]["nextMoveIsAllGrow"]!.Value<bool>().Should().BeTrue();
                samples[0]["policy"]!.Values<float>().Sum().Should().BeApproximately(1f, 1e-6f);
                samples[1]["nextMoveIsAllGrow"]!.Value<bool>().Should().BeFalse();
                samples[1]["policy"]!.Values<float>().Should().OnlyContain(value => value == 0f);
            }
            finally
            {
                Directory.Delete(directory, true);
            }
        }

        [Fact]
        public void Export_InvalidInputDoesNotReplaceExistingOutput()
        {
            var directory = CreateDirectory();
            try
            {
                var input = Path.Combine(directory, "buffer.dat");
                File.WriteAllText(input, "{\"States\":[{\"Tiles\":[1]}]}");
                var output = Path.Combine(directory, "training-buffer-translated.json");
                File.WriteAllText(output, "original");

                Action export = () => BufferExporter.Export(input, directory, _ => throw new Exception("must not evaluate"));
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
        public void Export_WithV2EngineWritesItsNetworkPredictions()
        {
            var directory = CreateDirectory();
            try
            {
                var board = new Board { Player = Player.Two, Turn = 4 };
                board.Tiles[0] = -2;
                board.Tiles[4] = 1;
                var input = WriteBuffer(directory, new[] { board });
                var engine = new AlphaZeroGraphEngine(VolcanoGraphZeroVersion.V2);
                var expected = engine.Evaluate(board);
                var neutral = new GameRule().ChangePerspective(board, Player.One);
                PolicyMath.MaskAndNormalize(expected.Policy, new GameRule().GetValidMoves(neutral));

                BufferExporter.Export(input, directory, engine.Evaluate);

                var sample = JArray.Parse(File.ReadAllText(Path.Combine(directory, "training-buffer-translated.json"))).Single();
                sample["state"]!.Values<int>().Should().Equal(board.Tiles.Select(i => -i));
                var policy = sample["policy"]!.Values<float>().ToArray();
                policy.Should().HaveCount(80);
                policy[4].Should().Be(0f);
                for (int i = 0; i < policy.Length; i++)
                    policy[i].Should().BeApproximately(expected.Policy[i], 1e-6f);
                policy.Sum().Should().BeApproximately(1f, 1e-5f);
                sample["value"]!.Value<float>().Should().BeApproximately(expected.Value, 1e-6f);
            }
            finally
            {
                Directory.Delete(directory, true);
            }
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
    }
}