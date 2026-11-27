using System.Collections;
using System.Globalization;
using System.IO;
using Match3.Core;
using Match3.Game;
using Match3.View;
using TMPro;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

namespace Match3.UI
{
    /// <summary>
    /// TEST-COPY ONLY. Drives the game itself and writes what it sees to Player.log and
    /// to PNGs, so a smoke run needs no synthetic input and no screen takeover.
    /// Mode comes from persistentDataPath/probe-mode.txt:
    ///   menu                              - label + missions + menu/tasks screenshots
    ///   record LEVEL SEED SECONDS         - jump into a level, auto-play, dump frames
    ///   panels LEVEL                      - open every menu panel, then a level's HUD + pause
    ///   intro                             - Continue -> intro card -> Play -> HUD, then the
    ///                                       "5 moves left" banner and the fail card
    /// </summary>
    public sealed class SmokeProbe : MonoBehaviour
    {
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void Install()
        {
            Application.runInBackground = true; // keep ticking even if focus is elsewhere
            string modePath = Path.Combine(Application.persistentDataPath, "probe-mode.txt");
            string[] parts = File.Exists(modePath)
                ? File.ReadAllText(modePath).Trim().Split(' ')
                : new[] { "menu" };

            var go = new GameObject("SmokeProbe");
            DontDestroyOnLoad(go);
            var probe = go.AddComponent<SmokeProbe>();
            if (parts[0] == "adaptive")
                probe.StartCoroutine(probe.Adaptive());
            else if (parts[0] == "shop")
                probe.StartCoroutine(probe.Shop());
            else if (parts[0] == "intro")
                probe.StartCoroutine(probe.Intro());
            else if (parts[0] == "panels")
                probe.StartCoroutine(probe.Panels(int.Parse(parts[1])));
            else if (parts[0] == "record")
                probe.StartCoroutine(probe.Record(int.Parse(parts[1]), int.Parse(parts[2]),
                                                  float.Parse(parts[3], CultureInfo.InvariantCulture)));
            else
                probe.StartCoroutine(probe.Menu());
        }

        private static string Dir
        {
            get
            {
                string dir = Path.Combine(Application.persistentDataPath, "probe");
                Directory.CreateDirectory(dir);
                return dir;
            }
        }

        private IEnumerator Menu()
        {
            yield return new WaitForSecondsRealtime(3f);

            GameObject cta = GameObject.Find("ContinueButton");
            string label = cta != null ? cta.GetComponentInChildren<TMP_Text>().text : "<no ContinueButton>";
            PlayerProgress progress = ProgressService.Current;
            Debug.Log($"PROBE cta=\"{label}\" highestUnlocked={progress.HighestUnlocked} totalStars={progress.TotalStars}");

            MetaState meta = MetaService.Current;
            Debug.Log($"PROBE before-open missionDay={meta.MissionDay} frontier={meta.MissionFrontier}");
            ScreenCapture.CaptureScreenshot(Path.Combine(Dir, "menu.png"));
            yield return new WaitForSecondsRealtime(0.8f);

            GameObject tasks = GameObject.Find("TasksButton");
            if (tasks != null)
            {
                tasks.GetComponent<Button>().onClick.Invoke(); // the panel's own Refresh rolls the day
                yield return new WaitForSecondsRealtime(1.5f);
                Debug.Log($"PROBE after-open missionDay={meta.MissionDay} frontier={meta.MissionFrontier}");
                for (int slot = 0; slot < MissionCatalog.DailyCount; slot++)
                {
                    MissionDef def = MissionService.DefForSlot(slot);
                    Debug.Log($"PROBE mission[{slot}]={def.Type}({def.Param},{def.Target})");
                }
                ScreenCapture.CaptureScreenshot(Path.Combine(Dir, "tasks.png"), 2);
                yield return new WaitForSecondsRealtime(0.8f);
            }
            Debug.Log("PROBE done");
        }

        /// <summary>Every opener on the main menu, one screenshot each, then the in-game chrome.</summary>
        private IEnumerator Panels(int level)
        {
            yield return new WaitForSecondsRealtime(3f);
            ScreenCapture.CaptureScreenshot(Path.Combine(Dir, "panel_0_menu.png"), 2);
            yield return new WaitForSecondsRealtime(0.8f);

            string[] openers = { "DailyButton", "TasksButton", "TownButton", "AlbumButton",
                                 "ChestButton", "EventsButton", "SettingsButton" };
            for (int i = 0; i < openers.Length; i++)
            {
                GameObject opener = GameObject.Find(openers[i]);
                if (opener == null)
                {
                    Debug.Log($"PROBE panel {openers[i]}: not found");
                    continue;
                }
                opener.GetComponent<Button>().onClick.Invoke();
                yield return new WaitForSecondsRealtime(1.4f);
                ScreenCapture.CaptureScreenshot(Path.Combine(Dir, $"panel_{i + 1}_{openers[i]}.png"), 2);
                yield return new WaitForSecondsRealtime(0.6f);
                Debug.Log($"PROBE panel {openers[i]}: captured, closed={UiTween.CloseTopPanel()}");
                yield return new WaitForSecondsRealtime(0.8f);
            }

            var catalog = Resources.Load<LevelCatalog>("LevelCatalog");
            GameSession.Mode = GameMode.Moves;
            GameSession.SelectedLevel = catalog.Get(level);
            GameSession.SelectedLevelIndex = level;
            SceneManager.LoadScene("Game");
            GameManager game = null;
            while (game == null)
            {
                game = FindObjectOfType<GameManager>();
                yield return null;
            }
            while (game.CurrentPhase != GamePhase.Playing)
                yield return null;
            yield return new WaitForSecondsRealtime(2.5f); // past any tutorial veil fade-in
            ScreenCapture.CaptureScreenshot(Path.Combine(Dir, "panel_8_hud.png"), 2);
            yield return new WaitForSecondsRealtime(0.6f);
            UiTween.CloseTopPanel(); // a tutorial veil, if this level has one

            yield return new WaitForSecondsRealtime(0.8f);
            GameObject pause = GameObject.Find("SettingsButton");
            if (pause != null)
            {
                pause.GetComponent<Button>().onClick.Invoke();
                yield return new WaitForSecondsRealtime(1.4f);
                ScreenCapture.CaptureScreenshot(Path.Combine(Dir, "panel_9_pause.png"), 2);
                yield return new WaitForSecondsRealtime(0.6f);
            }
            Debug.Log("PROBE done");
        }

        /// <summary>
        /// The level-framing path end to end, through the real buttons: Continue opens
        /// the intro card, its PLAY starts the level. Then the move counter is forced
        /// (reflection, copy-only) to stage the two moments that otherwise need a long
        /// game: crossing five moves left, and running out.
        /// </summary>
        /// <summary>
        /// The coin economy end to end: a pre-level booster from stock, one BOUGHT on
        /// the card, both proven on the board after PLAY; an empty tray booster
        /// bought in play; and the win card's coin reward.
        /// </summary>
        private IEnumerator Shop()
        {
            yield return new WaitForSecondsRealtime(3f);
            MetaState meta = MetaService.Current;
            meta.Coins = 500;
            meta.PreExtraMoves = 1;
            meta.PreColorBombs = 0; // must be bought on the card
            meta.Hammers = 0;       // must be bought from the tray
            ScreenCapture.CaptureScreenshot(Path.Combine(Dir, "shop_0_menu.png"), 2);
            yield return new WaitForSecondsRealtime(0.6f);

            GameObject.Find("ContinueButton").GetComponent<Button>().onClick.Invoke();
            yield return new WaitForSecondsRealtime(1.4f);
            GameObject.Find("PreBoost0").GetComponent<Button>().onClick.Invoke(); // +3 moves, from stock
            GameObject.Find("PreBoost2").GetComponent<Button>().onClick.Invoke(); // colour bomb, bought
            yield return new WaitForSecondsRealtime(0.6f);
            Debug.Log($"PROBE card coins={meta.Coins} preBombs={meta.PreColorBombs} preMoves={meta.PreExtraMoves}");
            ScreenCapture.CaptureScreenshot(Path.Combine(Dir, "shop_1_card.png"), 2);
            yield return new WaitForSecondsRealtime(0.6f);

            var definition = GameSession.SelectedLevel;
            GameObject.Find("PlayButton").GetComponent<Button>().onClick.Invoke();
            GameManager game = null;
            while (game == null)
            {
                game = FindObjectOfType<GameManager>();
                yield return null;
            }
            while (game.CurrentPhase != GamePhase.Playing)
                yield return null;
            yield return new WaitForSecondsRealtime(2f);
            UiTween.CloseTopPanel();
            yield return new WaitForSecondsRealtime(0.6f);

            int bombs = 0;
            for (int x = 0; x < game.Board.Width; x++)
                for (int y = 0; y < game.Board.Height; y++)
                    if (game.Board[new GridPosition(x, y)] is { } tile && tile.Kind == TileKind.ColorBomb)
                        bombs++;
            int limit = GameSession.SelectedLevel != null ? GameSession.SelectedLevel.movesLimit : -1;
            Debug.Log($"PROBE board level={game.Level} moves={game.MovesLeft} limit={limit} colourBombs={bombs} " +
                      $"preBombs={meta.PreColorBombs} preMoves={meta.PreExtraMoves} coins={meta.Coins}");
            ScreenCapture.CaptureScreenshot(Path.Combine(Dir, "shop_2_board.png"), 2);
            yield return new WaitForSecondsRealtime(0.6f);

            GameObject.Find("SMASH").GetComponent<Button>().onClick.Invoke();
            yield return new WaitForSecondsRealtime(0.4f);
            Debug.Log($"PROBE tray armed={game.ArmedBooster} hammers={meta.Hammers} coins={meta.Coins}");
            ScreenCapture.CaptureScreenshot(Path.Combine(Dir, "shop_3_tray.png"), 2);
            yield return new WaitForSecondsRealtime(0.6f);
            game.ArmBooster(BoosterKind.Hammer); // disarm

            int before = meta.Coins;
            game.SetState(new LevelWonState(game));
            while (game.CurrentPhase != GamePhase.LevelWon)
                yield return null;
            yield return new WaitForSecondsRealtime(4f);
            Debug.Log($"PROBE won coinsEarned={game.LastCoinsEarned} coins {before}->{meta.Coins}");
            ScreenCapture.CaptureScreenshot(Path.Combine(Dir, "shop_4_win.png"), 2);
            yield return new WaitForSecondsRealtime(0.8f);
            Debug.Log("PROBE done");
        }

        private IEnumerator Intro()
        {
            yield return new WaitForSecondsRealtime(3f);
            ScreenCapture.CaptureScreenshot(Path.Combine(Dir, "intro_0_map.png"), 2);
            yield return new WaitForSecondsRealtime(0.6f);

            GameObject cta = GameObject.Find("ContinueButton");
            cta.GetComponent<Button>().onClick.Invoke();
            yield return new WaitForSecondsRealtime(1.4f);
            ScreenCapture.CaptureScreenshot(Path.Combine(Dir, "intro_1_card.png"), 2);
            yield return new WaitForSecondsRealtime(0.6f);

            GameObject play = GameObject.Find("PlayButton");
            Debug.Log($"PROBE intro card open, play button found={play != null}");
            play.GetComponent<Button>().onClick.Invoke();

            GameManager game = null;
            while (game == null)
            {
                game = FindObjectOfType<GameManager>();
                yield return null;
            }
            while (game.CurrentPhase != GamePhase.Playing)
                yield return null;
            yield return new WaitForSecondsRealtime(2f);
            UiTween.CloseTopPanel(); // a tutorial veil, if any
            yield return new WaitForSecondsRealtime(0.6f);
            ScreenCapture.CaptureScreenshot(Path.Combine(Dir, "intro_2_hud.png"), 2);
            yield return new WaitForSecondsRealtime(0.6f);
            Debug.Log($"PROBE level={game.Level} moves={game.MovesLeft}");

            var movesProp = typeof(GameManager).GetProperty("MovesLeft");
            var input = FindObjectOfType<InputController>();

            movesProp.SetValue(game, 6);
            yield return MakeAMove(game, input);
            yield return new WaitForSecondsRealtime(0.45f);
            ScreenCapture.CaptureScreenshot(Path.Combine(Dir, "intro_3_moves_left.png"), 2);
            yield return new WaitForSecondsRealtime(0.6f);
            while (game.CurrentPhase != GamePhase.Playing)
                yield return null;
            Debug.Log($"PROBE after warning move: moves={game.MovesLeft}");

            movesProp.SetValue(game, 1);
            yield return MakeAMove(game, input);
            float until = Time.realtimeSinceStartup + 15f;
            while (game.CurrentPhase != GamePhase.LevelFailed && Time.realtimeSinceStartup < until)
                yield return null;
            yield return new WaitForSecondsRealtime(1.6f);
            ScreenCapture.CaptureScreenshot(Path.Combine(Dir, "intro_4_fail.png"), 2);
            yield return new WaitForSecondsRealtime(0.6f);
            Debug.Log($"PROBE phase={game.CurrentPhase} missing=\"{ObjectiveText.Missing(game.Objectives)}\"");
            Debug.Log("PROBE done");
        }

        /// <summary>
        /// Adaptive difficulty end to end (it is invisible, so only logs can show it):
        /// a weak profile gets help, two real fails climb the mercy ladder through the
        /// pending-fail commit on Retry, a strong profile gets pushed, and a booster
        /// lifts the push mid-attempt.
        /// </summary>
        private IEnumerator Adaptive()
        {
            yield return new WaitForSecondsRealtime(1.5f);
            MetaState meta = MetaService.Current;
            meta.SkillRating = 150;
            meta.SkillSamples = 30;
            meta.StruggleLevel = 0;
            meta.StruggleFails = 0;

            var catalog = Resources.Load<LevelCatalog>("LevelCatalog");
            GameSession.Mode = GameMode.Moves;
            GameSession.SelectedLevel = catalog.Get(33);
            GameSession.SelectedLevelIndex = 33;
            SceneManager.LoadScene("Game");

            GameManager game = null;
            for (int attempt = 0; attempt < 3; attempt++)
            {
                game = null;
                while (game == null || game.CurrentPhase != GamePhase.Playing)
                {
                    game = FindObjectOfType<GameManager>();
                    yield return null;
                }
                yield return new WaitForSecondsRealtime(1.5f);
                UiTween.CloseTopPanel();
                Debug.Log($"PROBE attempt {attempt + 1}: assist={game.AssistThisRun} board={game.Board.SpawnAssist} " +
                          $"rating={meta.SkillRating} struggle={meta.StruggleFails}@{meta.StruggleLevel}");
                if (attempt == 2)
                    break;

                // Burn the attempt to a REAL fail (all moves used, so it counts).
                typeof(GameManager).GetProperty("MovesLeft").SetValue(game, 1);
                yield return MakeAMove(game, FindObjectOfType<InputController>());
                while (game.CurrentPhase != GamePhase.LevelFailed)
                    yield return null;
                yield return new WaitForSecondsRealtime(0.5f);
                game.Restart();
                yield return new WaitForSecondsRealtime(0.5f);
            }

            // A strong player, same level: pushed — until a booster lifts it.
            meta.SkillRating = 950;
            meta.StruggleFails = 0;
            game.Restart();
            yield return new WaitForSecondsRealtime(0.5f);
            while (game == null || game.CurrentPhase != GamePhase.Playing)
            {
                game = FindObjectOfType<GameManager>();
                yield return null;
            }
            yield return new WaitForSecondsRealtime(1.5f);
            UiTween.CloseTopPanel();
            Debug.Log($"PROBE strong: assist={game.AssistThisRun} board={game.Board.SpawnAssist}");
            meta.Shuffles = Mathf.Max(meta.Shuffles, 1);
            game.ArmBooster(BoosterKind.Shuffle);
            yield return new WaitForSecondsRealtime(0.3f);
            Debug.Log($"PROBE after booster: board={game.Board.SpawnAssist} help={game.HelpUsedThisAttempt}");
            Debug.Log("PROBE done");
        }

        private IEnumerator MakeAMove(GameManager game, InputController input)
        {
            while (game.CurrentPhase != GamePhase.Playing)
                yield return null;
            if (TryPickMove(game.Board, out GridPosition a, out GridPosition b, out _))
                input.DebugSwap(a, b);
            yield return null;
        }

        private IEnumerator Record(int level, int seed, float seconds)
        {
            string frames = Path.Combine(Dir, "frames");
            Directory.CreateDirectory(frames);
            yield return new WaitForSecondsRealtime(1.5f);

            GameManager.SmokeSeed = seed;
            var catalog = Resources.Load<LevelCatalog>("LevelCatalog");
            GameSession.Mode = GameMode.Moves;
            GameSession.SelectedLevel = catalog.Get(level);
            GameSession.SelectedLevelIndex = level;
            SceneManager.LoadScene("Game");
            yield return null;
            yield return null;

            GameManager game = null;
            while (game == null)
            {
                game = FindObjectOfType<GameManager>();
                yield return null;
            }
            while (game.CurrentPhase != GamePhase.Playing)
                yield return null;
            yield return new WaitForSecondsRealtime(1.2f); // the intro curtain settles

            ScreenCapture.CaptureScreenshot(Path.Combine(Dir, "still.png"), 2);
            yield return new WaitForSecondsRealtime(0.8f);

            var input = FindObjectOfType<InputController>();
            // Real time at a capped 30 fps, NOT Time.captureFramerate: that only fixes
            // deltaTime, while unscaledDeltaTime keeps following the wall clock — so
            // every UiTween (unscaled by house rule) would play at the wrong speed
            // against the board in the recording.
            QualitySettings.vSyncCount = 0;
            Application.targetFrameRate = 30;
            yield return null;
            yield return null;
            int total = Mathf.RoundToInt(seconds * 30f);
            int idle = 0, moves = 0;
            for (int frame = 0; frame < total; frame++)
            {
                ScreenCapture.CaptureScreenshot(Path.Combine(frames, $"f_{frame:0000}.png"));
                if (frame == 5)
                    Debug.Log($"PROBE dt={Time.deltaTime:F4} unscaledDt={Time.unscaledDeltaTime:F4} " +
                              $"screen={Screen.width}x{Screen.height}");

                if (game.CurrentPhase == GamePhase.Playing)
                {
                    idle++;
                    if (idle >= 14 && TryPickMove(game.Board, out GridPosition a, out GridPosition b, out int eggs))
                    {
                        moves++;
                        Debug.Log($"PROBE frame {frame} move {moves}: ({a.X},{a.Y})->({b.X},{b.Y}) eggsNear={eggs}");
                        input.DebugSwap(a, b);
                        idle = 0;
                    }
                }
                else
                {
                    idle = 0;
                }
                yield return null;
            }
            Application.targetFrameRate = 60;
            Debug.Log($"PROBE recorded {total} frames, {moves} moves, score={game.Score}");
            Debug.Log("PROBE done");
        }

        /// <summary>The legal swap with the most mystery eggs within two cells of it.</summary>
        private static bool TryPickMove(Board board, out GridPosition from, out GridPosition to, out int bestEggs)
        {
            from = default;
            to = default;
            bestEggs = -1;
            int bestScore = -1;
            for (int x = 0; x < board.Width; x++)
            {
                for (int y = 0; y < board.Height; y++)
                {
                    var a = new GridPosition(x, y);
                    foreach (GridPosition b in new[] { new GridPosition(x + 1, y), new GridPosition(x, y + 1) })
                    {
                        if (!board.IsInside(b) || board.IsImmobile(a) || board.IsImmobile(b))
                            continue;
                        if (!board.WouldSwapMatch(a, b))
                            continue;
                        int eggs = EggsNear(board, a) + EggsNear(board, b);
                        // Eggs first; then, on a shaped board, a move BELOW a hole — the
                        // candies above it must then drop through, which is the shot.
                        int score = eggs * 10 + (HoleAbove(board, a) || HoleAbove(board, b) ? 1 : 0);
                        if (score > bestScore)
                        {
                            bestScore = score;
                            bestEggs = eggs;
                            from = a;
                            to = b;
                        }
                    }
                }
            }
            return bestEggs >= 0;
        }

        private static bool HoleAbove(Board board, GridPosition cell)
        {
            for (int y = cell.Y + 1; y < board.Height; y++)
                if (board.IsHole(new GridPosition(cell.X, y)))
                    return true;
            return false;
        }

        private static int EggsNear(Board board, GridPosition centre)
        {
            int count = 0;
            for (int dx = -2; dx <= 2; dx++)
            {
                for (int dy = -2; dy <= 2; dy++)
                {
                    if (Mathf.Abs(dx) + Mathf.Abs(dy) > 2)
                        continue;
                    var pos = new GridPosition(centre.X + dx, centre.Y + dy);
                    if (board.IsInside(pos) && board[pos] is { } tile && tile.Kind == TileKind.MysteryEgg)
                        count++;
                }
            }
            return count;
        }
    }
}
