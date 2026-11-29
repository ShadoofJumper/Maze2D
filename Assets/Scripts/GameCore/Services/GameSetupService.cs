using GameCore.Arena;
using GameCore.Data;
using UnityEngine.SceneManagement;
using Zenject;

namespace GameCore.Services
{
    public class GameSetupService : IInitializable
    {
        private MazeConfig _mazeConfig;
        public ArenaFixture? PendingFixture { get; set; }
        public MazeConfig MazeConfig => _mazeConfig;

        public void Initialize()
        {
            _mazeConfig = new MazeConfig
            {
                Height = GameConstants.DefaultHeight,
                Width = GameConstants.DefaultWidth
            };
        }

        public void SetCustomMazeConfig(MazeConfig mazeConfig)
        {
            _mazeConfig = mazeConfig;
        }

        public void Play()
        {
            SceneManager.LoadScene(GameConstants.GamePlayScene, LoadSceneMode.Single);
        }
    }
}
