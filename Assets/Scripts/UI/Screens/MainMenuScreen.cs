using Plugins.Core.Common.Services.GameProgressSaveService;
using Plugins.Core.UI;
using Plugins.Core.UI.Elements;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using Zenject;

namespace UI.Screens
{
    public class MainMenuScreen : ScreenUIElement<object>
    {
        public static System.Action TestShopRequested;
        public static string TestShopStatus;
        public static bool TestShopRunning;

        [SerializeField] private Sprite _skinSprite;
        [SerializeField] private Button _playButton;
        private Button _testShop;
        private TMP_Text _qaStatus;

        public SkinShop Shop { get; private set; }
        [SerializeField] private Button _exitGame;
        [SerializeField] private TextMeshProUGUI _bestResultText;

        public Button PlayButton => _playButton;
        private IUIManager _uiManager;
        private IGameProgressService _playerPrefsGameProgressService;

        [Inject]
        public void Construct(IUIManager uiManager, IGameProgressService playerPrefsGameProgressService)
        {
            _uiManager = uiManager;
            _playerPrefsGameProgressService = playerPrefsGameProgressService;
        }
        
        public override void Initialize()
        {
            Shop = gameObject.AddComponent<SkinShop>();
            Shop.Initialize(_skinSprite, _uiManager, _playButton, _exitGame);
            var parent = _playButton.transform.parent;
            Shop.OpenButton = CreateMenuButton("SHOP", "menu.shop", parent,
                Debug.isDebugBuild ? -165 : 0, Shop.Open);
            if (Debug.isDebugBuild)
            {
                _testShop = CreateMenuButton("TEST SHOP", "menu.testShop", parent, 165,
                    () => TestShopRequested?.Invoke());
                _qaStatus = SkinShop.Label("", parent, new Vector2(690, 46), Vector2.zero, 21);
                _qaStatus.rectTransform.anchorMin = _qaStatus.rectTransform.anchorMax = new Vector2(.5f, 1);
                _qaStatus.rectTransform.anchoredPosition = new Vector2(0, -270);
                Shop.TestButton = _testShop;
            }
        }

        private static Button CreateMenuButton(string title, string key, Transform parent,
            float x, UnityEngine.Events.UnityAction onClick)
        {
            var button = SkinShop.CreateButton(title, key, parent, new Vector2(230, 64), Vector2.zero, onClick);
            var rect = (RectTransform)button.transform;
            rect.anchorMin = rect.anchorMax = new Vector2(.5f, 1);
            rect.anchoredPosition = new Vector2(x, -210);
            return button;
        }

        private void Update()
        {
            if (!_testShop) return;
            _testShop.interactable = !TestShopRunning && !Shop.IsOpen;
            _qaStatus.text = TestShopStatus ?? "";
        }
        
        protected override void OnShow()
        {
            base.OnShow();

            _playButton.onClick.AddListener(OnClickPlay);
            _exitGame.onClick.AddListener(OnExitGame);
            ShowBestResult();
        }

        protected override void OnHide()
        {
            base.OnHide();
            if (Shop) Shop.Close();
            _playButton.onClick.RemoveListener(OnClickPlay);
            _exitGame.onClick.RemoveListener(OnExitGame);
        }

        private void ShowBestResult()
        {
            var bestResultData = _playerPrefsGameProgressService.Load();
            _bestResultText.gameObject.SetActive(bestResultData != null);
            if (bestResultData == null) return;
            var steps = bestResultData.Steps;
            var time = $"{bestResultData.TimeSpent.Item1:00}:{bestResultData.TimeSpent.Item2:00}";
            _bestResultText.text = $"Best time: {time}    Steps: {steps}";
        }

        private void OnClickPlay()
        {
            Hide();
            _uiManager.Get<LobbyScreen>().Show(null);
        }
        
        private void OnExitGame()
        {
            Application.Quit();
        }
    }

}
