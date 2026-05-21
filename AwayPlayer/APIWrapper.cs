using AwayPlayer.Managers;
using AwayPlayer.Models;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using SiraUtil.Logging;
using SiraUtil.Web;
using System;
using System.Collections.Generic;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Threading;
using System.Threading.Tasks;

#nullable enable
namespace AwayPlayer
{
    internal class APIWrapper
    {
        private readonly IPlatformUserModel _platformUserModel;
        private readonly CacheManager<Score> ScoreCache;
        private readonly IHttpService HttpService;
        private readonly SiraLog Log;

        private readonly TimeSpan RateLimitTime = TimeSpan.FromSeconds(10) + TimeSpan.FromMilliseconds(100);
        private readonly int RateLimitCount = 9;
        private readonly int BatchSize = 100;

        public APIWrapper(SiraLog siraLog, IHttpService httpService, CacheManager<Score> scoreCache, IPlatformUserModel platformUserModel)
        {
            Log = siraLog;
            HttpService = httpService;
            ScoreCache = scoreCache;
            _platformUserModel = platformUserModel;
#if DEBUG
            // Edited by GPT-5 Codex Default 2026-05-20
            // Local logger field was renamed to Log in the 1.39.1 update.
            // Debug mode should target the current injected logger instance.
            Log.DebugMode = true;
#endif
        }

        // Edited by GPT-5 Codex Default 2026-05-20
        // Reports progress so main-menu button can show live download and rate-limit state.
        // Also returns cached scores plus newly fetched scores instead of dropping cache on partial refresh.
        public async Task<List<Score>> GetReplayListAsync(Action<ScoreFetchProgress>? progressCallback = null)
        {
            // Get the player UserId
            var userInfo = await _platformUserModel.GetUserInfo(CancellationToken.None);
            var userId = userInfo.platformUserId;

            // If userId of iPixelGalaxy alt, force userId to iPixelGalaxy main account, else normal behaviour
            // Ask pixel why this is here - DO NOT REMOVE
            if (userId == "76561199480289698") userId = "76561198967815164";

            // User ids used for debugging
            //userId = "76561198967815164"; // iPixelGalaxy user id

            // Fetch the total number of scores available
            var totalResponse = await HttpService.GetAsync($"https://api.beatleader.xyz/player/{userId}/scores?count=0&sortBy=date");
            string totalJsonData = await totalResponse.ReadAsStringAsync();
            int total = JObject.Parse(totalJsonData)["metadata"]["total"].Value<int>();

            var cacheTotal = ScoreCache.CountCacheItems();
            var progress = new ScoreFetchProgress
            {
                TotalScores = total,
                CachedScores = cacheTotal,
                Status = "Checking score cache"
            };
            progressCallback?.Invoke(progress.Clone());

            if (total == cacheTotal) return ScoreCache.GetAllCacheEntries();

            if (total < cacheTotal)
            {
                Log.Error("Bad cache detected, cleared and reaquiring....");
                ScoreCache.ClearCache(); // If the cache contains more than the server has, we can assume we have borked cache, so lets clear it and try again
                cacheTotal = 0;
                progress.CachedScores = 0;
                progress.Status = "Cache cleared, fetching scores";
                progressCallback?.Invoke(progress.Clone());
            }

            var requestsNeeded = (int)Math.Ceiling((double)(total - cacheTotal) / BatchSize);
            progress.TotalPages = requestsNeeded;

            List<Score> scores = ScoreCache.GetAllCacheEntries();
            bool rateLimitHit = false;

            for (int i = 0; i < requestsNeeded; i++)
            {
                var page = i + 1; // Pages start from 1
                string fetchUri = $"https://api.beatleader.xyz/player/{userId}/scores?count={BatchSize}&page={page}&sortBy=date";

                Log.Debug($"Fetching from: {fetchUri}");

                if (page % RateLimitCount == 0 || rateLimitHit)
                {
                    var resumeAt = DateTime.Now + RateLimitTime;
                    progress.RateLimitUntil = resumeAt;
                    progress.Status = "Waiting for BeatLeader rate limit";
                    progressCallback?.Invoke(progress.Clone());
                    while (DateTime.Now < resumeAt)
                    {
                        progressCallback?.Invoke(progress.Clone());
                        await Task.Delay(250);
                    }
                    progress.RateLimitUntil = null;
                    rateLimitHit = false;
                }

                progress.CurrentPage = page;
                progress.Status = "Fetching scores";
                progressCallback?.Invoke(progress.Clone());

                JArray scoresArray;
                string jsonData = string.Empty;

                try
                {
                    // Fetch scores for the current page
                    var response = await HttpService.GetAsync(fetchUri);
                    jsonData = await response.ReadAsStringAsync();

                    // Deserialize JSON data into a JArray
                    scoresArray = JObject.Parse(jsonData)["data"] as JArray;
                }
                catch (JsonReaderException e)
                {
                    if (jsonData == "API calls quota exceeded! maximum admitted 10 per 10s.")
                    {
                        Log.Info("Rate limit hit! Waiting 10 seconds for ratelimit to clear");
                        rateLimitHit = true;
                        i--; // Will have to repeat current request
                        progress.RateLimitUntil = DateTime.Now + RateLimitTime;
                        progress.Status = "BeatLeader rate limit hit";
                        progressCallback?.Invoke(progress.Clone());
                        continue;
                    }

                    Log.Debug(jsonData);
                    Log.Error(e);
                    return null;
                }

                // Process scores in the current page
                foreach (var scoreJObject in scoresArray)
                {
                    var score = scoreJObject.ToObject<Score>();
                    score.Song = scoreJObject["leaderboard"]["song"].ToObject<Song>();
                    score.Difficulty = scoreJObject["leaderboard"]["difficulty"].ToObject<Difficulty>();
                    scores.Add(score);
                    ScoreCache.AddOrUpdateCache(score.LeaderboardId, score);
                    progress.FetchedScores++;
                }

                progress.Status = "Fetched score page";
                progressCallback?.Invoke(progress.Clone());
            }

            progress.Status = "Score fetch complete";
            progress.RateLimitUntil = null;
            progressCallback?.Invoke(progress.Clone());
            return scores;
        }

        public readonly HttpClient HttpClient = new();

        public async Task<byte[]?> SendRawDataRequestAsync(
            string url,
            Action<HttpRequestHeaders>? headersCallback = null
        )
        {
            return await SendRawDataRequestAsync(new Uri(url), headersCallback);
        }

        public async Task<byte[]?> SendRawDataRequestAsync(
            Uri uri,
            Action<HttpRequestHeaders>? headersCallback = null
        )
        {
            return await SendAsync(uri, headersCallback: headersCallback) is { IsSuccessStatusCode: true } res
                ? await res.Content.ReadAsByteArrayAsync() : null;
        }

        public async Task<T?> SendAndDeserializeAsync<T>(
            string url,
            string method = "GET",
            Action<HttpRequestHeaders>? headersCallback = null
        )
        {
            return await SendAndDeserializeAsync<T>(new Uri(url), method, headersCallback);
        }

        public async Task<T?> SendAndDeserializeAsync<T>(
            Uri uri,
            string method = "GET",
            Action<HttpRequestHeaders>? headersCallback = null
            )
        {
            var res = await SendAsync(uri, method, headersCallback);
            if (res is not { IsSuccessStatusCode: true }) return default;
            try
            {
                return JsonConvert.DeserializeObject<T>(await res.Content.ReadAsStringAsync());
            }
            catch (Exception ex)
            {
                Log.Error("Failed to deserialize an object after request:\n" + ex);
                return default;
            }
        }

        public async Task<HttpResponseMessage?> SendAsync(
            string url,
            string method = "GET",
            Action<HttpRequestHeaders>? headersCallback = null
        )
        {
            return await SendAsync(new Uri(url, UriKind.Absolute), method, headersCallback);
        }

        public async Task<HttpResponseMessage?> SendAsync(
            Uri uri,
            string method = "GET",
            Action<HttpRequestHeaders>? headersCallback = null
        )
        {
            var request = new HttpRequestMessage
            {
                RequestUri = uri,
                Method = new(method)
            };
            headersCallback?.Invoke(request.Headers);
            try
            {
                return await HttpClient.SendAsync(request);
            }
            catch (Exception ex)
            {
                Log.Error("Web request failed:\n" + ex);
                return null;
            }
        }

        public async Task<byte[]> GetReplayDataAsync(string url)
        {
            var response = await HttpService.GetAsync(url);
            return await response.ReadAsByteArrayAsync();
        }

    }
}
