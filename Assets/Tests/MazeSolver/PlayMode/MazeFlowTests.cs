using System;
using System.Collections;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using GameCore;
using GameCore.MazeSolver;
using GameCore.Services.GameMechanicsService;
using GameCore.Services;
using GameCore.Services.MazeControllerService;
using NUnit.Framework;
using UI.Screens;
using UI.Popups;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using Zenject;

namespace MazeSolverTests
{
    public class MazeFlowTests
    {
        CancellationTokenSource cancellation;
        readonly string[] keys = { "GameResult_Steps", "GameResult_TimeMinutes", "GameResult_TimeSeconds" };
        int?[] saved;
        [UnitySetUp] public IEnumerator Setup()
        {
            cancellation = new CancellationTokenSource();
            saved = keys.Select(k => PlayerPrefs.HasKey(k) ? (int?)PlayerPrefs.GetInt(k) : null).ToArray();
            yield return SceneManager.LoadSceneAsync(GameConstants.MainMenuScene);
        }
        [UnityTearDown] public IEnumerator Cleanup()
        {
            cancellation.Cancel();
            yield return SceneManager.LoadSceneAsync(GameConstants.MainMenuScene);
            for (int i=0;i<keys.Length;i++) if (saved[i].HasValue) PlayerPrefs.SetInt(keys[i],saved[i].Value); else PlayerPrefs.DeleteKey(keys[i]);
            PlayerPrefs.Save(); cancellation.Dispose();
        }
        IEnumerator Full(int width, int height, int exits, bool real)
        {
            string journal = null;
            var steps = new FlowSteps { Report = message => { journal = message; TestContext.WriteLine(message); } };
            yield return steps.Full(width, height, exits, real, cancellation.Token);
            var entries = journal.Split('\n');
            var modelName = real ? nameof(JevMazeClient) : nameof(ExplorationModel);
            var arrivals = entries.Count(entry => entry.Contains(" arrived:"));
            Assert.Greater(arrivals, 0);
            Assert.AreEqual(arrivals, entries.Count(entry => entry.Contains(modelName + " chose")));
        }

        sealed class InvalidModel : IMazeDecisionModel
        {
            public int Calls { get; private set; }

            public Task<string> DecideAsync(SolverState state, MazeSolverSettings settings, CancellationToken token)
            {
                Calls++;
                Assert.AreEqual(4, state.moves.Length);
                Assert.AreEqual(1, state.moves.Count(move => move.IsWalkable));
                return Task.FromResult(state.moves.First(move => !move.IsWalkable).id);
            }
        }
        [UnityTest] public IEnumerator InvalidResponseFailsAndRestoresInput()
        {
            var steps = new FlowSteps();
            yield return steps.OpenLobby();
            var setup = UnityEngine.Object.FindObjectsByType<SceneContext>(FindObjectsSortMode.None)
                .First(context => context.gameObject.scene.name == GameConstants.MainMenuScene)
                .Container.Resolve<GameSetupService>();
            var oldSeed = setup.GenerationSeed;
            setup.GenerationSeed = 42;
            try { yield return steps.ConfigureAndStart(15, 10, 2); }
            finally { setup.GenerationSeed = oldSeed; }
            var solver = FlowSteps.Context.Container.Resolve<GameCore.MazeSolver.MazeSolver>();
            var game = FlowSteps.Context.Container.Resolve<GameMechanicsService>();
            var model = new InvalidModel();
            solver.Model = model;
            var task = solver.RunAsync(new MazeSolverSettings(), cancellation.Token);
            yield return FlowSteps.Wait(() => task.IsCompleted, "Failure did not terminate");
            Assert.IsFalse(task.Result.Succeeded); Assert.AreEqual("invalidModelChoice", task.Result.reason);
            Assert.AreEqual(1, model.Calls);
            Assert.IsTrue(game.Player.ManualInputEnabled); Assert.IsFalse(game.IsComplete);
        }
        [UnityTest] public IEnumerator CancellationDoesNotMovePlayer()
        {
            var steps = new FlowSteps(); yield return steps.OpenLobby(); yield return steps.ConfigureAndStart(5,5,1);
            var game = FlowSteps.Context.Container.Resolve<GameMechanicsService>(); var original = game.Player.Cell;
            cancellation.Cancel();
            var task = FlowSteps.Context.Container.Resolve<GameCore.MazeSolver.MazeSolver>().RunAsync(new MazeSolverSettings(), cancellation.Token);
            yield return FlowSteps.Wait(() => task.IsCompleted, "Cancellation did not terminate");
            Assert.AreEqual("cancelled",task.Result.reason); Assert.AreEqual(original,game.Player.Cell); Assert.IsTrue(game.Player.ManualInputEnabled);
        }

        [UnityTest] public IEnumerator OpensLobby() { yield return new FlowSteps().OpenLobby(); }
        [UnityTest] public IEnumerator ConfiguresMaze() { var s=new FlowSteps(); yield return s.OpenLobby(); yield return s.ConfigureAndStart(5,5,1); }
        [UnityTest] public IEnumerator FullFlowWithoutServer() { yield return Full(5,5,1,false); }
        [UnityTest, Category("MazeSolverAIIntegration")] public IEnumerator LargeMazeAI() { yield return Full(15,10,2,true); }
    }
}

