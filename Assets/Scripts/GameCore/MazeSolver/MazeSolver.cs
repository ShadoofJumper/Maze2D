using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using GameCore.Arena;
using GameCore.Services.GameMechanicsService;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using UnityEngine;
using UnityEngine.Networking;

namespace GameCore.MazeSolver
{
    [Serializable]
    public sealed class MazeSolverSettings
    {
        public string model = "jev-latest";
        public float requestSeconds = 30, totalSeconds = 1800;
        public int maxMoves;
    }

    public sealed class SolverState
    {
        private static readonly Dictionary<ArenaAction, string> ActionIds = new()
        {
            [ArenaAction.Wait] = "wait",
            [ArenaAction.Up] = "move_up",
            [ArenaAction.Down] = "move_down",
            [ArenaAction.Left] = "move_left",
            [ArenaAction.Right] = "move_right",
            [ArenaAction.PlaceBomb] = "place_bomb"
        };

        public IReadOnlyDictionary<string, ArenaAction> Actions { get; }
        public string Situation { get; }
        public object Payload { get; }

        public SolverState(ArenaMatch match, IEnumerable<string> recentActions)
        {
            Actions = ActionIds.Where(pair => match.CanAct(pair.Key)).ToDictionary(pair => pair.Value, pair => pair.Key);
            var forecast = match.ForecastIgnitions().ToArray();
            var enemies = match.Enemies.Where(enemy => enemy.Alive).ToArray();
            bool imminent = forecast.Any(entry => entry.Cell == match.Player && entry.Tick - match.Tick <= 4);
            bool adjacent = enemies.Any(enemy => Vector2Int.Distance(enemy.Cell, match.Player) <= 1);
            Situation = imminent ? "blast" : adjacent ? "enemy" : match.ExitOpen ? "exit" : "attack";
            var rows = new string[match.Height];
            for (int y = 0; y < match.Height; y++)
            {
                var row = new char[match.Width];
                for (int x = 0; x < match.Width; x++)
                {
                    row[x] = match.Tile(new Vector2Int(x, y)) switch
                    {
                        ArenaTile.Wall => '#',
                        ArenaTile.Block => 'B',
                        _ => '.'
                    };
                }
                rows[y] = new string(row);
            }
            Payload = new
            {
                player = Position(match.Player),
                actionBlastRisk = Actions.ToDictionary(pair => pair.Key, pair =>
                {
                    var destination = match.Destination(pair.Value);
                    int? ticksUntilBlast = forecast.Where(entry => entry.Cell == destination)
                        .Select(entry => (int?)(entry.Tick - match.Tick)).Min();
                    bool flameNextTick = match.Flames.TryGetValue(destination, out int expiresAt) &&
                        expiresAt > match.Tick + 1;
                    return new
                    {
                        destination = Position(destination),
                        ticksUntilBlast,
                        hitNextTick = flameNextTick || ticksUntilBlast == 1
                    };
                }),
                map = rows,
                exit = Position(match.Exit),
                exitOpen = match.ExitOpen,
                enemies = enemies.Select(enemy => new { cell = Position(enemy.Cell), direction = Position(enemy.Direction) }).ToArray(),
                enemyMovesNextTick = (match.Tick + 1) % 2 == 0,
                bombs = match.Bombs.Select(bomb => new { cell = Position(bomb.Cell), ticksUntilBlast = bomb.DetonatesAt - match.Tick }).ToArray(),
                flames = match.Flames.Select(pair => new { cell = Position(pair.Key), ticksUntilExpiry = pair.Value - match.Tick }).ToArray(),
                forecast = forecast.Select(pair => new { cell = Position(pair.Cell), ticksUntilBlast = pair.Tick - match.Tick }).ToArray(),
                remainingTicks = match.RemainingTicks,
                fuseTicks = match.FuseTicks,
                blastRadius = match.Radius,
                bombCapacity = match.Capacity,
                recentActions = recentActions.ToArray()
            };
        }

        private static object Position(Vector2Int cell) => new { x = cell.x, y = cell.y };
    }

    public sealed class MazeSolverResult
    {
        public string status, reason;
        public int moves;
        public int requests;
        public double requestMilliseconds;
        public float seconds;
        public readonly List<string> journal = new();
        public bool Succeeded => status == "Completed";
    }

    public interface IMazeDecisionModel
    {
        Task<string> DecideAsync(SolverState state, MazeSolverSettings settings, CancellationToken token);
    }

    public interface IMazeSolver
    {
        Task<MazeSolverResult> RunAsync(MazeSolverSettings settings, CancellationToken token);
    }

    public sealed class JevMazeClient : IMazeDecisionModel
    {
        private const string Endpoint = "https://api.typesafe.ai/v1/systemone";
        private const string ApiKeyVariable = "JEV_API_KEY";
        public static bool IsConfigured => !string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable(ApiKeyVariable));

        internal sealed class RetryableError : Exception
        {
            public RetryableError(string message) : base(message) { }
        }

        public static string BuildRequest(SolverState state, string model)
        {
            var focus = state.Situation switch
            {
                "blast" => "Escape the upcoming blast now. Pick a destination outside the blast footprint if one is reachable this tick. " +
                    "If every destination is in the footprint, move toward a reachable exit from it in the remaining ticks. " +
                    "Changing cells along the same blast line is only useful if it gets you closer to safety. " +
                    "Do not wait, reverse course back into danger, or plant another bomb when you can keep escaping.",
                "enemy" => "Avoid stepping into an enemy or swapping cells with one on its movement tick.",
                "exit" => "Navigate to the open exit while avoiding remaining bombs and flames.",
                _ => "Set up a blast that can hit moving enemies or remove blocks. Check your escape route before placing a bomb."
            };
            var criteria = state.Actions.ToDictionary(pair => pair.Key, pair => pair.Value switch
            {
                ArenaAction.Up => "Move one cell in +y",
                ArenaAction.Down => "Move one cell in -y",
                ArenaAction.Left => "Move one cell in -x",
                ArenaAction.Right => "Move one cell in +x",
                ArenaAction.PlaceBomb => "Place a bomb on your current cell and stay there this tick",
                _ => "Stay in place for one tick"
            });
            return JsonConvert.SerializeObject(new
            {
                model,
                state = state.Payload,
                questions = new
                {
                    action = new
                    {
                        type = "choice",
                        instructions = "Choose one action. Defeat both enemies with blasts, then reach the exit before time expires. " +
                            "Touching an enemy or flame loses the run. Map rows are indexed by y, columns by x. " +
                            "# is a wall, B is a breakable block, and . is open floor. " +
                            "Player acts first, enemies can move next, then bombs detonate. " +
                            "Use actionBlastRisk to compare destinations before choosing. hitNextTick means an existing bomb or flame will hit " +
                            "the destination on this action; prefer an action with hitNextTick=false whenever possible. " +
                            "ticksUntilBlast is measured from the current state (1 means impact after this action); null means no impact " +
                            "from currently placed bombs. A new bomb is not included. Once safe, stay outside forecast blast cells until the flame expires. " +
                            "Bombs block re-entry after leaving. Blasts extend in the four cardinal directions, " +
                            "stop at walls or the first breakable block, chain-trigger bombs and leave flames for two ticks. " + focus,
                        criteria
                    }
                }
            });
        }

        public static string ParseResponse(string json)
        {
            try
            {
                var response = JObject.Parse(json);
                var answer = response.SelectToken("answers.action") as JObject;
                var choice = answer?["choice"];
                if (answer?["type"]?.Type != JTokenType.String || (string)answer["type"] != "choice" ||
                    choice?.Type != JTokenType.String || string.IsNullOrWhiteSpace((string)choice))
                    throw new InvalidOperationException("invalidModelChoice");
                return (string)choice;
            }
            catch (JsonException)
            {
                throw new InvalidOperationException("invalidJevResponse");
            }
        }

#if UNITY_EDITOR || DEVELOPMENT_BUILD
        public async Task<string> DecideAsync(SolverState state, MazeSolverSettings settings, CancellationToken token)
        {
            token.ThrowIfCancellationRequested();
            var key = Environment.GetEnvironmentVariable(ApiKeyVariable);
            if (string.IsNullOrWhiteSpace(key))
                throw new InvalidOperationException("jevMissingApiKey: set JEV_API_KEY and restart Unity");
            using var web = new UnityWebRequest(Endpoint, "POST");
            web.uploadHandler = new UploadHandlerRaw(System.Text.Encoding.UTF8.GetBytes(BuildRequest(state, settings.model)));
            web.downloadHandler = new DownloadHandlerBuffer();
            web.SetRequestHeader("Content-Type", "application/json");
            web.SetRequestHeader("Authorization", "Bearer " + key);
            web.redirectLimit = 0;

            var operation = web.SendWebRequest();
            try
            {
                while (!operation.isDone)
                {
                    token.ThrowIfCancellationRequested();
                    await Task.Yield();
                }
                token.ThrowIfCancellationRequested();
                if (web.result == UnityWebRequest.Result.Success)
                    return ParseResponse(web.downloadHandler.text);
                long status = web.responseCode;
                if (status == 429 || status >= 500) throw new RetryableError($"jevHttpError: HTTP {status}");
                throw new InvalidOperationException(status switch
                {
                    0 => "jevConnectionFailed",
                    401 => "jevUnauthorized: check the TypeSafe Console key in JEV_API_KEY",
                    402 => "jevInsufficientCredits",
                    _ => $"jevHttpError: HTTP {status}"
                });
            }
            finally
            {
                if (!operation.isDone) web.Abort();
            }
        }
#else
        public Task<string> DecideAsync(SolverState state, MazeSolverSettings settings, CancellationToken token) =>
            Task.FromException<string>(new InvalidOperationException("jevRequiresDevelopmentBuild"));
#endif
    }

    public sealed class MazeSolver : IMazeSolver, IDisposable
    {
        private readonly GameMechanicsService game;
        private readonly CancellationTokenSource lifetime = new();
        private bool running;
        public IMazeDecisionModel Model { get; set; } = new JevMazeClient();

        public MazeSolver(GameMechanicsService game) { this.game = game; }

        public async Task<MazeSolverResult> RunAsync(MazeSolverSettings settings, CancellationToken token)
        {
            if (running) throw new InvalidOperationException("Solver already running");
            if (settings == null || settings.requestSeconds <= 0 || settings.totalSeconds <= 0)
                throw new ArgumentException("Invalid solver limits", nameof(settings));
            var match = game.Match ?? throw new InvalidOperationException("Arena not ready");
            var model = Model;
            var result = new MazeSolverResult();
            var recentActions = new Queue<string>();
            var start = Time.realtimeSinceStartup;
            using var run = CancellationTokenSource.CreateLinkedTokenSource(token, lifetime.Token);
            run.CancelAfter(TimeSpan.FromSeconds(settings.totalSeconds));
            running = true;
            game.SetSolverControl(true);
            result.journal.Add($"seed={match.Seed}; model={(model is JevMazeClient ? settings.model : model.GetType().Name)}");
            try
            {
                run.Token.ThrowIfCancellationRequested();
                while (match.Outcome == ArenaOutcome.Playing)
                {
                    if (settings.maxMoves > 0 && result.moves >= settings.maxMoves)
                        throw new InvalidOperationException("actionBudgetExceeded");
                    var state = new SolverState(match, recentActions);
                    var requestStart = Time.realtimeSinceStartup;
                    string choice = await Decide(model, state, settings, result, run.Token);
                    run.Token.ThrowIfCancellationRequested();
                    if (game.Match != match) throw new InvalidOperationException("arenaChanged");
                    if (!state.Actions.TryGetValue(choice ?? "", out var action))
                        throw new InvalidOperationException("invalidModelChoice");
                    if (!game.Advance(action)) throw new InvalidOperationException("actionRejected");
                    result.moves++;
                    if (recentActions.Count == 8) recentActions.Dequeue();
                    recentActions.Enqueue(choice);
                    result.journal.Add($"tick={match.Tick}; situation={state.Situation}; action={choice}; " +
                        $"requestMs={(Time.realtimeSinceStartup - requestStart) * 1000:0}; position={match.Player}; " +
                        $"enemies={match.LivingEnemies}; outcome={match.Outcome}");
                    await Task.Yield();
                }
                result.status = match.Outcome == ArenaOutcome.Won ? "Completed" : "Defeated";
                result.reason = match.Outcome.ToString();
            }
            catch (OperationCanceledException)
            {
                result.status = "Failed";
                result.reason = token.IsCancellationRequested || lifetime.IsCancellationRequested ? "cancelled" : "deadlineExceeded";
            }
            catch (Exception error)
            {
                result.status = "Failed";
                result.reason = error.Message;
            }
            finally
            {
                if (!lifetime.IsCancellationRequested && game.Match == match) game.SetSolverControl(false);
                running = false;
                result.seconds = Time.realtimeSinceStartup - start;
            }
            return result;
        }

        private static async Task<string> Decide(IMazeDecisionModel model, SolverState state,
            MazeSolverSettings settings, MazeSolverResult result, CancellationToken token)
        {
            for (int attempt = 0; ; attempt++)
            {
                using var request = CancellationTokenSource.CreateLinkedTokenSource(token);
                request.CancelAfter(TimeSpan.FromSeconds(settings.requestSeconds));
                var start = Time.realtimeSinceStartupAsDouble;
                result.requests++;
                try
                {
                    var choice = await model.DecideAsync(state, settings, request.Token);
                    request.Token.ThrowIfCancellationRequested();
                    return choice;
                }
                catch (OperationCanceledException) when (!token.IsCancellationRequested && request.IsCancellationRequested)
                {
                    if (attempt > 0) throw new InvalidOperationException("requestTimeout");
                }
                catch (JevMazeClient.RetryableError) when (attempt == 0) { }
                finally
                {
                    result.requestMilliseconds += (Time.realtimeSinceStartupAsDouble - start) * 1000;
                }
                await Task.Delay(500, token);
            }
        }

        public void Dispose() { lifetime.Cancel(); }
    }
}
