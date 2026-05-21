using Newtonsoft.Json;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace AwayPlayer.Models
{
    // Edited by GPT-5 Codex Default 2026-05-20
    // Score is now public for filter APIs, so nested Difficulty property type must be public too.
    // Keeps JSON mapping unchanged.
    public class Difficulty
    {
        [JsonProperty("id")]
        public string Id { get; set; }
        [JsonProperty("difficultyName")]
        public string Name { get; set; }
        [JsonProperty("modeName")]
        public string ModeName { get; set; }
    }
}
