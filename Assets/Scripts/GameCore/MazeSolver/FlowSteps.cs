using System;
using System.Collections;
using System.Linq;
using GameCore.Arena;
using GameCore.Services;
using GameCore.Services.GameMechanicsService;
using UI.Popups;
using UI.Screens;
using UnityEngine;
using UnityEngine.SceneManagement;
using Zenject;

namespace GameCore.MazeSolver
{
    public sealed class FlowSteps
    {
        public static T Visible<T>() where T : Component =>
            UnityEngine.Object.FindObjectsByType<T>(FindObjectsSortMode.None)
                .FirstOrDefault(component => component.gameObject.activeInHierarchy);

        public static SceneContext Context => UnityEngine.Object.FindObjectsByType<SceneContext>(FindObjectsSortMode.None)
            .First(context => context.gameObject.scene.name == GameConstants.GamePlayScene);

        public static IEnumerator Wait(Func<bool> condition, string message, float seconds = 15)
        {
            var start = Time.realtimeSinceStartup;
            while (!condition())
            {
                if (Time.realtimeSinceStartup - start >= seconds) throw new TimeoutException(message);
                yield return null;
            }
        }


        public IEnumerator OpenLobby()
        {
            yield return Wait(() => Visible<MainMenuScreen>(), "Main menu missing");
            var button = Visible<MainMenuScreen>().PlayButton;
            yield return Wait(button.IsInteractable, "Play unavailable");
            button.onClick.Invoke();
            yield return Wait(() => Visible<LobbyScreen>(), "Lobby missing");
        }

        public IEnumerator ConfigureAndStart(int width, int height, int seed, ArenaFixture? fixture = null)
        {
            var lobby = Visible<LobbyScreen>();
            if (!lobby) throw new InvalidOperationException("Lobby missing");
            var setup = ProjectContext.Instance.Container.Resolve<GameSetupService>();
            lobby.WidthInput.text = width.ToString();
            lobby.HeightInput.text = height.ToString();
            lobby.SeedInput.text = seed.ToString();
            if (!lobby.PlayButton.IsInteractable()) throw new InvalidOperationException("Lobby Play unavailable");
            setup.PendingFixture = fixture;
            try
            {
                lobby.PlayButton.onClick.Invoke();
                yield return Wait(() => SceneManager.GetActiveScene().name == GameConstants.GamePlayScene, "Arena not loaded");
                yield return Wait(() => Context.Container.Resolve<GameMechanicsService>().Match != null, "Arena not ready");
                var match = Context.Container.Resolve<GameMechanicsService>().Match;
                if (fixture == null && (match.Width != (width | 1) || match.Height != (height | 1)))
                    throw new InvalidOperationException("Incorrect arena dimensions");
                if (match.Seed != seed || match.LivingEnemies != 2)
                    throw new InvalidOperationException("Incorrect arena configuration");
            }
            finally
            {
                setup.PendingFixture = null;
            }
        }


        public IEnumerator ExitThroughPopup()
        {
            var popup = Visible<EndGamePopup>();
            if (!popup) throw new InvalidOperationException("Popup missing");
            yield return Wait(popup.ExitButton.IsInteractable, "Exit unavailable");
            popup.ExitButton.onClick.Invoke();
            yield return Wait(() => SceneManager.GetActiveScene().name == GameConstants.MainMenuScene &&
                Visible<MainMenuScreen>(), "Did not return to menu");
        }
    }
}
