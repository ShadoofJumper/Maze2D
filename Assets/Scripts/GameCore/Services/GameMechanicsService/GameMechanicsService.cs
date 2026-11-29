using System;
using GameCore.Arena;
using GameCore.Controllers;
using GameCore.Models;
using UnityEngine;
using Zenject;

namespace GameCore.Services.GameMechanicsService
{
    public sealed class GameMechanicsService : IGameMechanicsService, ITickable, IDisposable
    {
        private readonly GameSetupService setup;
        private readonly GameSessionModel session;
        private readonly SceneView scene;
        private readonly ArenaRules rules;
        private ArenaPresentation presentation;
        private float accumulator;
        private bool pendingBomb;
        private ArenaAction pendingMove;
        private ArenaFixture? fixture;

        public ArenaMatch Match { get; private set; }
        public bool SolverControlsMatch { get; private set; }
        public Action OnGameComplete { get; set; }

        public GameMechanicsService(GameSetupService setup, GameSessionModel session, SceneView scene, ArenaRules rules)
        {
            this.setup = setup;
            this.session = session;
            this.scene = scene;
            this.rules = rules;
        }

        public void StartGame()
        {
            var config = setup.MazeConfig;
            int seed = config.Seed ?? Environment.TickCount;
            fixture = setup.PendingFixture;
            setup.PendingFixture = null;
            CreateMatch(seed);
            if (fixture.HasValue) SetSolverControl(true);
        }

        public void RestartGame() => CreateMatch(Match.Seed);

        private void CreateMatch(int seed)
        {
            presentation?.Dispose();
            var config = setup.MazeConfig;
            Match = fixture.HasValue ? ArenaFixtures.Create(fixture.Value, seed, rules) :
                ArenaMatch.Generate(config.Width, config.Height, seed, rules);
            presentation = new ArenaPresentation(scene, Match);
            SetSolverControl(false);
            PublishState();
        }

        public void SetSolverControl(bool enabled)
        {
            SolverControlsMatch = enabled;
            accumulator = 0;
            pendingBomb = false;
            pendingMove = ArenaAction.Wait;
        }

        public void Tick()
        {
            if (SolverControlsMatch || Match == null || Match.Outcome != ArenaOutcome.Playing) return;
            pendingBomb |= Input.GetKeyDown(KeyCode.Space);
            var pressed = ReadMovement(Input.GetKeyDown);
            if (pressed != ArenaAction.Wait) pendingMove = pressed;
            accumulator += Time.deltaTime;
            while (accumulator >= ArenaMatch.TickSeconds && Match.Outcome == ArenaOutcome.Playing)
            {
                accumulator -= ArenaMatch.TickSeconds;
                var command = pendingBomb ? ArenaAction.PlaceBomb :
                    pendingMove != ArenaAction.Wait ? pendingMove : ReadMovement(Input.GetKey);
                if (pendingBomb) pendingBomb = false;
                else pendingMove = ArenaAction.Wait;
                Advance(Match.CanAct(command) ? command : ArenaAction.Wait);
            }
        }

        private static ArenaAction ReadMovement(Func<KeyCode, bool> pressed)
        {
            if (pressed(KeyCode.W) || pressed(KeyCode.UpArrow)) return ArenaAction.Up;
            if (pressed(KeyCode.S) || pressed(KeyCode.DownArrow)) return ArenaAction.Down;
            if (pressed(KeyCode.A) || pressed(KeyCode.LeftArrow)) return ArenaAction.Left;
            if (pressed(KeyCode.D) || pressed(KeyCode.RightArrow)) return ArenaAction.Right;
            return ArenaAction.Wait;
        }

        public bool Advance(ArenaAction command)
        {
            if (!Match.Advance(command)) return false;
            PublishState();
            if (Match.Outcome != ArenaOutcome.Playing) OnGameComplete?.Invoke();
            return true;
        }

        private void PublishState()
        {
            presentation.Draw(Match);
            session.Steps = Match.Steps;
            session.LivingEnemies = Match.LivingEnemies;
            int seconds = Mathf.CeilToInt(Match.RemainingTicks * ArenaMatch.TickSeconds);
            session.TimePast = (seconds / 60, seconds % 60);
        }

        public void Dispose() => presentation?.Dispose();
    }
}
