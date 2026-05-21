using AwayPlayer.Filtering.Filters;
using AwayPlayer.Filtering;
using AwayPlayer.Interfaces;
using AwayPlayer.Managers;
using AwayPlayer.Models;
using BeatSaberMarkupLanguage;
using BeatSaberMarkupLanguage.Attributes;
using BeatSaberMarkupLanguage.Components;
using BeatSaberMarkupLanguage.ViewControllers;
using HMUI;
using SiraUtil.Logging;
using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine.UI;
using Zenject;
using Score = AwayPlayer.Models.Score;

namespace AwayPlayer.UI
{
    // Edited by GPT-5 Codex Default 2026-05-20
    // Shows the center filter-stack screen in the main menu flow.
    // Side screens own filter creation and whitelist or blacklist map management.
    // Whitelist and blacklist built-ins are always shown last and cannot be removed.
    [ViewDefinition("AwayPlayer.UI.BSML.MainMenu.bsml")]
    [HotReload(RelativePathToLayout = @"./BSML/MainMenu.bsml")]
    internal class APMainMenu : BSMLAutomaticViewController, IInitializable
    {
        [Inject] private readonly ReplayManager _replayManager;
        [Inject] private readonly APMenuFloatingScreen _menuFloatingScreen;
        [Inject] private readonly ScoreListManager _scoreListManager;
        [Inject] private readonly APConfig _config;
        [Inject] private readonly SiraLog _log;

        [UIComponent("filter-list")] private readonly CustomCellListTableData _filterList = null;

        private IScoreFilter _selectedFilter;

        [UIValue("filter-count-text")]
        public string FilterCountText => $"{_scoreListManager.AllScores.Count} total / {_scoreListManager.FilteredScores.Length} matching";

        [UIValue("selected-filter-text")]
        public string SelectedFilterText => _selectedFilter == null ? "No filter selected" : $"{_selectedFilter.DisplayName}: {_selectedFilter.Summary}";

        [UIValue("selected-filter-can-move")]
        public bool SelectedFilterCanMove => _selectedFilter?.CanMove == true;

        [UIValue("selected-filter-can-delete")]
        public bool SelectedFilterCanDelete => _selectedFilter?.CanRemove == true;

        [UIValue("selected-filter-can-toggle")]
        public bool SelectedFilterCanToggle => _selectedFilter != null;

        [UIValue("delete-filter-hint")]
        public string DeleteFilterHint => SelectedFilterCanDelete
            ? "Deletes selected filter."
            : "Whitelist / Blacklist cannot be removed and will always be applied last. You can disable their handling if you do not wish to use them.";

        public void Initialize()
        {
            _scoreListManager.OnScorelistUpdated += RefreshAll;
        }

        protected override void DidActivate(bool firstActivation, bool addedToHierarchy, bool screenSystemEnabling)
        {
            base.DidActivate(firstActivation, addedToHierarchy, screenSystemEnabling);
            RefreshAll();
        }

        public void Reload()
        {
            RefreshAll();
        }

        [UIAction("start-afk")]
        private void StartAfk()
        {
            if (_replayManager.Enabled) return;

            _replayManager.Setup();
            _menuFloatingScreen.Visible = true;
        }

        [UIAction("generate-playlist")]
        private void GeneratePlaylist()
        {
            _scoreListManager.GeneratePlaylists();
        }

        [UIAction("filter-selected")]
        private void FilterSelected(TableView tableView, FilterListRow row)
        {
            BeatSaberUI.BasicUIAudioManager.HandleButtonClickEvent();
            _selectedFilter = row.Filter;
            RefreshPropertiesOnly();
        }

        [UIAction("move-filter-up")]
        private void MoveFilterUp()
        {
            _scoreListManager.MoveFilter(_selectedFilter, -1);
        }

        [UIAction("move-filter-down")]
        private void MoveFilterDown()
        {
            _scoreListManager.MoveFilter(_selectedFilter, 1);
        }

        [UIAction("toggle-filter")]
        private void ToggleFilter()
        {
            if (_selectedFilter == null) return;

            _selectedFilter.Enabled = !_selectedFilter.Enabled;

            // Built-in toggles write old config flags because in-game list buttons depend on them.
            if (_selectedFilter is BlacklistRemoveFilter) _scoreListManager.SetBlacklistHandling(_selectedFilter.Enabled);
            else if (_selectedFilter is WhitelistAddFilter) _scoreListManager.SetWhitelistHandling(_selectedFilter.Enabled);
            else _config.Changed();
        }

        [UIAction("delete-filter")]
        private void DeleteFilter()
        {
            _scoreListManager.RemoveFilter(_selectedFilter);
            _selectedFilter = null;
        }

        private void RefreshAll()
        {
            RefreshFilterList();
            RefreshPropertiesOnly();
        }

        private void RefreshFilterList()
        {
            if (_filterList == null) return;

            var applications = _scoreListManager.LastFilterResult.Applications;
            var filters = _scoreListManager.ActiveFilters.ToList();
            var rows = filters.Select((filter, index) =>
            {
                // Matching by index preserves correct diagnostics when two filters have same text.
                var app = index < applications.Count ? applications[index] : null;
                return new FilterListRow(filter, app);
            }).Cast<object>().ToList();

            _filterList.Data = rows;
            _filterList.TableView.ReloadData();
        }

        private void RefreshPropertiesOnly()
        {
            NotifyPropertyChanged(nameof(FilterCountText));
            NotifyPropertyChanged(nameof(SelectedFilterText));
            NotifyPropertyChanged(nameof(SelectedFilterCanMove));
            NotifyPropertyChanged(nameof(SelectedFilterCanDelete));
            NotifyPropertyChanged(nameof(SelectedFilterCanToggle));
            NotifyPropertyChanged(nameof(DeleteFilterHint));
        }

        public class FilterListRow
        {
            public FilterListRow(IScoreFilter filter, Filtering.ScoreFilterApplication application)
            {
                Filter = filter;
                Application = application;
            }

            public IScoreFilter Filter { get; }
            private ScoreFilterApplication Application { get; }
            public string Name => $"{Filter.Order + 1}. {Filter.DisplayName}";
            public string Details => $"{Filter.Summary} | {(Filter.Enabled ? "Enabled" : "Disabled")} | {Application?.BeforeCount ?? 0} -> {Application?.AfterCount ?? 0}";

            [UIComponent("bgContainer")]
            private readonly ImageView Bg = null;

            [UIAction("refresh-visuals")]
            public void RefreshVisuals(bool selected, bool highlighted)
            {
                // Mirror Beat Saber list feedback by tinting the reusable row background.
                if (Bg == null) return;

                var color = new UnityEngine.Color(0f, 0f, 0f, 0.45f);
                if (selected || highlighted) color.a = selected ? 0.9f : 0.6f;
                Bg.color = color;
            }
        }

    }
}
