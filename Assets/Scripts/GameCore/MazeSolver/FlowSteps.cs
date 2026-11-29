using System;
using System.Collections;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using GameCore;
using GameCore.Controllers.MazeBuilder;
using GameCore.MazeSolver;
using GameCore.Services.GameMechanicsService;
using GameCore.Services.MazeControllerService;
using UI.Screens;
using UI.Popups;
using UnityEngine;
using UnityEngine.SceneManagement;
using Zenject;


namespace GameCore.MazeSolver
{
    public sealed class ExplorationModel : IMazeDecisionModel
    {
        public Task<string> DecideAsync(SolverState state, MazeSolverSettings settings, CancellationToken token)
        {
            token.ThrowIfCancellationRequested();
            var move = state.moves.Where(m => m.IsWalkable)
                .OrderByDescending(m => m.cellType == MazeCellType.Exit)
                .ThenBy(m => m.visits > 0)
                .ThenBy(m => m.traversals)
                .ThenBy(m => m.visits)
                .First();
            return Task.FromResult(move.id);
        }
    }
    public sealed class FlowSteps
    {
        public IEnumerator Full(int w, int h, int exits, bool real, CancellationToken token, MazeSolverSettings settings = null)
        {
            
            yield return OpenLobby();
            var setup = UnityEngine.Object.FindObjectsByType<SceneContext>(FindObjectsSortMode.None).First(c => c.gameObject.scene.name == GameConstants.MainMenuScene).Container.Resolve<GameCore.Services.GameSetupService>();
            var oldSeed = setup.GenerationSeed;
            setup.GenerationSeed = 42;
            try { yield return ConfigureAndStart(w,h,exits); } finally { setup.GenerationSeed = oldSeed; }
            yield return SolveGameplay(real, token, settings); yield return ExitThroughPopup();
            
        }

        public Action<string> Report { get; set; }
        public static T Visible<T>() where T : Component => UnityEngine.Object.FindObjectsByType<T>(FindObjectsSortMode.None).FirstOrDefault(c => c.gameObject.activeInHierarchy);
        public static IEnumerator Wait(Func<bool> condition, string message, float seconds = 15)
        {
            var start = Time.realtimeSinceStartup;
            while (!condition()) { if (Time.realtimeSinceStartup - start >= seconds) throw new TimeoutException(message); yield return null; }
        }
        public static SceneContext Context => UnityEngine.Object.FindObjectsByType<SceneContext>(FindObjectsSortMode.None).First(c => c.gameObject.scene.name == GameConstants.GamePlayScene);
        public IEnumerator OpenLobby()
        {
            yield return Wait(() => Visible<MainMenuScreen>() != null, "Main menu missing");
            var button = Visible<MainMenuScreen>().PlayButton;
            yield return Wait(() => button.IsInteractable(), "Play unavailable");
            button.onClick.Invoke();
            yield return Wait(() => Visible<LobbyScreen>() != null, "Lobby missing");
        }
        public IEnumerator ConfigureAndStart(int width, int height, int exits)
        {
            var lobby = Visible<LobbyScreen>(); if (lobby == null) throw new InvalidOperationException("Lobby missing");
            lobby.WidthInput.text = width.ToString(); lobby.HeightInput.text = height.ToString(); lobby.ExitsInput.text = exits.ToString();
            if (!lobby.PlayButton.IsInteractable()) throw new InvalidOperationException("Lobby Play unavailable"); lobby.PlayButton.onClick.Invoke();
            yield return Wait(() => SceneManager.GetActiveScene().name == GameConstants.GamePlayScene, "Gameplay not loaded");
            yield return Wait(() => Context.Container.Resolve<GameMechanicsService>().Player != null, "Player not ready");
            var maze = Context.Container.Resolve<MazeControllerService>();
            if ((width % 2 == 0 ? width + 1 : width) != maze.Width) throw new InvalidOperationException("Incorrect maze width");
            if ((height % 2 == 0 ? height + 1 : height) != maze.Height) throw new InvalidOperationException("Incorrect maze height");
            int count = 0;
            for (int x = 0; x < maze.Width; x++) for (int y = 0; y < maze.Height; y++) if (maze.IsCellIsExit(new Vector2(x,y))) count++;
            if (exits != count) throw new InvalidOperationException("Incorrect exit count");
        }
        public IEnumerator SolveGameplay(bool realModel, CancellationToken token, MazeSolverSettings settings = null)
        {
            var container = Context.Container;
            var maze = container.Resolve<MazeControllerService>();
            var game = container.Resolve<GameMechanicsService>();
            var solver = container.Resolve<MazeSolver>();
            var previousModel = solver.Model;
            if (!realModel) solver.Model = new ExplorationModel();
            System.Threading.Tasks.Task<MazeSolverResult> task;
            try { task = solver.RunAsync(settings ?? new MazeSolverSettings(), token); }
            finally { solver.Model = previousModel; }
            yield return Wait(() => task.IsCompleted, "Solver did not finish", 310);
            var result = task.GetAwaiter().GetResult();
            Report?.Invoke("Maze " + maze.Width + "x" + maze.Height + "; seed=" + maze.LastGenerationSeed + "; " + string.Join("\n", result.journal));
            if (!result.Succeeded) throw new InvalidOperationException(result.reason);
            if (!game.IsComplete) throw new InvalidOperationException("Victory not registered");
            if (!maze.IsCellIsExit(game.Player.Cell)) throw new InvalidOperationException("Player is not at an exit");
            if (game.Player.IsMoving) throw new InvalidOperationException("Player is still moving");
            yield return Wait(() => Visible<EndGamePopup>() != null, "Win popup missing");
        }
        public IEnumerator ExitThroughPopup()
        {
            var popup = Visible<EndGamePopup>(); if (popup == null) throw new InvalidOperationException("Popup missing");
            yield return Wait(() => popup.ExitButton.IsInteractable(), "Exit unavailable");
            popup.ExitButton.onClick.Invoke();
            yield return Wait(() => SceneManager.GetActiveScene().name == GameConstants.MainMenuScene && Visible<MainMenuScreen>() != null, "Did not return to menu");
        }
    }
}
