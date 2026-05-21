using AwayPlayer.Filtering;
using AwayPlayer.Filtering.Filters;
using AwayPlayer.Interfaces;
using AwayPlayer.Models;
using BeatSaberPlaylistsLib.Types;
using SiraUtil.Logging;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Zenject;
using Score = AwayPlayer.Models.Score;

namespace AwayPlayer.Managers
{
    // Edited by GPT-5 Codex Default 2026-05-20
    // ScoreListManager now owns score loading and filter-stack lifecycle, not each rule.
    // Strongly typed filters are stored on APConfig and rebuilt into one ordered runtime stack.
    // UI can add, remove, reorder, and inspect filters through this manager.
    internal class ScoreListManager : IInitializable
    {
        private readonly PlayerData _playerData;
        private readonly APIWrapper API;
        private readonly SiraLog Log;
        private readonly APConfig Config;
        private readonly WhitelistBlacklistManager WBMgr;
        private readonly UnityMainThreadDispatcher Dispatcher;
        private readonly ScoreFilterEngine FilterEngine = new ScoreFilterEngine();
        private Score[] _filteredScores = new Score[0];

        internal IPlaylist[] Playlists;

        public Score[] FilteredScores
        {
            get => _filteredScores;
            private set
            {
                _filteredScores = value ?? new Score[0];
                Log.Info("FilteredScores: " + _filteredScores.Length);
            }
        }

        public List<Score> AllScores { get; private set; } = new List<Score>();
        public ScoreFilterResult LastFilterResult { get; private set; } = new ScoreFilterResult();
        public List<IScoreFilter> ActiveFilters { get; private set; } = new List<IScoreFilter>();
        public bool IsReady { get; private set; } = false;
        public ScoreFetchProgress FetchProgress { get; private set; } = new ScoreFetchProgress();
        public string LoadStatusText { get; private set; } = "Preparing";

        public event Action OnScorelistUpdated;
        public event Action OnLoadStatusUpdated;

        public ScoreListManager(PlayerDataModel playerDataModel, APIWrapper wrapper, SiraLog siraLog, APConfig config, WhitelistBlacklistManager whitelistBlacklistManager, UnityMainThreadDispatcher dispatcher)
        {
            _playerData = playerDataModel.playerData;
            API = wrapper;
            Log = siraLog;
            Config = config;
            WBMgr = whitelistBlacklistManager;
            Dispatcher = dispatcher;
#if DEBUG
            Log.DebugMode = true;
#endif
        }

        public void Initialize()
        {
            Playlists = BeatSaberPlaylistsLib.PlaylistManager.DefaultManager.GetAllPlaylists(true, out AggregateException e);
            if (e != null) Log.Warn($"Playlist read had errors: {e}");
            EnsureFilterLists();

            Task.Run(FetchReplayAPI);

            // Any config update rebuilds typed filter order and refreshes UI counts.
            Config.OnChanged += (_) => ForceReload();
        }

        private async Task FetchReplayAPI()
        {
            try
            {
                Log.Info("Starting replay fetch...");
                SetLoadStatus("Fetching scores", false);

                AllScores = await API.GetReplayListAsync(UpdateFetchProgress) ?? new List<Score>();

                Log.Notice($"Replay fetch finished\nTotal fetched: {AllScores.Count}");

                MigrateOldSimpleFiltersIfNeeded();
                ForceReload();
            }
            catch (Exception e)
            {
                Log.Error("Score fetch startup flow failed.");
                Log.Error(e);
                ActiveFilters = new List<IScoreFilter>();
                LastFilterResult = new ScoreFilterResult { Scores = AllScores.ToArray(), Warnings = new List<string> { e.Message } };
                FilteredScores = LastFilterResult.Scores;
                SetLoadStatus($"Ready with filter error: {FilteredScores.Length}/{AllScores.Count}", true);
                Dispatcher.Enqueue(() => OnScorelistUpdated?.Invoke());
            }
        }

        public void ForceReload()
        {
            try
            {
                EnsureFilterLists();
                Reload(BuildRuntimeFilters());
            }
            catch (Exception e)
            {
                Log.Error("Score filter setup failed before reload.");
                Log.Error(e);
                ActiveFilters = new List<IScoreFilter>();
                LastFilterResult = new ScoreFilterResult { Scores = AllScores.ToArray(), Warnings = new List<string> { e.Message } };
                FilteredScores = LastFilterResult.Scores;
                SetLoadStatus($"Ready with filter error: {FilteredScores.Length}/{AllScores.Count}", true);
                Dispatcher.Enqueue(() => OnScorelistUpdated?.Invoke());
            }
        }

        public void AddFilter(IScoreFilter filter)
        {
            if (filter == null || filter.IsBuiltIn) return;

            // New filters append before built-ins; normalization repairs sparse order values.
            filter.Order = GetUserFilters().Count();
            AddToConfig(filter);
            SaveAndReload();
        }

        public void RemoveFilter(IScoreFilter filter)
        {
            if (filter == null || !filter.CanRemove) return;

            RemoveFromConfig(filter);
            SaveAndReload();
        }

        public void MoveFilter(IScoreFilter filter, int direction)
        {
            if (filter == null || !filter.CanMove || direction == 0) return;

            var ordered = GetUserFilters().OrderBy(x => x.Order).ToList();
            var index = ordered.IndexOf(filter);
            var target = index + direction;
            if (index < 0 || target < 0 || target >= ordered.Count) return;

            // Swap order values; NormalizeUserFilters compacts afterwards.
            (ordered[index].Order, ordered[target].Order) = (ordered[target].Order, ordered[index].Order);
            SaveAndReload();
        }

        public void SetBlacklistHandling(bool enabled)
        {
            Config.BlacklistEnable = enabled;
            SaveAndReload();
        }

        public void SetWhitelistHandling(bool enabled)
        {
            Config.WhitelistEnable = enabled;
            SaveAndReload();
        }

        public ScoreFilterContext BuildContext()
        {
            return new ScoreFilterContext(AllScores, Playlists, _playerData, WBMgr.GetWhitelist(), WBMgr.GetBlacklist());
        }

        private void Reload(List<IScoreFilter> filters)
        {
            Log.Debug("Reloading ScoreListManager filter stack");

            SetLoadStatus("Applying filters", false);

            try
            {
                ActiveFilters = filters;
                LastFilterResult = FilterEngine.Apply(AllScores, ActiveFilters, BuildContext());
                FilteredScores = LastFilterResult.Scores;
            }
            catch (Exception e)
            {
                Log.Error("Score filter reload failed.");
                Log.Error(e);
                LastFilterResult = new ScoreFilterResult { Scores = new Score[0], Warnings = new List<string> { e.Message } };
                FilteredScores = new Score[0];
            }

            SetLoadStatus($"Ready: {FilteredScores.Length}/{AllScores.Count} matching", true);
            Dispatcher.Enqueue(() => OnScorelistUpdated?.Invoke());

            Log.Notice($"Score list reload finished\nTotal scores: {AllScores.Count}\nTotal filtered: {FilteredScores.Length}");
        }

        private void UpdateFetchProgress(ScoreFetchProgress progress)
        {
            FetchProgress = progress ?? new ScoreFetchProgress();
            LoadStatusText = FetchProgress.IsRateLimited
                ? $"Rate limit: {FetchProgress.RateLimitSecondsRemaining}s"
                : $"{FetchProgress.Status}: {FetchProgress.Percent}%";
            Dispatcher.Enqueue(() => OnLoadStatusUpdated?.Invoke());
        }

        private void SetLoadStatus(string status, bool ready)
        {
            IsReady = ready;
            LoadStatusText = status;
            Dispatcher.Enqueue(() => OnLoadStatusUpdated?.Invoke());
        }

        private List<IScoreFilter> BuildRuntimeFilters()
        {
            var blacklist = new BlacklistRemoveFilter { Enabled = Config.BlacklistEnable };
            var whitelist = new WhitelistAddFilter { Enabled = Config.WhitelistEnable };

            var userFilters = GetUserFilters().ToList();
            FilterOrderHelper.NormalizeUserFilters(userFilters);

            // Built-ins are appended last in required blacklist-then-whitelist order.
            return FilterOrderHelper.BuildOrderedFilters(userFilters, blacklist, whitelist);
        }

        private IEnumerable<IScoreFilter> GetUserFilters()
        {
            // Each concrete list stays strongly typed in config; engine sees common interface.
            return AsFilters(Config.OnlyPlaylistFilters)
                .Concat(AsFilters(Config.IncludePlaylistFilters))
                .Concat(AsFilters(Config.ExcludePlaylistFilters))
                .Concat(AsFilters(Config.OnlyFavoritesFilters))
                .Concat(AsFilters(Config.IncludeFavoritesFilters))
                .Concat(AsFilters(Config.FullComboOnlyFilters))
                .Concat(AsFilters(Config.MinimumAccuracyFilters))
                .Concat(AsFilters(Config.HmdFilters))
                .Concat(AsFilters(Config.ControllerFilters));
        }

        private IEnumerable<IScoreFilter> AsFilters<T>(IEnumerable<T> filters) where T : IScoreFilter
        {
            return filters?.Cast<IScoreFilter>() ?? Enumerable.Empty<IScoreFilter>();
        }

        private void EnsureFilterLists()
        {
            Config.OnlyPlaylistFilters ??= new List<OnlyPlaylistFilter>();
            Config.IncludePlaylistFilters ??= new List<IncludePlaylistFilter>();
            Config.ExcludePlaylistFilters ??= new List<ExcludePlaylistFilter>();
            Config.OnlyFavoritesFilters ??= new List<OnlyFavoritesFilter>();
            Config.IncludeFavoritesFilters ??= new List<IncludeFavoritesFilter>();
            Config.FullComboOnlyFilters ??= new List<FullComboOnlyFilter>();
            Config.MinimumAccuracyFilters ??= new List<MinimumAccuracyFilter>();
            Config.HmdFilters ??= new List<HmdFilter>();
            Config.ControllerFilters ??= new List<ControllerFilter>();
        }

        private void AddToConfig(IScoreFilter filter)
        {
            switch (filter)
            {
                case OnlyPlaylistFilter x: Config.OnlyPlaylistFilters.Add(x); break;
                case IncludePlaylistFilter x: Config.IncludePlaylistFilters.Add(x); break;
                case ExcludePlaylistFilter x: Config.ExcludePlaylistFilters.Add(x); break;
                case OnlyFavoritesFilter x: Config.OnlyFavoritesFilters.Add(x); break;
                case IncludeFavoritesFilter x: Config.IncludeFavoritesFilters.Add(x); break;
                case FullComboOnlyFilter x: Config.FullComboOnlyFilters.Add(x); break;
                case MinimumAccuracyFilter x: Config.MinimumAccuracyFilters.Add(x); break;
                case HmdFilter x: Config.HmdFilters.Add(x); break;
                case ControllerFilter x: Config.ControllerFilters.Add(x); break;
            }
        }

        private void RemoveFromConfig(IScoreFilter filter)
        {
            switch (filter)
            {
                case OnlyPlaylistFilter x: Config.OnlyPlaylistFilters.Remove(x); break;
                case IncludePlaylistFilter x: Config.IncludePlaylistFilters.Remove(x); break;
                case ExcludePlaylistFilter x: Config.ExcludePlaylistFilters.Remove(x); break;
                case OnlyFavoritesFilter x: Config.OnlyFavoritesFilters.Remove(x); break;
                case IncludeFavoritesFilter x: Config.IncludeFavoritesFilters.Remove(x); break;
                case FullComboOnlyFilter x: Config.FullComboOnlyFilters.Remove(x); break;
                case MinimumAccuracyFilter x: Config.MinimumAccuracyFilters.Remove(x); break;
                case HmdFilter x: Config.HmdFilters.Remove(x); break;
                case ControllerFilter x: Config.ControllerFilters.Remove(x); break;
            }
        }

        private void SaveAndReload()
        {
            FilterOrderHelper.NormalizeUserFilters(GetUserFilters());
            Config.Changed();
        }

        private void MigrateOldSimpleFiltersIfNeeded()
        {
            if (GetUserFilters().Any()) return;

            var order = 0;
            if (Config.FavoritesOnly)
                Config.OnlyFavoritesFilters.Add(new OnlyFavoritesFilter { Order = order++ });

            if (!string.IsNullOrWhiteSpace(Config.Playlist) && Config.Playlist != "None")
                Config.OnlyPlaylistFilters.Add(new OnlyPlaylistFilter { Order = order++, PlaylistName = Config.Playlist });

            if (Config.HMD != HMD.Ignore)
                Config.HmdFilters.Add(new HmdFilter { Order = order++, HMD = Config.HMD });

            if (Config.Controller != Controller.Ignore)
                Config.ControllerFilters.Add(new ControllerFilter { Order = order++, Controller = Config.Controller });
        }

        public void GeneratePlaylists()
        {
            try
            {
                var allPlaylist = BeatSaberPlaylistsLib.PlaylistManager.DefaultManager.DefaultHandler.CreatePlaylist("AllPlayed - Awayplayer", "AllPlayed - AwayPlayer", "AwayPlayer", string.Empty);
                BeatSaberPlaylistsLib.PlaylistManager.DefaultManager.StorePlaylist(allPlaylist);
                allPlaylist.AllowDuplicates = false;
                var created = BeatSaberPlaylistsLib.PlaylistManager.DefaultManager.RegisterPlaylist(allPlaylist);
                BeatSaberPlaylistsLib.PlaylistManager.DefaultManager.StorePlaylist(allPlaylist);

                if (!created) Log.Error("Failed to register / create playlist");

                foreach (var item in AllScores)
                {
                    try
                    {
                        var addedSong = allPlaylist.Add(item.Song.Hash, item.Song.Name, item.Song.Id, item.Song.Mapper);
                        Log.Debug($"Success adding {addedSong.Name} to the all songs playlist!");
                    }
                    catch (Exception e)
                    {
                        Log.Error(e);
                    }
                }

                BeatSaberPlaylistsLib.PlaylistManager.DefaultManager.StorePlaylist(allPlaylist);
                BeatSaberPlaylistsLib.PlaylistManager.DefaultManager.RefreshPlaylists(true);
            }
            catch (Exception e)
            {
                Log.Error(e);
            }
        }

        internal List<object> GetPlaylistsAsObject()
        {
            var list = new List<object> { "None" };
            list.AddRange((Playlists ?? new IPlaylist[0]).Select((x) => x.Title ?? "Null"));
            return list;
        }

        internal List<object> GetHMDsAsObject()
        {
            var list = new List<object> { "Ignore" };
            AllScores.Select(x => x.Hmd ?? 0)
                .Distinct()
                .Select(x => ((HMD)x).ToString())
                .Where(x => x != "Ignore")
                .ToList()
                .ForEach(x => list.Add(x));
            return list;
        }

        internal List<object> GetControllersAsObject()
        {
            var list = new List<object> { "Ignore" };
            AllScores.Select(x => x.Controller ?? 0)
                .Distinct()
                .Select(x => ((Controller)x).ToString())
                .Where(x => x != "Ignore")
                .ToList()
                .ForEach(x => list.Add(x));
            return list;
        }
    }
}
