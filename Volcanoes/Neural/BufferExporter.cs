using Newtonsoft.Json;
using System;
using System.IO;
using System.Linq;
using Volcano.Engine;
using Volcano.Game;

namespace Volcano.Neural
{
    internal static class BufferExporter
    {
        public const string DefaultBufferPath = @"J:\AlphaZero\20261125-gcnii-12-128-path-100i\training-buffer.dat";

        public static void Export(string bufferPath = DefaultBufferPath)
        {
            var engine = new AlphaZeroGraphEngine(VolcanoGraphZeroVersion.V2);
            Export(bufferPath, AppContext.BaseDirectory, engine.Evaluate);
        }

        internal static void Export(string bufferPath, string outputDirectory, Func<Board, AlphaZeroEval> evaluate)
        {
            ArgumentException.ThrowIfNullOrWhiteSpace(bufferPath);
            ArgumentException.ThrowIfNullOrWhiteSpace(outputDirectory);
            ArgumentNullException.ThrowIfNull(evaluate);

            Directory.CreateDirectory(outputDirectory);
            string outputPath = Path.Combine(outputDirectory, "training-buffer-translated.json");
            string readmePath = Path.Combine(outputDirectory, "training-buffer.readme.md");
            string tempPath = Path.Combine(outputDirectory, $".training-buffer-translated-{Guid.NewGuid():N}.tmp");

            try
            {
                using (var input = File.OpenText(bufferPath))
                using (var reader = new JsonTextReader(input) { SupportMultipleContent = true })
                using (var output = File.CreateText(tempPath))
                using (var writer = new JsonTextWriter(output))
                {
                    var serializer = JsonSerializer.CreateDefault();
                    var game = new GameRule();
                    writer.WriteStartArray();

                    while (reader.Read())
                    {
                        if (reader.TokenType != JsonToken.StartObject)
                            throw new JsonSerializationException("Expected a training iteration object.");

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

                                var neutral = game.ChangePerspective(state, Player.One);
                                var result = evaluate(neutral);
                                if (result?.Policy == null || result.Policy.Length != GameRule.Cells ||
                                    result.Policy.Any(value => !float.IsFinite(value)) || !float.IsFinite(result.Value))
                                    throw new InvalidDataException("The network returned an invalid policy or value.");

                                PolicyMath.MaskAndNormalize(result.Policy, game.GetValidMoves(neutral));
                                bool nextMoveIsAllGrow = neutral.GetMoveTypeForTurn(neutral.Turn + 1) == MoveType.AllGrow;

                                writer.WriteStartObject();
                                writer.WritePropertyName("state");
                                serializer.Serialize(writer, neutral.Tiles);
                                writer.WritePropertyName("nextMoveIsAllGrow");
                                writer.WriteValue(nextMoveIsAllGrow);
                                writer.WritePropertyName("policy");
                                serializer.Serialize(writer, result.Policy);
                                writer.WritePropertyName("value");
                                writer.WriteValue(result.Value);
                                writer.WriteEndObject();
                            }
                            if (!completedStates)
                                throw new JsonSerializationException("Unexpected end of States array.");
                        }
                        if (!completedIteration || !foundStates)
                            throw new JsonSerializationException("Incomplete training iteration or missing States array.");
                    }
                    writer.WriteEndArray();
                }

                File.WriteAllText(readmePath, CreateReadme());
                File.Move(tempPath, outputPath, true);
            }
            finally
            {
                if (File.Exists(tempPath))
                    File.Delete(tempPath);
            }
        }

        private static string CreateReadme()
        {
            return "# Translated training buffer\n\n" +
                "`training-buffer-translated.json` is a JSON array, in buffer iteration and state order. " +
                "Predictions use `Models/volcanozero-gcnii-v2-12r-128w-204800g.dat` and the current game settings. " +
                "Each object contains:\n\n" +
                "- `state`: 80 integers from -4 to 4, with positive values belonging to the player to move, " +
                "negative values to the opponent, and 0 representing an empty tile. The magnitude is the tile's level.\n" +
                "- `nextMoveIsAllGrow`: boolean indicating whether the turn immediately after this state's turn " +
                "is an all-grow turn, matching the V2 encoder's growth feature.\n" +
                "- `policy`: 80 softmax probabilities from the AlphaZeroGraphEngine V2 network's policy head, " +
                "with illegal tile moves set to zero and legal moves renormalized to sum to 1. If there are no " +
                "legal tile moves, all entries are zero; if the legal probabilities have zero total, they are " +
                "uniform over legal moves. These are network predictions, not the buffer's search targets.\n" +
                "- `value`: the V2 network's value-head prediction in [-1, 1], from the player-to-move perspective; " +
                "positive favors that player. This is not the buffer's game-outcome target.\n\n" +
                "The state and policy arrays share the following zero-based tile order. Index 80 (G, the all-grow move) " +
                "is not a tile or a policy output. The original board's turn, dormant flags, and other information " +
                "used by the network are not included in the exported state, so the state array alone may not reproduce the predictions.\n\n" +
                "| Index | Tile |\n| ---: | :--- |\n" +
                string.Join("\n", Enumerable.Range(0, GameRule.Cells).Select(i => $"| {i} | {Constants.TileNames[i]} |")) + "\n";
        }
    }
}