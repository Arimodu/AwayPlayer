using AwayPlayer.Managers;
using BeatSaberMarkupLanguage;
using BeatSaberMarkupLanguage.MenuButtons;
using HMUI;
using SiraUtil.Logging;
using System;
using Zenject;

#pragma warning disable CS0649 // Value is never assigend to - We have zenject
namespace AwayPlayer.UI
{
    // Edited by GPT-5 Codex Default 2026-05-20
    // Restores the main-menu AwayPlayer button instead of using the GameplaySetup side settings tab.
    // Presents three real Beat Saber front screens: add filters, active stack, and list management.
    internal class APSettingsFlowCoordinator : FlowCoordinator, IInitializable, ITickable
    {
        [Inject] private readonly APAddFilterMenu _addFilterMenu;
        [Inject] private readonly APMainMenu _mainMenu;
        [Inject] private readonly APMapListMenu _mapListMenu;
        [Inject] private readonly ScoreListManager _scoreListManager;
        [Inject] private readonly SiraLog _logger;

        private MenuButton _apButton;
        private string _lastButtonText = string.Empty;
        private string _lastHoverHint = string.Empty;
        private bool _lastInteractable;
        private bool _finalReadyStateApplied;

        protected override void DidActivate(bool firstActivation, bool addedToHierarchy, bool screenSystemEnabling)
        {
            if (firstActivation)
            {
                SetTitle($"AwayPlayer v{Plugin.VersionString}");
                ProvideInitialViewControllers(_mainMenu, _addFilterMenu, _mapListMenu);
            }

            showBackButton = true;
        }

        protected override void BackButtonWasPressed(ViewController topViewController)
        {
            _mainMenu.Reload();
            BeatSaberUI.MainFlowCoordinator.DismissFlowCoordinator(this);
        }

        public void Initialize()
        {
            _apButton = new MenuButton(BuildButtonText(), BuildHoverHint(), OnMenuButtonPressed, _scoreListManager.IsReady);
            MenuButtons.Instance.RegisterButton(_apButton);
            _scoreListManager.OnScorelistUpdated += UpdateButtonState;
            _scoreListManager.OnLoadStatusUpdated += UpdateButtonState;
            UpdateButtonState();
        }

        public void Tick()
        {
            if (_finalReadyStateApplied) return;

            // Poll as backup while startup score load is still in flight, then apply final ready state once.
            UpdateButtonState();
        }

        private void UpdateButtonState()
        {
            if (_apButton == null) return;

            var text = BuildButtonText();
            var hoverHint = BuildHoverHint();
            var interactable = _scoreListManager.IsReady;

            if (_lastButtonText == text && _lastHoverHint == hoverHint && _lastInteractable == interactable) return;

            _apButton.Text = text;
            _apButton.HoverHint = hoverHint;
            _apButton.Interactable = interactable;
            _lastButtonText = text;
            _lastHoverHint = hoverHint;
            _lastInteractable = interactable;
            _finalReadyStateApplied = interactable;
            _logger.Notice($"Updated menu button state: {text}, interactable={interactable}");
        }

        private void OnMenuButtonPressed()
        {
            BeatSaberUI.MainFlowCoordinator.PresentFlowCoordinatorOrAskForTutorial(this);
        }

        private string BuildButtonText()
        {
            if (_scoreListManager.IsReady) return "AwayPlayer";

            var progress = _scoreListManager.FetchProgress;
            if (progress?.IsRateLimited == true) return $"AwayPlayer ({progress.RateLimitSecondsRemaining}s)";
            if (progress != null && progress.TotalScores > 0) return $"AwayPlayer ({progress.Percent}%)";

            return "AwayPlayer (...)";
        }

        private string BuildHoverHint()
        {
            if (_scoreListManager.IsReady)
                return $"Ready: {_scoreListManager.FilteredScores.Length}/{_scoreListManager.AllScores.Count} scores match current filters.";

            var progress = _scoreListManager.FetchProgress;
            if (progress?.IsRateLimited == true)
                return $"BeatLeader rate limit hit. Waiting {progress.RateLimitSecondsRemaining}s before continuing.";

            if (progress != null && progress.TotalScores > 0)
                return $"{progress.Status}: {progress.LoadedScores}/{progress.TotalScores} scores ({progress.Percent}%).";

            return _scoreListManager.LoadStatusText;
        }
    }
}
