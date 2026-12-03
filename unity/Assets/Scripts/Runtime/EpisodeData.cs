using System.Collections.Generic;
using System.IO;
using Newtonsoft.Json;
using UnityEngine;

namespace AgentParty
{
    public class Episode
    {
        public List<PlayerInfo> players;
        public string civ_word, uc_word, undercover, winner, created, note;
        public bool sample;
        public List<GameEvent> events;
        public Commentary commentary;

        [JsonIgnore] public string Dir;
        [JsonIgnore] public string Id;

        public PlayerInfo Player(string id) => players.Find(p => p.id == id);

        public static Episode Load(string dir)
        {
            var json = File.ReadAllText(Path.Combine(dir, "game.json"));
            var ep = JsonConvert.DeserializeObject<Episode>(json);
            ep.Dir = dir;
            ep.Id = Path.GetFileName(dir);
            return ep;
        }

        public static string Root => Path.Combine(Application.streamingAssetsPath, "episodes");

        public static List<string> List()
        {
            var list = new List<string>();
            if (!Directory.Exists(Root)) return list;
            foreach (var d in Directory.GetDirectories(Root))
                if (File.Exists(Path.Combine(d, "game.json"))) list.Add(d);
            list.Sort((a, b) => string.CompareOrdinal(Path.GetFileName(b), Path.GetFileName(a)));
            return list;
        }
    }

    public class PlayerInfo
    {
        public string id, display_name, character, brand, animal, model, word;
        public int seat;

        /// <summary>Stage art / colour key; older episodes used the character name as the id.</summary>
        public string Art => string.IsNullOrEmpty(character) ? id : character;

        public string ShortModel => string.IsNullOrEmpty(model) ? brand : model.Substring(model.IndexOf('/') + 1);
    }

    public class GameEvent
    {
        public string type, player, target, speech, inner, vote_speech, stage;
        public string audio, speaker, host_text, winner, undercover, civ_word, uc_word;
        public string emotion, guess_civ_word, reply_to;
        public int round, self_undercover_prob;
        public bool is_undercover, interrupt;
        public float duration, overlap;
        public Dictionary<string, int> counts, suspicion;
        public List<string> top, order, alive;

        [JsonIgnore] public AudioClip Clip;

        public string Line => type == "vote" ? vote_speech : (speech ?? host_text);
    }

    public class Commentary
    {
        public string title, summary;
        public List<Highlight> highlights;
    }

    public class Highlight
    {
        public int round;
        public string player, title, text;
    }
}
