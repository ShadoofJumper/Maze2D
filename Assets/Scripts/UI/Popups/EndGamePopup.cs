using GameCore;
using Plugins.Core.UI.Elements;
using TMPro;
using UniRx;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

namespace UI.Popups
{
    public sealed class EndGamePopupArgs
    {
        public readonly string Result;
        public readonly string SessionTime;
        public readonly string StepsUsed;

        public EndGamePopupArgs(string result, string sessionTime, string stepsUsed)
        {
            Result = result;
            SessionTime = sessionTime;
            StepsUsed = stepsUsed;
        }
    }
    public class EndGamePopup : PopupUIElement<EndGamePopupArgs, PopupOutputParameter>, IPopUp
    {
        [SerializeField] private TextMeshProUGUI _resultTitle;
        [SerializeField] private TextMeshProUGUI _sessionTime;
        [SerializeField] private TextMeshProUGUI _stepsUsed;
        [SerializeField] private Button _restartButton;
        [SerializeField] private Button _exitButton;

        public bool ExitRequested { get; private set; }
        public Button ExitButton => _exitButton;
        public Button RestartButton => _restartButton;

        public override void Initialize()
        {
            _restartButton.onClick.AsObservable().Subscribe(
                (x) => HideSuccessfully(PopupOutputParameter.Empty));
            _exitButton.onClick.AsObservable().Subscribe(
                (x) =>
                {
                    ExitRequested = true;
                    HideDeclining();
                    SceneManager.LoadScene(GameConstants.MainMenuScene);
                });
        }

        protected override void OnDataInitialized()
        {
            ExitRequested = false;
            _resultTitle.text = Data.Result;
            _sessionTime.text = $"Time: {Data.SessionTime}";
            _stepsUsed.text = $"Steps: {Data.StepsUsed}";
        }
    }
}
