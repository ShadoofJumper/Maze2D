using GameCore;
using GameCore.Data;
using GameCore.Services;
using Plugins.Core.UI;
using Plugins.Core.UI.Elements;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using Zenject;

namespace UI.Screens
{
    public class LobbyScreen : ScreenUIElement<object>
    {
        [SerializeField] private Button _exitButton;
        [SerializeField] private Button _playButton;
        [SerializeField] private TMP_InputField _heightInput;
        [SerializeField] private TMP_InputField _widthInput;
        [SerializeField] private TMP_InputField _seedInput;
        [SerializeField] private TextMeshProUGUI _oversideWarningText;

        public Button PlayButton => _playButton;
        public TMP_InputField WidthInput => _widthInput;
        public TMP_InputField HeightInput => _heightInput;
        public TMP_InputField SeedInput => _seedInput;
        private IUIManager ui;
        private GameSetupService setup;

        [Inject]
        public void Construct(IUIManager uiManager, GameSetupService gameSetupService)
        {
            ui = uiManager;
            setup = gameSetupService;
        }

        public override void Initialize()
        {
            var config = setup.MazeConfig;
            _heightInput.text = config.Height.ToString();
            _widthInput.text = config.Width.ToString();
            _seedInput.characterLimit = 11;
            _seedInput.text = config.Seed?.ToString() ?? "";
            _oversideWarningText.text =
                $"Width {GameConstants.MinMazeWidth}–{GameConstants.MaxMazeWidth}, " +
                $"height {GameConstants.MinMazeHeight}–{GameConstants.MaxMazeHeight}. " +
                "Use a whole number for the seed or leave it blank.";
            _oversideWarningText.gameObject.SetActive(false);
        }

        protected override void OnShow()
        {
            base.OnShow();
            _exitButton.onClick.AddListener(OnExitLobby);
            _playButton.onClick.AddListener(OnPlay);
        }

        protected override void OnHide()
        {
            base.OnHide();
            _exitButton.onClick.RemoveListener(OnExitLobby);
            _playButton.onClick.RemoveListener(OnPlay);
        }

        private void OnPlay()
        {
            int seed = 0;
            bool randomSeed = string.IsNullOrWhiteSpace(_seedInput.text);
            if (!int.TryParse(_widthInput.text, out int width) ||
                !int.TryParse(_heightInput.text, out int height) ||
                width < GameConstants.MinMazeWidth || width > GameConstants.MaxMazeWidth ||
                height < GameConstants.MinMazeHeight || height > GameConstants.MaxMazeHeight ||
                (!randomSeed && !int.TryParse(_seedInput.text, out seed)))
            {
                _oversideWarningText.gameObject.SetActive(true);
                return;
            }
            _oversideWarningText.gameObject.SetActive(false);
            setup.SetCustomMazeConfig(new MazeConfig { Width = width, Height = height, Seed = randomSeed ? null : seed });
            setup.Play();
            Hide();
        }

        private void OnExitLobby()
        {
            ui.Get<MainMenuScreen>().Show(null);
            Hide();
        }
    }
}
