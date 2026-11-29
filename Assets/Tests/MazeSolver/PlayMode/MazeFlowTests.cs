using System;
using System.Collections;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using GameCore;
using GameCore.Arena;
using GameCore.Entity.Player;
using GameCore.MazeSolver;
using GameCore.Services.GameMechanicsService;
using NUnit.Framework;
using UI.Popups;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using Zenject;

namespace MazeSolverTests
{
    public class MazeFlowTests
    {
        private CancellationTokenSource cancellation;
        private readonly string[] keys = { "ArenaResult_Steps", "ArenaResult_TimeMinutes", "ArenaResult_TimeSeconds" };
        private int?[] saved;

        [UnitySetUp]
        public IEnumerator Setup()
        {
            cancellation = new CancellationTokenSource();
            saved = keys.Select(key => PlayerPrefs.HasKey(key) ? (int?)PlayerPrefs.GetInt(key) : null).ToArray();
            yield return SceneManager.LoadSceneAsync(GameConstants.MainMenuScene);
        }

        [UnityTearDown]
        public IEnumerator Cleanup()
        {
            cancellation.Cancel();
            yield return SceneManager.LoadSceneAsync(GameConstants.MainMenuScene);
            for (int i = 0; i < keys.Length; i++)
            {
                if (saved[i].HasValue) PlayerPrefs.SetInt(keys[i], saved[i].Value);
                else PlayerPrefs.DeleteKey(keys[i]);
            }
            PlayerPrefs.Save();
            cancellation.Dispose();
        }

        private sealed class StubModel : IMazeDecisionModel
        {
            private readonly Func<int, CancellationToken, Task<string>> choose;
            public int Calls { get; private set; }

            public StubModel(Func<int, CancellationToken, Task<string>> choose) { this.choose = choose; }

            public Task<string> DecideAsync(SolverState state, MazeSolverSettings settings, CancellationToken token) =>
                choose(Calls++, token);
        }

        [UnityTest]
        public IEnumerator FullFlowWithoutServerWinsAndReturnsToMenu()
        {
            var steps = new FlowSteps();
            yield return steps.OpenLobby();
            yield return steps.ConfigureAndStart(7, 7, 42, ArenaFixture.Escape);
            var solver = FlowSteps.Context.Container.Resolve<GameCore.MazeSolver.MazeSolver>();
            var game = FlowSteps.Context.Container.Resolve<GameMechanicsService>();
            var model = new StubModel((i, _) => Task.FromResult(i switch
            {
                0 => "place_bomb",
                1 or 2 => "move_down",
                3 => "move_right",
                14 => "move_left",
                15 or 16 or 17 => "move_up",
                _ => "wait"
            }));
            solver.Model = model;
            var task = solver.RunAsync(new MazeSolverSettings(), cancellation.Token);
            var bomb = UnityEngine.Object.FindObjectsByType<SpriteRenderer>(FindObjectsSortMode.None)
                .Single(renderer => renderer.name == "Arena marker" && renderer.enabled && renderer.color == Color.black);
            var player = FlowSteps.Visible<PlayerEntityView>().GetComponentInChildren<SpriteRenderer>();
            Assert.That(bomb.sortingLayerID, Is.EqualTo(player.sortingLayerID));
            Assert.That(bomb.sortingOrder, Is.GreaterThan(player.sortingOrder));
            yield return FlowSteps.Wait(() => task.IsCompleted, "Solver did not finish");
            Assert.That(task.Result.status, Is.EqualTo("Completed"), task.Result.reason);
            Assert.That(game.Match.Outcome, Is.EqualTo(ArenaOutcome.Won));
            Assert.That(game.Match.LivingEnemies, Is.Zero);
            Assert.That(task.Result.moves, Is.EqualTo(model.Calls));
            Assert.That(FlowSteps.Visible<EndGamePopup>(), Is.Not.Null);
            yield return steps.ExitThroughPopup();
        }

        [UnityTest, Explicit("Makes live requests that consume Jev credits"), Category("MazeSolverAIIntegration")]
        public IEnumerator LiveJevPlaysLargestArena()
        {
            if (!JevMazeClient.IsConfigured)
                Assert.Ignore("Set JEV_API_KEY and restart Unity before running this test.");

            const int seed = 42;
            var steps = new FlowSteps();
            yield return steps.OpenLobby();
            yield return steps.ConfigureAndStart(GameConstants.MaxMazeWidth, GameConstants.MaxMazeHeight, seed);
            var container = FlowSteps.Context.Container;
            var match = container.Resolve<GameMechanicsService>().Match;
            var solver = container.Resolve<IMazeSolver>();
            var settings = new MazeSolverSettings();
            Debug.Log($"Starting Jev on arena {match.Width}x{match.Height}, seed {seed}");

            var task = solver.RunAsync(settings, cancellation.Token);
            yield return FlowSteps.Wait(() => task.IsCompleted, "Jev run did not finish", settings.totalSeconds + 5);
            var result = task.GetAwaiter().GetResult();
            double meanMs = result.requests == 0 ? 0 : result.requestMilliseconds / result.requests;
            var summary = $"Jev: {result.status} ({result.reason}), actions={result.moves}, requests={result.requests}, " +
                $"meanRequestMs={meanMs:0}, wallSeconds={result.seconds:0.0}";
            Debug.Log(string.Join("\n", result.journal) + "\n" + summary);

            Assert.That(result.status, Is.EqualTo("Completed").Or.EqualTo("Defeated"), summary);
            Assert.That(result.moves, Is.GreaterThan(0), summary);
            Assert.That(result.requests, Is.GreaterThanOrEqualTo(result.moves), summary);
            Assert.That(match.Outcome, Is.Not.EqualTo(ArenaOutcome.Playing), summary);
            yield return FlowSteps.Wait(() => FlowSteps.Visible<EndGamePopup>() != null, "Result popup missing");
        }

        [UnityTest]
        public IEnumerator InvalidResponseFailsAndRestoresInput()
        {
            var steps = new FlowSteps();
            yield return steps.OpenLobby();
            yield return steps.ConfigureAndStart(9, 7, 42);
            var game = FlowSteps.Context.Container.Resolve<GameMechanicsService>();
            var solver = FlowSteps.Context.Container.Resolve<GameCore.MazeSolver.MazeSolver>();
            solver.Model = new StubModel((_, _) => Task.FromResult("teleport"));
            int tick = game.Match.Tick;
            var result = solver.RunAsync(new MazeSolverSettings(), cancellation.Token).GetAwaiter().GetResult();
            Assert.That(result.reason, Is.EqualTo("invalidModelChoice"));
            Assert.That(game.Match.Tick, Is.EqualTo(tick));
            Assert.That(game.SolverControlsMatch, Is.False);
        }

        [UnityTest]
        public IEnumerator PendingDecisionFreezesArenaAndCancellationDoesNotApplyAction()
        {
            var steps = new FlowSteps();
            yield return steps.OpenLobby();
            yield return steps.ConfigureAndStart(GameConstants.MaxMazeWidth, GameConstants.MaxMazeHeight, 42);
            var game = FlowSteps.Context.Container.Resolve<GameMechanicsService>();
            var solver = FlowSteps.Context.Container.Resolve<GameCore.MazeSolver.MazeSolver>();
            solver.Model = new StubModel(async (_, token) =>
            {
                await Task.Delay(Timeout.Infinite, token);
                return "place_bomb";
            });
            int tick = game.Match.Tick;
            var task = solver.RunAsync(new MazeSolverSettings(), cancellation.Token);
            yield return new WaitForSeconds(0.6f);
            Assert.That(game.Match.Tick, Is.EqualTo(tick));
            cancellation.Cancel();
            yield return FlowSteps.Wait(() => task.IsCompleted, "Cancellation did not terminate");
            Assert.That(task.Result.reason, Is.EqualTo("cancelled"));
            Assert.That(game.Match.Tick, Is.EqualTo(tick));
            Assert.That(game.Match.Bombs, Is.Empty);
            Assert.That(game.SolverControlsMatch, Is.False);
        }

        [UnityTest]
        public IEnumerator DefeatPopupRestartsTheSameArena()
        {
            var steps = new FlowSteps();
            yield return steps.OpenLobby();
            yield return steps.ConfigureAndStart(7, 7, 42, ArenaFixture.Escape);
            var game = FlowSteps.Context.Container.Resolve<GameMechanicsService>();
            var match = game.Match;
            game.Advance(ArenaAction.Left);
            Assert.That(match.Outcome, Is.EqualTo(ArenaOutcome.Contact));
            var popup = FlowSteps.Visible<EndGamePopup>();
            yield return FlowSteps.Wait(popup.RestartButton.IsInteractable, "Restart unavailable");
            popup.RestartButton.onClick.Invoke();
            yield return FlowSteps.Wait(() => game.Match != match, "Arena did not restart");
            Assert.That(game.Match.Seed, Is.EqualTo(match.Seed));
            Assert.That(game.Match.Player, Is.EqualTo(new Vector2Int(3, 3)));
            Assert.That(game.Match.LivingEnemies, Is.EqualTo(2));
            Assert.That(game.Match.Outcome, Is.EqualTo(ArenaOutcome.Playing));
        }
    }
}
