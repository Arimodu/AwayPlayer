using AwayPlayer.Managers;
using AwayPlayer.Models;
using AwayPlayer.UI;
using BeatLeader.DataManager;
using BeatLeader.Models;
using BeatLeader.Models.Replay;
using BeatLeader.Replayer;
using ModestTree;
using SiraUtil.Logging;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using UnityEngine;
using UnityEngine.SceneManagement;
using Zenject;
using static BeatLeader.Utils.BLConstants;
using Random = System.Random;
using Score = AwayPlayer.Models.Score;

namespace AwayPlayer
{
    internal class ReplayManager : IInitializable
    {
        [Inject] private readonly SiraLog Log;
        [Inject] private readonly APIWrapper API;
        [Inject] private readonly APConfig Config;
        [Inject] private readonly ScoreListManager ScoreListManager;
        [Inject] private readonly UnityMainThreadDispatcher Dispatcher;
        [Inject] private readonly BeatmapLevelsModel LevelsModel;
        [Inject] private readonly LevelSelectionNavigationController selectionController;
        [Inject] private readonly LevelCollectionNavigationController navigationController;
        [Inject] private readonly LevelSearchViewController searchController;

        private readonly Random rnd = new Random();
        internal protected APMenuFloatingScreen FloatingScreen;
        private bool _enabled = false;
        private Player Player;
        private bool HasScreen = true;
        private bool HasDelay = true;
        private int Delay = 10;
        public bool Enabled
        {
            get => _enabled;
            set
            {
                if (!value) Dispatcher.TryCancelDelayedTask(StartJobID);
                _enabled = value;
            }
        }
        public bool IsPlaying { get; private set; }
        public bool IsLoaded { get; private set; }

        public Queue<Score> ScoreQueue { get; private set; }
        public Score CurrentScore { get; set; }
        public Replay LoadedReplay { get; private set; }

        public Guid StartJobID { get; private set; }

        public void Initialize()
        {
            Delay = Config.StartDelay;
            ScoreQueue = new Queue<Score>(); // Just init to empty queue
        }

        private void ReplayerLauncher_ReplayWasFinishedEvent(ReplayLaunchData data)
        {
            ReplayerLauncher.ReplayWasFinishedEvent -= ReplayerLauncher_ReplayWasFinishedEvent;
            if (!Enabled || !IsPlaying) return; // Generally, is playing shouldnt matter, but eh, can check it anyway, since it doesnt matter

            Dispatcher.EnqueueWithDelay(async () =>
            {
                IsPlaying = false;
                IsLoaded = false;
                SelectRandomReplay();
                await PrepareReplayAsync();
            }, 2000);
        }

        public void Setup()
        {
            Log.Debug($"Setting up {nameof(ReplayManager)}");
            // Edited by GPT-5 Codex Default 2026-05-20
            // New filter stack can intentionally produce zero matching scores.
            // Stop AFK startup early instead of indexing an empty replay pool.
            if (ScoreListManager.FilteredScores.Length == 0)
            {
                Log.Warn("AwayPlayer cannot start because current filters match zero scores.");
                Enabled = false;
                return;
            }
            if (Config.StartDelay == 0) HasDelay = false;
            if (Delay == -1) Delay = Config.StartDelay;
            Enabled = true;
            ScoreQueue.Clear();
            SelectRandomReplay();
            Dispatcher.Enqueue(PrepareReplayAsync);
        }

        public void SetupWithOverrides(bool screen, bool instaPlay, int delay = -1)
        {
            HasScreen = screen;
            HasDelay = !(instaPlay || delay == 0);
            Delay = instaPlay ? 0 : delay;
            Setup();
        }

        public void SelectRandomReplay()
        {
            IsLoaded = false;

            Log.Debug("Selecting Random Replay...");
            // Edited by GPT-5 Codex Default 2026-05-20
            // Filter changes can leave no candidates between queue refills.
            // Disable playback instead of throwing from Random or Queue.
            if (ScoreListManager.FilteredScores.Length == 0)
            {
                Enabled = false;
                return;
            }
            if (ScoreQueue.IsEmpty())
            {
                switch (Config.DuplicateReplayPolicy)
                {
                    case DuplicateReplayPolicy.Allow:
                        CurrentScore = ScoreListManager.FilteredScores[rnd.Next(ScoreListManager.FilteredScores.Length)];
                        return;
                    case DuplicateReplayPolicy.Prevent:
                        var orderedList = ScoreListManager.FilteredScores.OrderBy((score) => score.Id).ToList();
                        var list = new List<Score>();
                        while (orderedList.Count > 0)
                        {
                            var num = rnd.Next(0, orderedList.Count);
                            list.Add(orderedList[num]);
                            orderedList.RemoveAt(num);
                        }
                        ScoreQueue = new Queue<Score>(list);
                        break;
                    case DuplicateReplayPolicy.Strict:
                        Enabled = false;
                        // Lets just... Not implement this yet....
                        return;
                    default:
                        throw new InvalidOperationException(); // What would even cause this.... Well I dont care, InvalidOperationException it is
                }
            }
            Log.Notice(1);
            CurrentScore = ScoreQueue.Dequeue();
            Log.Notice(1);
        }

        public void SkipCurrentSelection()
        {
            if (!IsPlaying)
            {
                Dispatcher.CancelDelayedTask(StartJobID);

                IsLoaded = false;

                SelectRandomReplay();
                Dispatcher.Enqueue(PrepareReplayAsync);
            }

            // If we are already in game, dont do anything
        }

        public async Task PrepareReplayAsync()
        {
            Log.Debug($"Preparing Replay {CurrentScore.Song.Name}");
            if (IsLoaded) return;

            ReplayDecoder.TryDecodeReplay(await API.GetReplayDataAsync(CurrentScore.Replay), out var replay);

            if (!await ReplayerMenuLoader.Instance.CanLaunchReplay(replay.info))
            {
                Log.Warn($"Failed to load replay for {CurrentScore.Song.Name}");
                SelectRandomReplay();
                await PrepareReplayAsync();
                return;
            }

            LoadedReplay = replay;
            IsLoaded = true;

            lock (this)
            {
                var levelId = $"custom_level_{CurrentScore.Song.Hash.ToUpper()}";
                Dispatcher.Enqueue(() => ShowLevelPreview(levelId));

                // Try to cancel in case it is still running
                Dispatcher.TryCancelDelayedTask(StartJobID);

                // Save the job Id in case we want to cancel
                StartJobID = Dispatcher.EnqueueWithDelay(StartReplayAsync, Delay * 1000 + 1000, (remaining) =>
                {
                    if (HasScreen)
                    {
                        FloatingScreen.Timeout = remaining < 1 ? "Now" : remaining.ToString();
                    }
                });
            }
        }

        public void ShowLevelPreview(string levelId)
        {
            try
            {
                searchController.ResetFilter(false);
                ForceSelectSongViewCategory(SelectLevelCategoryViewController.LevelCategory.All);

                // Note to the unfortunate soul that might think this could be improved...
                // No, it *has* to be like this, because navigationController will not properly select a song if its not a direct reference to the CustomLevelsRepository
                // And no, songcore doesnt give you the reference, because it doesnt work, trust me, I spent 4 hours figuring this out
                var beatmapPack = SongCore.Loader.CustomLevelsRepository.beatmapLevelPacks.FirstOrDefault(levelPack => levelPack.AllBeatmapLevels().Any(level => level.levelID.Contains(levelId)));
                Dispatcher.EnqueueWithDelay(() => navigationController.SelectLevel(beatmapPack.AllBeatmapLevels().First(x => x.levelID.Contains(levelId))), 500);
            }
            catch (Exception e)
            {
                Log.Error($"Failed to show preview for {levelId}...");
                Log.Critical(e);
            }
        }

        private void ForceSelectSongViewCategory(SelectLevelCategoryViewController.LevelCategory levelCategory)
        {
            try
            {
                var navController = selectionController._levelFilteringNavigationController;

                if (navController.selectedLevelCategory != levelCategory)
                {
                    var categorySelector = selectionController._levelFilteringNavigationController._selectLevelCategoryViewController;
                    if (categorySelector != null)
                    {
                        var iconSegmentControl = categorySelector._levelFilterCategoryIconSegmentedControl;
                        var categoryInfos = categorySelector._levelCategoryInfos;
                        var index = categoryInfos.Select(x => x.levelCategory).ToArray().IndexOf(levelCategory);

                        iconSegmentControl.SelectCellWithNumber(index);
                        categorySelector.LevelFilterCategoryIconSegmentedControlDidSelectCell(iconSegmentControl, index);
                    }
                }
            }
            catch (Exception e)
            {
                Log.Error("Failed to force category selection");
                Log.Critical(e);
            }
        }

        public async Task StartReplayAsync()
        {
            //Log.Debug($"Starting replay...\nEnabled: {Enabled}\nIsPlaying: {IsPlaying}\nIsLoaded: {IsLoaded}");
            if (!Enabled || IsPlaying || !IsLoaded) return;
            await StartReplayAsync(LoadedReplay);
        }
        public async Task StartReplayAsync(Replay replay)
        {
            ReplayerLauncher.ReplayWasFinishedEvent += ReplayerLauncher_ReplayWasFinishedEvent;

            // We dont want to bother the API if we already have the player
#pragma warning disable IDE0074 // Use compound assignment
            if (Player == null) Player = await API.SendAndDeserializeAsync<Player>(BEATLEADER_API_URL + "/player/" +  replay.info.playerID);
#pragma warning restore IDE0074 // Use compound assignment

            var profile = ProfileManager.Profile;

            // Because it came up:
            // For those thinking 'This allows you to spoof any replay from player 76561198967815164 as your own'
            // It does 'technically' but not practically.
            // There is no way the replay object could be of player 76561198967815164 unless either the current player is 76561198967815164
            // or AwayPlayer.APIWrapper:50 has been activated. Refer to comment on said line of code for more info.
            // Replay here is derived from the score list, which we get from BeatLeader for the current user. It cannot be of another user. (one exception applies :P)
            if (replay.info.playerID == "76561198967815164" && ProfileManager.Profile.id != "76561198967815164")
            {
                profile = Player;
            }

            int attempCounter = 0;
            while (!IsPlaying && attempCounter < 3)
            {
                Log.Notice("Calling for beatleader to start the replay...");
                attempCounter++;
                await ReplayerMenuLoader.Instance.StartReplayFromLeaderboardAsync(replay, profile, () =>
                {
                    IsPlaying = true;
                    if (Config.HideMouseCursorDuringReplay) Dispatcher.EnqueueWithDelay(() => Cursor.visible = false, 700);
                });
                await Task.Delay(10000);
            }
        }
    }
}
