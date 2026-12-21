using System;
using System.Collections.Generic;
using System.Data;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Windows.Forms;
using Volcano.Engine;
using Volcano.Game;
using Volcano.Interface;
using Volcano.Neural;
using Volcano.Search;
using static System.Environment;

namespace Volcano
{
    public partial class GameForm : Form
    {
        private GameGraphics graphics;
        private VolcanoGame game;
        private EngineHelper engines;
        private GameGraphicsSettings settings;

        private List<int> transcript;
        private int transcriptMove;

        private EngineOutputForm outputForm;

        private string openingBook = "Books\\openings-v1-60s.dat";

        private string gameFolder = $"{Environment.GetFolderPath(SpecialFolder.MyDocuments)}\\My Games\\Volcanoes\\";

        public GameForm(string[] args = null)
        {
            InitializeComponent();

            if (args != null && args.Any(a => a.Equals("train", StringComparison.OrdinalIgnoreCase)))
            {
                Shown += (s, e) => StartTraining();
            }

            if (!Directory.Exists(gameFolder))
            {
                Directory.CreateDirectory(gameFolder);
            }

            settings = GameGraphicsSettings.LoadOrDefault(gameFolder + "graphics.json");
            chkShowTileLocations.Checked = settings.ShowTileNames;
            graphics = new GameGraphics(gamePanel, settings);
            game = new VolcanoGame();
            game.OnMoveMade += Game_OnMoveMade;

            gameTimer.Start();

            engines = new EngineHelper();
            engines.Add<BarricadeEngine>("Barricade");
            engines.Add<RandomEngine>("Random");
            engines.Add<BeeLineTwoEngine>("Beeline v2");
            engines.Add<DeepBeelineEngine>("Deep Beeline");
            engines.Add<MonteCarloBarricadeEngine>("Monte Carlo Barricade");
            engines.Add<MonteCarloBeelineRandParallelEngine>("Parallel MCTS Beeline");
            engines.Add<MonteCarloTreeSearchParallelEngine>("Parallel MCTS");
            engines.Add<MonteCarloBeelineThreeEngine>("Monte Carlo Beeline 3");
            engines.Add<MonteCarloBeelineFourEngine>("Monte Carlo Beeline 4");
            engines.Add<MonteCarloTreeSearchEngine>("Monte Carlo Tree Search");
            engines.Add<MonteCarloCanonicalEngine>("Monte Carlo Canonical");
            //engines.Add<MonteCarloTreeSearchFixedEngine>("MCTS Alt");
            //engines.Add<MiniMaxAlphaBetaEngine>("MiniMax Alpha-Beta");

            //engines.Add<BeamSearchEngine>("Beam Search");
            //engines.Add<MiniMaxPlusEngine>("MiniMax Plus");

            engines.Add("MCTS Book v1", () => new MonteCarloTreeSearchEngine(true, false, false, false, openingBook));
            engines.Add("MCTS Book v2", () => new MonteCarloTreeSearchEngine(true, false, false, false, "Books\\openings-v2-100000i.dat"));
            engines.Add("MCTS Victory Hash", () => new MonteCarloTreeSearchEngine(true, true, false, false, ""));
            engines.Add("MCTS Fast Win Check", () => new MonteCarloTreeSearchEngine(true, false, true, false, ""));
            engines.Add("MCTS Trio", () => new MonteCarloTreeSearchEngine(true, true, true, false, openingBook));
            engines.Add("MCTS Last Player Fix", () => new MonteCarloTreeSearchEngine(true, false, false, true, ""));
            engines.Add("MCTS Count Draws", () => new MonteCarloTreeSearchEngine() { _countDraws = true });
            engines.Add("MCTS v2", () => new MonteCarloTreeSearchEngine(MCTSVersion.V2));
            engines.Add("MCTS v2 Book", () => new MonteCarloTreeSearchEngine(MCTSVersion.V2, "Books\\openings-v3-ex-100000i.dat"));
            engines.Add("MCTS v2 Book G-20", () => new MonteCarloTreeSearchEngine(MCTSVersion.V2, "Books\\openings-v4-gcnii-20k.dat"));
            engines.Add("MCTS Persist", () => new MonteCarloTreeSearchEngine(MCTSVersion.V2) { _persistable = true });

            //engines.Add("MCTS v2 Rollout 0.5-1", () => new MonteCarloTreeSearchEngine(MCTSVersion.V2) { _rolloutStrategy = new BeelineRolloutStrategy(0.5, 1) });
            //engines.Add("MCTS v2 Rollout 0.5-2", () => new MonteCarloTreeSearchEngine(MCTSVersion.V2) { _rolloutStrategy = new BeelineRolloutStrategy(0.5, 2) });
            engines.Add("MCTS v2 Beeline Rollout", () => new MonteCarloTreeSearchEngine(MCTSVersion.V2) { _rolloutStrategy = new BeelineRolloutStrategy() });
            engines.Add("MCTS v2 Empty Rollout", () => new MonteCarloTreeSearchEngine(MCTSVersion.V2) { _rolloutStrategy = new EmptyNeighborRolloutStrategy() });
            engines.Add("MCTS v2 Three Rollout", () => new MonteCarloTreeSearchEngine(MCTSVersion.V2) { _rolloutStrategy = new ThreeAwayRolloutStrategy() });
            engines.Add("MCTS v2 Point Rollout", () => new MonteCarloTreeSearchEngine(MCTSVersion.V2) { _rolloutStrategy = new PointNeighborRolloutStrategy() });
            //engines.Add("MCTS v2 Canonical Filter", () => new MonteCarloTreeSearchEngine(MCTSVersion.V2) { _moveFilter = new CanonicalMoveFilter() });
            engines.Add("MCTS v2 Nearby Filter", () => new MonteCarloTreeSearchEngine(MCTSVersion.V2) { _moveFilter = new NearbyMoveFilter(), _rolloutStrategy = new NearbyRolloutStrategy() });
            //engines.Add("MCTS v2 Rollout 0.5-4", () => new MonteCarloTreeSearchEngine(MCTSVersion.V2) { _rolloutStrategy = new BeelineRolloutStrategy(0.5, 4) });
            //engines.Add("MCTS v2 Rollout 0.5-5", () => new MonteCarloTreeSearchEngine(MCTSVersion.V2) { _rolloutStrategy = new BeelineRolloutStrategy(0.5, 5) });
            //engines.Add("MCTS v2 Rollout 0.8-1", () => new MonteCarloTreeSearchEngine(MCTSVersion.V2) { _rolloutStrategy = new BeelineRolloutStrategy(0.8, 1) });
            //engines.Add("MCTS v2 Rollout 0.8-2", () => new MonteCarloTreeSearchEngine(MCTSVersion.V2) { _rolloutStrategy = new BeelineRolloutStrategy(0.8, 2) });
            //engines.Add("MCTS v2 Rollout 0.8-3", () => new MonteCarloTreeSearchEngine(MCTSVersion.V2) { _rolloutStrategy = new BeelineRolloutStrategy(0.8, 3) });
            //engines.Add("MCTS v2 Rollout 0.8-4", () => new MonteCarloTreeSearchEngine(MCTSVersion.V2) { _rolloutStrategy = new BeelineRolloutStrategy(0.8, 4) });
            //engines.Add("MCTS v2 Rollout 0.8-5", () => new MonteCarloTreeSearchEngine(MCTSVersion.V2) { _rolloutStrategy = new BeelineRolloutStrategy(0.8, 5) });
            //engines.Add("MCTS v2 Rollout 0.5-10", () => new MonteCarloTreeSearchEngine(MCTSVersion.V2) { _rolloutStrategy = new BeelineRolloutStrategy(0.5, 10) });
            //engines.Add("MCTS v2 Rollout 0.25-5", () => new MonteCarloTreeSearchEngine(MCTSVersion.V2) { _rolloutStrategy = new BeelineRolloutStrategy(0.25, 5) });
            //engines.Add("MCTS v2 Rollout 0.75-5", () => new MonteCarloTreeSearchEngine(MCTSVersion.V2) { _rolloutStrategy = new BeelineRolloutStrategy(0.75, 5) });
            //engines.Add("MCTS v2 Rollout 1.0-5", () => new MonteCarloTreeSearchEngine(MCTSVersion.V2) { _rolloutStrategy = new BeelineRolloutStrategy(1.0, 5) });
            //engines.Add("MCTS v2 Rollout 1.0-10", () => new MonteCarloTreeSearchEngine(MCTSVersion.V2) { _rolloutStrategy = new BeelineRolloutStrategy(1.0, 10) });

            engines.Add("MCTS v2 Flood Win", () => new MonteCarloTreeSearchEngine(MCTSVersion.V2) { _floodWinSearch = true });

            engines.Add("MCTS v2 UCB 0.5", () => new MonteCarloTreeSearchEngine(MCTSVersion.V2) { _ucbFactor = 0.5 });

            engines.Add("MCTS v2 PUCT", () => new MonteCarloTreeSearchEngine(MCTSVersion.V2) { _puct = true, _ucbFactor = 0.6, _temperature = 0.75 });

            engines.Add("MCTS v2 Solver", () => new MonteCarloTreeSearchEngine(MCTSVersion.V2) { _allowForcedWins = false, _solver = true });

            engines.Add("MCTS v2 Solver UCB 0.5", () => new MonteCarloTreeSearchEngine(MCTSVersion.V2) { _allowForcedWins = false, _solver = true, _ucbFactor = 0.5 });

            engines.Add("MCTS v2 Store", () => new MonteCarloTreeSearchEngine(MCTSVersion.V2) { _store = true });

            engines.Add("MCTS v2 RAVE", () => new MonteCarloTreeSearchEngine(MCTSVersion.V2) { _rave = true, _raveEquiv = 1000 });
            //engines.Add("MCTS v2 RAVE 100", () => new MonteCarloTreeSearchEngine(MCTSVersion.V2) { _rave = true, _raveEquiv = 100 });
            //engines.Add("MCTS v2 RAVE 500", () => new MonteCarloTreeSearchEngine(MCTSVersion.V2) { _rave = true, _raveEquiv = 500 });
            //engines.Add("MCTS v2 RAVE 1000", () => new MonteCarloTreeSearchEngine(MCTSVersion.V2) { _rave = true, _raveEquiv = 1000 });
            //engines.Add("MCTS v2 RAVE 3000", () => new MonteCarloTreeSearchEngine(MCTSVersion.V2) { _rave = true, _raveEquiv = 3000 });

            //engines.Add("MCTS UCB 0.75", () => new MonteCarloTreeSearchEngine(MCTSVersion.V2) { _ucbFactor = 0.75 });
            //engines.Add("MCTS UCB 1", () => new MonteCarloTreeSearchEngine(MCTSVersion.V2) { _ucbFactor = 1 });
            //engines.Add("MCTS UCB 1.25", () => new MonteCarloTreeSearchEngine(MCTSVersion.V2) { _ucbFactor = 1.25 });
            //engines.Add("MCTS UCB 1.5", () => new MonteCarloTreeSearchEngine(MCTSVersion.V2) { _ucbFactor = 1.5 });
            //engines.Add("MCTS UCB 1.75", () => new MonteCarloTreeSearchEngine(MCTSVersion.V2) { _ucbFactor = 1.75 });
            //engines.Add("MCTS UCB 2", () => new MonteCarloTreeSearchEngine(MCTSVersion.V2) { _ucbFactor = 2 });
            //engines.Add("MCTS UCB 2.5", () => new MonteCarloTreeSearchEngine(MCTSVersion.V2) { _ucbFactor = 2.5 });
            //engines.Add("MCTS UCB 3", () => new MonteCarloTreeSearchEngine(MCTSVersion.V2) { _ucbFactor = 3 });

            //engines.Add("MCTS PUCT 0.1", () => new MonteCarloTreeSearchEngine(MCTSVersion.V3) { _temperature = 0.1 });
            //engines.Add("MCTS PUCT 0.2", () => new MonteCarloTreeSearchEngine(MCTSVersion.V3) { _temperature = 0.2 });
            //engines.Add("MCTS PUCT 0.3", () => new MonteCarloTreeSearchEngine(MCTSVersion.V3) { _temperature = 0.3 });
            //engines.Add("MCTS PUCT 0.4", () => new MonteCarloTreeSearchEngine(MCTSVersion.V3) { _temperature = 0.4 });
            //engines.Add("MCTS PUCT 0.5", () => new MonteCarloTreeSearchEngine(MCTSVersion.V3) { _temperature = 0.5 });
            //engines.Add("MCTS PUCT 0.6", () => new MonteCarloTreeSearchEngine(MCTSVersion.V3) { _temperature = 0.6 });
            //engines.Add("MCTS PUCT 0.7", () => new MonteCarloTreeSearchEngine(MCTSVersion.V3) { _temperature = 0.7 });
            //engines.Add("MCTS PUCT 0.8", () => new MonteCarloTreeSearchEngine(MCTSVersion.V3) { _temperature = 0.8 });
            //engines.Add("MCTS PUCT 0.9", () => new MonteCarloTreeSearchEngine(MCTSVersion.V3) { _temperature = 0.9 });
            //engines.Add("MCTS PUCT 1.0", () => new MonteCarloTreeSearchEngine(MCTSVersion.V3) { _temperature = 1.0 });
            //engines.Add("MCTS PUCT 0.55 1.5", () => new MonteCarloTreeSearchEngine(MCTSVersion.V3) { _temperature = 0.55, _ucbFactor = 1.5 });

            engines.Add("VolcanoZero DCNN v4", () => new AlphaZeroEngine(VolcanoZeroVersion.V4));
            engines.Add("VolcanoZero DCNN v4 Policy", () => new AlphaZeroEngine(VolcanoZeroVersion.V4) { _policyOnly = true });

            engines.Add("VolcanoZero DCNN v5", () => new AlphaZeroEngine(VolcanoZeroVersion.V5));
            engines.Add("VolcanoZero DCNN v5 Policy", () => new AlphaZeroEngine(VolcanoZeroVersion.V5) { _policyOnly = true });

            engines.Add("VolcanoZero DCNN v6", () => new AlphaZeroEngine(VolcanoZeroVersion.V6));
            engines.Add("VolcanoZero DCNN v6 Policy", () => new AlphaZeroEngine(VolcanoZeroVersion.V6) { _policyOnly = true });

            engines.Add("VolcanoZero GCNII v1", () => new AlphaZeroGraphEngine(VolcanoGraphZeroVersion.V1));
            engines.Add("VolcanoZero GCNII v1 Policy", () => new AlphaZeroGraphEngine(VolcanoGraphZeroVersion.V1) { _policyOnly = true });

            engines.Add("VolcanoZero GCNII v2", () => new AlphaZeroGraphEngine(VolcanoGraphZeroVersion.V2));
            engines.Add("VolcanoZero GCNII v2 Book", () => new AlphaZeroGraphEngine(VolcanoGraphZeroVersion.V2, "Books\\openings-v4-gcnii-20k.dat"));
            engines.Add("VolcanoZero GCNII v2 Policy", () => new AlphaZeroGraphEngine(VolcanoGraphZeroVersion.V2) { _policyOnly = true });

            if (File.Exists("C:\\Users\\Scott\\Documents\\GitHub\\volcanoes\\Volcanoes\\bin\\Release\\net10.0-windows\\models\\graph\\training-model.dat"))
            {
                engines.Add("VolcanoZero GCNII TRAINING", () => new AlphaZeroGraphEngine(VolcanoGraphZeroConfig.FromFile("C:\\Users\\Scott\\Documents\\GitHub\\volcanoes\\Volcanoes\\bin\\Release\\net10.0-windows\\models\\graph\\training-model.dat", 12, 128, new PathGraphEncoder())));
            }
            if (File.Exists("C:\\Users\\Scott\\Documents\\GitHub\\volcanoes\\Volcanoes\\bin\\Release\\net10.0-windows\\models\\training-model.dat"))
            {
                engines.Add("VolcanoZero TRAINING", () => new AlphaZeroEngine(VolcanoZeroConfig.FromFile("C:\\Users\\Scott\\Documents\\GitHub\\volcanoes\\Volcanoes\\bin\\Release\\net10.0-windows\\models\\training-model.dat", 5, 64, new SimpleEncoder())));
            }
            if (File.Exists("C:\\Users\\Scott\\Documents\\GitHub\\volcanoes\\Volcanoes\\bin\\Debug\\net10.0-windows\\new-book.dat"))
            {
                engines.Add("MCTS v2 Book TRAINING", () => new MonteCarloTreeSearchEngine(MCTSVersion.V2, "C:\\Users\\Scott\\Documents\\GitHub\\volcanoes\\Volcanoes\\bin\\Debug\\net10.0-windows\\new-book.dat"));
            }

            //engines.Add<DeepQNetworkEngine>("Deep Q-Network");

            //engines.Add<MonteCarloPlayoutEngine>("MCTS Playout");
            //engines.Add<MonteCarloBeelineParallelEngine>("Parallel MCTS Beeline Full");
            //engines.Add<MonteCarloBeelineParallelDeepEngine>("Parallel MCTS Beeline Sim");

            //engines.Add("MCTS 0.5 UCB", () => new MonteCarloTreeSearchEngine(0.1));
            //engines.Add("MCTS 1.0 UCB", () => new MonteCarloTreeSearchEngine(1.0));
            //engines.Add("MCTS 1.5 UCB", () => new MonteCarloTreeSearchEngine(1.5));
            //engines.Add("MCTS 2.0 UCB", () => new MonteCarloTreeSearchEngine(2.0));

            cbPlayerOne.Items.Add("Human");
            cbPlayerTwo.Items.Add("Human");
            cbPlayerOne.SelectedIndex = 0;
            cbPlayerTwo.SelectedIndex = 0;
            foreach (string engine in engines.EngineNames)
            {
                cbPlayerOne.Items.Add(engine);
                cbPlayerTwo.Items.Add(engine);
            }

            cbSeconds.SelectedIndex = 1;

            ConfigureComputer();

            menuStrip1.Renderer = new MenuProfessionalRenderer(new MenuColorTable());
            toolStrip1.Renderer = new MenuProfessionalRenderer(new MenuColorTable());
            toolStripContainer1.ContentPanel.RenderMode = ToolStripRenderMode.System;

            if (!string.IsNullOrEmpty(VolcanoGame.Settings.CustomSettingsFile))
            {
                lblStatusBar.Text = VolcanoGame.Settings.CustomSettingsFile + " loaded " + VolcanoGame.Settings.CustomSettingsTitle;
            }

            FileSystemWatcher graphicsSettingsFsw = new FileSystemWatcher(".", gameFolder + "graphics.json");
            graphicsSettingsFsw.EnableRaisingEvents = true;
            graphicsSettingsFsw.Changed += GraphicsSettingsFsw_Changed;

            //new Canonical(new Board().Tiles).Generate(graphics);
            //SymmetryGenerator.Generate();
            //CanonicalCounter.Run();
            //BufferExporter.Export();
        }

        private void Game_OnMoveMade(bool growthHappened)
        {
            // If we were not in analysis mode previous to the last move, bump us up to the latest move
            if (transcriptMove == game.MoveHistory.Count - (growthHappened ? 2 : 1))
            {
                // If the last move was a growth move, then show it for a short period of time
                if (growthHappened)
                {
                    transcriptMove = game.MoveHistory.Count - 1;
                    growthMoveTimer.Start();
                }
                else
                {
                    transcriptMove = game.MoveHistory.Count;
                }
            }

            lblTranscriptMove.Text = transcriptMove + "/" + game.MoveHistory.Count;
        }

        private void growthMoveTimer_Tick(object sender, EventArgs e)
        {
            growthMoveTimer.Stop();
            transcriptMove = game.MoveHistory.Count;
            lblTranscriptMove.Text = transcriptMove + "/" + game.MoveHistory.Count;
        }

        private void gameTimer_Tick(object sender, EventArgs e)
        {
            Point mouse = gamePanel.PointToClient(Cursor.Position);
            graphics.Draw(game, mouse, transcriptMove, chkHighlightLastMove.Checked, displayHeatmap.Checked);
        }

        private void gamePanel_Click(object sender, EventArgs e)
        {
            Point mouse = gamePanel.PointToClient(Cursor.Position);
            if (whiteboardModeToolStripMenuItem.Checked)
            {
                try
                {
                    int tileIndex = graphics.GetBoardIndex(mouse);
                    if (game.CurrentState.Tiles[tileIndex] == 0)
                    {
                        game.CurrentState.Tiles[tileIndex] = 1;
                    }
                    else if (game.CurrentState.Tiles[tileIndex] > 0)
                    {
                        game.CurrentState.Tiles[tileIndex] = -1;
                    }
                    else
                    {
                        game.CurrentState.Tiles[tileIndex] = 0;
                    }
                }
                catch { }
            }
            else
            {
                bool reviewMode = game.MoveHistory.Count > 0 && transcriptMove != game.MoveHistory.Count;
                if (game.CurrentState.State == GameState.InProgress && !game.Thinking && !reviewMode)
                {
                    int tileIndex = graphics.GetBoardIndex(mouse);
                    game.MakeMove(tileIndex);
                }
            }
            graphics.Click(mouse);
        }

        private void btnNewGame_Click(object sender, EventArgs e)
        {
            StartNewGame();
        }

        private void StartNewGame()
        {
            game.StartNewGame();
            game.SecondsPerEngineMove = int.Parse(cbSeconds.Text);
            ConfigureComputer();

            transcriptMove = 0;
            transcript = new List<int>();
            lblTranscriptMove.Text = "0/0";
        }

        private void ddlPlayerOne_SelectedIndexChanged(object sender, EventArgs e)
        {
            ConfigureComputer();
        }

        private void ddlPlayerTwo_SelectedIndexChanged(object sender, EventArgs e)
        {
            ConfigureComputer();
        }

        private void ConfigureComputer()
        {
            game.RegisterEngine(Player.One, engines.GetEngine(cbPlayerOne.Text));
            game.RegisterEngine(Player.Two, engines.GetEngine(cbPlayerTwo.Text));

            game.ComputerPlay();
        }

        private void Tourney_OnTournamentStatus(TournamentStatus status)
        {
            lblStatusBar.Text = status.CompletedGames + "/" + status.TotalGames + " games completed" + (status.Timeouts > 0 ? $" ({status.Timeouts} timeouts)" : "");
            progStatus.Value = (int)status.PercentageComplete;
        }

        private void Tourney_OnTournamentCompleted()
        {
            progStatus.Visible = false;
            newTournamentToolStripMenuItem.Enabled = true;
            selfPlayToolStripMenuItem.Enabled = true;
            lblStatusBar.Text += " (finished)";
        }

        private void aboutToolStripMenuItem_Click(object sender, EventArgs e)
        {
            MessageBox.Show("Designed by Simon Dorfman\r\nDeveloped by Scott Clayton\r\nhttps://github.com/skotz/volcanoes", "Volcanoes", MessageBoxButtons.OK, MessageBoxIcon.Information);
        }

        private void selfPlayToolStripMenuItem_Click_1(object sender, EventArgs e)
        {
            var selfPlayForm = new SelfPlayForm(engines.EngineNames);
            var dr = selfPlayForm.ShowDialog();
            if (dr == DialogResult.OK)
            {
                progStatus.Value = 0;
                progStatus.Visible = true;
                newTournamentToolStripMenuItem.Enabled = false;
                selfPlayToolStripMenuItem.Enabled = false;

                string date = DateTime.Now.ToString("yyyyMMddhhmmss");

                int games = selfPlayForm.GamesToPlay;
                if (selfPlayForm.Engines.Count == 2)
                {
                    games /= 2;
                }

                Tournament tourney = new Tournament(games, selfPlayForm.SecondsPerMove, gameFolder + "selfplay-table-" + date + ".csv", gameFolder + "selfplay-data-" + date + ".csv", engines, selfPlayForm.Engines, selfPlayForm.Engines.Count == 1, TournamentType.RoundRobin, true);
                tourney.OnTournamentCompleted += Tourney_OnTournamentCompleted;
                tourney.OnTournamentStatus += Tourney_OnTournamentStatus;
                tourney.Start();
            }
        }

        private void newTournamentToolStripMenuItem_Click(object sender, EventArgs e)
        {
            var form = new TournamentForm(engines);
            var dr = form.ShowDialog();
            if (dr == DialogResult.OK)
            {
                progStatus.Value = 0;
                progStatus.Visible = true;
                newTournamentToolStripMenuItem.Enabled = false;
                selfPlayToolStripMenuItem.Enabled = false;

                string date = DateTime.Now.ToString("yyyyMMddhhmmss");

                Tournament tourney = new Tournament(form.Rounds, form.SecondsPerMove, gameFolder + "tourney-table-" + date + ".csv", gameFolder + "tourney-data-" + date + ".csv", engines, form.Engines, form.SelfPlay || form.Engines.Count == 1, form.TournamentType, form.Parallel, form.ForceSimulations);
                tourney.OnTournamentCompleted += Tourney_OnTournamentCompleted;
                tourney.OnTournamentStatus += Tourney_OnTournamentStatus;
                tourney.Start();
            }
        }

        private void saveGameToolStripMenuItem_Click(object sender, EventArgs e)
        {
            if (saveFileDialog1.ShowDialog() == DialogResult.OK)
            {
                File.WriteAllText(saveFileDialog1.FileName, game.GetTranscript(true));
            }
        }

        private void loadTranscriptToolStripMenuItem_Click(object sender, EventArgs e)
        {
            if (openFileDialog1.ShowDialog() == DialogResult.OK)
            {
                if (game.LoadTranscript(File.ReadAllText(openFileDialog1.FileName)))
                {
                    transcriptMove = game.MoveHistory.Count;
                    lblTranscriptMove.Text = transcriptMove + "/" + game.MoveHistory.Count;
                }
                else
                {
                    MessageBox.Show("Failed to load transcript!", "Volcanoes", MessageBoxButtons.OK, MessageBoxIcon.Error);
                }
            }
        }

        private void btnNavBack_Click(object sender, EventArgs e)
        {
            NavBack();
        }

        private void NavBack()
        {
            transcriptMove = Math.Max(Math.Min(transcriptMove - 1, game.MoveHistory.Count), 0);
            lblTranscriptMove.Text = transcriptMove + "/" + game.MoveHistory.Count;
        }

        private void btnNavNext_Click(object sender, EventArgs e)
        {
            NavNext();
        }

        private void NavNext()
        {
            transcriptMove = Math.Max(Math.Min(transcriptMove + 1, game.MoveHistory.Count), 0);
            lblTranscriptMove.Text = transcriptMove + "/" + game.MoveHistory.Count;
        }

        private void btnNavStart_Click(object sender, EventArgs e)
        {
            NavFirst();
        }

        private void NavFirst()
        {
            transcriptMove = 0;
            lblTranscriptMove.Text = transcriptMove + "/" + game.MoveHistory.Count;
        }

        private void btnNavEnd_Click(object sender, EventArgs e)
        {
            NavLast();
        }

        private void NavLast()
        {
            transcriptMove = game.MoveHistory.Count;
            lblTranscriptMove.Text = transcriptMove + "/" + game.MoveHistory.Count;
        }

        private void fromStringToolStripMenuItem_Click(object sender, EventArgs e)
        {
            if (game.LoadTranscript(Clipboard.GetText()))
            {
                transcriptMove = game.MoveHistory.Count;
                lblTranscriptMove.Text = transcriptMove + "/" + game.MoveHistory.Count;
            }
            else
            {
                MessageBox.Show("Failed to load transcript!", "Volcanoes", MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
        }

        private void exportRulesToolStripMenuItem_Click(object sender, EventArgs e)
        {
            VolcanoGame.Settings.Save(gameFolder + "volcano.json");
            MessageBox.Show("Rules exported as volcano.json!\r\nEdit the settings and reload to play with custom rules.", "Volcanoes", MessageBoxButtons.OK, MessageBoxIcon.Information);
        }

        private void importRulesToolStripMenuItem_Click(object sender, EventArgs e)
        {
            if (File.Exists(gameFolder + "volcano.json"))
            {
                File.Move(gameFolder + "volcano.json", gameFolder + "volcano.json." + DateTime.Now.ToString("yyyyMMddhhmmss") + ".bak");
                MessageBox.Show("Rules will be reset to their defaults when you restart.", "Volcanoes", MessageBoxButtons.OK, MessageBoxIcon.Information);
            }
        }

        private void exportThemeToolStripMenuItem_Click(object sender, EventArgs e)
        {
            graphics.GraphicsSettings.Save(gameFolder + "graphics.json");
            MessageBox.Show("Graphics exported as graphics.json!\r\nEdit the settings and reload to see your changes.", "Volcanoes", MessageBoxButtons.OK, MessageBoxIcon.Information);
        }

        private void resetThemeToolStripMenuItem_Click(object sender, EventArgs e)
        {
            if (File.Exists(gameFolder + "graphics.json"))
            {
                File.Move(gameFolder + "graphics.json", gameFolder + "graphics.json." + DateTime.Now.ToString("yyyyMMddhhmmss") + ".bak");
                settings = GameGraphicsSettings.Default;
                graphics.GraphicsSettings = settings;
            }
        }

        private void GraphicsSettingsFsw_Changed(object sender, FileSystemEventArgs e)
        {
            if (File.Exists(gameFolder + "graphics.json"))
            {
                settings = GameGraphicsSettings.LoadOrDefault(gameFolder + "graphics.json");
                graphics.GraphicsSettings = settings;
            }
        }

        private void GameForm_KeyDown(object sender, KeyEventArgs e)
        {
            if (e.Modifiers == Keys.Control && e.KeyCode == Keys.D)
            {
                dEBUGToolStripMenuItem.Visible = true;
            }
            //if (e.KeyCode == Keys.R)
            //{
            //    graphics.RotateBoard();
            //}
            if (e.KeyCode == Keys.Home)
            {
                NavFirst();
            }
            if (e.KeyCode == Keys.End)
            {
                NavLast();
            }
        }

        private void stressTestPathSearchToolStripMenuItem_Click(object sender, EventArgs e)
        {
            var runs = 10000000;
            var timer = Stopwatch.StartNew();
            var pathFinder = new PathFinder();
            var board = new Board();
            var random = new Random();

            for (int i = 0; i < runs; i++)
            {
                int index = random.Next(80);
                pathFinder.FindPath(board, index, Constants.Antipodes[index]);
            }

            decimal knps = (runs / 1000m) / (timer.ElapsedMilliseconds / 1000m);
            string result = runs.ToString("N0") + " searches / " + timer.ElapsedMilliseconds + " milliseconds = " + knps.ToString("N0") + " knps";

            using (StreamWriter w = new StreamWriter("debug-search.txt", true))
            {
                w.WriteLine(result);
            }

            MessageBox.Show(result);
        }

        private void stressTestEngineSearchToolStripMenuItem_Click(object sender, EventArgs e)
        {
            var runs = 10;
            var evals = 0L;
            var sims = 0L;
            var timer = Stopwatch.StartNew();
            var game = new VolcanoGame();
            game.LoadTranscript("5A 13A G 8B 16A G 2B 15A G 17B 20C G 10B 16D G 18A 7A G 16A 17A G 4B 12C G 11C 10C G 9B 11D G 9A 12B G 13B");
            var engine = new MonteCarloTreeSearchEngine();

            for (int i = 0; i < runs; i++)
            {
                var best = engine.GetBestMove(game.CurrentState, 1, new EngineCancellationToken(() => false));
                evals += best.Evaluations;
                sims += best.Simulations;
            }

            decimal nps = evals / (timer.ElapsedMilliseconds / 1000m);
            decimal sps = sims / (timer.ElapsedMilliseconds / 1000m);
            string result = evals.ToString("N0") + " positions / " + sims.ToString("N0") + " simulations / " + timer.ElapsedMilliseconds + " milliseconds = " + nps.ToString("N0") + " nps / " + sps.ToString("N0") + " sps";

            using (StreamWriter w = new StreamWriter("debug-engine.txt", true))
            {
                w.WriteLine(result);
            }

            MessageBox.Show(result);
        }

        private void outputWindowToolStripMenuItem_Click(object sender, EventArgs e)
        {
            if (outputForm != null)
            {
                outputForm.Close();
            }

            outputForm = new EngineOutputForm(game);
            outputForm.Show();
        }

        private void GameForm_FormClosing(object sender, FormClosingEventArgs e)
        {
            if (!newTournamentToolStripMenuItem.Enabled)
            {
                // I keep closing the game when a tournament is playing...
                if (MessageBox.Show("Are you sure you want to end the tournament and exit?", "Volcanoes", MessageBoxButtons.YesNo, MessageBoxIcon.Question) == DialogResult.No)
                {
                    e.Cancel = true;
                }
            }
        }

        protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
        {
            if (keyData == Keys.Left)
            {
                NavBack();
            }
            if (keyData == Keys.Right)
            {
                NavNext();
            }
            return base.ProcessCmdKey(ref msg, keyData);
        }

        private void chkShowTileLocations_Click(object sender, EventArgs e)
        {
            settings.ShowTileNames = chkShowTileLocations.Checked;
        }

        private void generateOpeningBooksToolStripMenuItem_Click(object sender, EventArgs e)
        {
            DisableGraphics();

            var bookForm = new BookForm("new-book.dat");
            bookForm.ShowAsync();
        }

        private void loadCGStringFromClipboardToolStripMenuItem_Click(object sender, EventArgs e)
        {
            try
            {
                var position = Clipboard.GetText().Split(' ').Select(x => int.Parse(x)).ToList();

                var newTileNames = Constants.TileNames.OrderBy(x => x).ToList();
                newTileNames.RemoveAt(0);

                game.CurrentState = new Board();
                game.CurrentState.Turn = 4;

                for (int i = 0; i < 80; i++)
                {
                    var index = newTileNames.IndexOf(Constants.TileNames[i]);
                    game.CurrentState.Tiles[i] = position[index];
                }
            }
            catch (Exception)
            {
                MessageBox.Show("Failed to load game from CG string!");
            }
        }

        private void trainQLearningToolStripMenuItem_Click(object sender, EventArgs e)
        {
            StartTraining();
        }

        private void StartTraining()
        {
            DisableGraphics();

            var trainingForm = new TrainingForm();
            trainingForm.ShowAsync();
        }

        private void DisableGraphics()
        {
            gameTimer.Stop();
            using (var g3 = gamePanel.CreateGraphics())
            {
                g3.Clear(Color.Black);
            }
        }

        private void canonicalizeBoardToolStripMenuItem_Click(object sender, EventArgs e)
        {
            var canonical = new Canonical();
            //var state = new GameRule().ChangePerspective(game.CurrentState, Player.One);
            canonical.SetIndex(game.CurrentState);
            game.CurrentState = canonical.Canonicalize(game.CurrentState);

            //var test = SymmetryGenerator.GeneratePermutations();
            //if (o == null)
            //{
            //    o = (int[])game.CurrentState.Tiles.Clone();
            //}

            //for (var i = 0; i < 80; i++)
            //{
            //    game.CurrentState.Tiles[i] = o[test[x][i]];
            //}
            //x = (x + 1) % test.Count;

            //game.CurrentState = new GameRule().ChangePerspective(game.CurrentState, Player.One);

            //game.CurrentState.MakeMove(Constants.AllGrowMove, false, false);

            //game.CurrentState = JsonConvert.DeserializeObject<Board>("{\"Tiles\":[0,4,-4,4,-3,4,-4,-4,4,4,4,0,4,4,4,4,4,4,4,4,-4,-4,0,-4,-4,-4,-4,-4,-4,-4,-4,0,4,4,4,4,4,4,4,4,-4,-4,-4,-4,-4,-4,-4,-4,4,4,4,0,4,4,4,4,0,4,-4,4,-4,-4,-4,-4,-4,-4,-4,-4,-3,-4,-4,4,0,-4,4,4,0,-4,4,-4],\"Dormant\":[false,true,true,true,false,true,true,true,true,true,true,false,true,true,true,true,true,true,true,true,true,true,false,true,true,true,true,true,true,true,true,false,true,true,true,true,true,true,true,true,true,true,true,true,true,true,true,true,true,true,true,false,true,true,true,true,false,true,true,true,true,true,true,true,true,true,true,true,false,true,true,true,false,true,true,true,false,true,true,true],\"Player\":0,\"Turn\":299,\"Winner\":2,\"WinningPathPlayerOne\":[],\"WinningPathPlayerTwo\":[],\"LastMoveIncreasedTile\":true,\"Transcript\":null,\"allowHash\":false,\"fastWinSearch\":false,\"Flipped\":false,\"winHashes\":null,\"State\":0}");
        }

        private void benchmarkEncodersToolStripMenuItem_Click(object sender, EventArgs e)
        {
            var path = Path.Combine(Environment.CurrentDirectory, "encoder-speed.csv");
            Volcano.Neural.EncoderBenchmark.Run(path);
            MessageBox.Show($"Encoder benchmark complete: {path}", "Benchmark Encoders");
        }
    }
}