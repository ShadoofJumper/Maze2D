using System;
using GameCore.Arena;
using ArenaMechanics = GameCore.Services.GameMechanicsService.GameMechanicsService;
using Plugins.Core.Common.Services.GameProgressSaveService;
using Plugins.Core.UI;
using UI.Popups;
using UnityEngine;


using Zenject;

namespace GameCore.Services
{
    public sealed class GameSessionService : IDisposable, IInitializable
    {
        private readonly ArenaMechanics mechanics;
        private readonly IUIManager ui;
        private readonly IGameProgressService progress;

        public GameSessionService(ArenaMechanics mechanics, IUIManager ui, IGameProgressService progress)
        {
            this.mechanics = mechanics;
            this.ui = ui;
            this.progress = progress;
        }

        public void Initialize()
        {
            mechanics.OnGameComplete += GameComplete;
            mechanics.StartGame();
        }

        private void GameComplete()
        {
            var match = mechanics.Match;
            int seconds = Mathf.CeilToInt(match.Tick * ArenaMatch.TickSeconds);
            var elapsed = (seconds / 60, seconds % 60);
            if (match.Outcome == ArenaOutcome.Won) SaveWin(match.Steps, elapsed);
            var result = match.Outcome switch
            {
                ArenaOutcome.Won => "Victory",
                ArenaOutcome.Contact => "Defeat\nEnemy contact",
                ArenaOutcome.Explosion => "Defeat\nCaught in a blast",
                _ => "Defeat\nTime expired"
            };
            var popup = ui.Get<EndGamePopup>();
            popup.Show(new EndGamePopupArgs(result, $"{elapsed.Item1:00}:{elapsed.Item2:00}", match.Steps.ToString()))
                .SubscribeOnClose(_ =>
                {
                    if (!popup.ExitRequested) mechanics.RestartGame();
                });
        }

        private void SaveWin(int steps, (int, int) elapsed)
        {
            var old = progress.Load();
            if (old == null || elapsed.CompareTo(old.TimeSpent) < 0 ||
                (elapsed == old.TimeSpent && steps < old.Steps))
                progress.Save(new GameResultData(steps, elapsed));
        }

        public void Dispose() => mechanics.OnGameComplete -= GameComplete;
    }
}
