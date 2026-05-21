using AwayPlayer.Converters;
using AwayPlayer.Filtering.Filters;
using AwayPlayer.Models;
using IPA.Config.Stores.Attributes;
using System;
using System.Collections.Generic;

namespace AwayPlayer
{
    public class APConfig
    {
        public virtual bool DisableDeveloperNameText { get; set; } = false;
        public virtual bool HideMouseCursorDuringReplay { get; set; } = false;
        public string Playlist { get; set; } = "None";
        public bool FavoritesOnly { get; set; } = false;
        public bool WhitelistEnable { get; set; } = true;
        public bool BlacklistEnable { get; set; } = true;
        public int StartDelay { get; set; } = 3;

        [UseConverter(typeof(StringEnumConverter<DuplicateReplayPolicy>))]
        public virtual DuplicateReplayPolicy DuplicateReplayPolicy { get; set; } = DuplicateReplayPolicy.Prevent;

        [UseConverter(typeof(StringEnumConverter<Controller>))]
        public Controller Controller { get; set; } = Controller.Ignore;

        [UseConverter(typeof(StringEnumConverter<HMD>))]
        public HMD HMD { get; set; } = HMD.Ignore;

        // Edited by GPT-5 Codex Default 2026-05-20
        // New strongly typed filter lists persist each filter class without vague payload parsing.
        // Runtime rebuilds one ordered filter stack from these lists by each filter Order value.
        // Old simple fields stay above for migration/back-compat and command behavior.
        public virtual List<OnlyPlaylistFilter> OnlyPlaylistFilters { get; set; } = new List<OnlyPlaylistFilter>();
        public virtual List<IncludePlaylistFilter> IncludePlaylistFilters { get; set; } = new List<IncludePlaylistFilter>();
        public virtual List<ExcludePlaylistFilter> ExcludePlaylistFilters { get; set; } = new List<ExcludePlaylistFilter>();
        public virtual List<OnlyFavoritesFilter> OnlyFavoritesFilters { get; set; } = new List<OnlyFavoritesFilter>();
        public virtual List<IncludeFavoritesFilter> IncludeFavoritesFilters { get; set; } = new List<IncludeFavoritesFilter>();
        public virtual List<FullComboOnlyFilter> FullComboOnlyFilters { get; set; } = new List<FullComboOnlyFilter>();
        public virtual List<MinimumAccuracyFilter> MinimumAccuracyFilters { get; set; } = new List<MinimumAccuracyFilter>();
        public virtual List<HmdFilter> HmdFilters { get; set; } = new List<HmdFilter>();
        public virtual List<ControllerFilter> ControllerFilters { get; set; } = new List<ControllerFilter>();

        public event Action<APConfig> OnChanged;

        public virtual void Changed()
        {
            OnChanged?.Invoke(this);
        }
    }
}
