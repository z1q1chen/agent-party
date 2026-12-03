using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using UnityEngine;
using UnityEngine.Networking;

namespace AgentParty
{
    /// <summary>
    /// Plays an episode: voice lines (which may overlap and interrupt each other), subtitles / comic bubbles,
    /// inner-voice bubbles, votes with arrows, eliminations and the result screen.
    /// </summary>
    public class EpisodePlayer : MonoBehaviour
    {
        public Stage Stage;
        public Hud Hud;
        public bool ShowInner = true;
        public bool GodView = true;
        public bool Playing { get; private set; }
        public Episode Current { get; private set; }
        public event Action Finished;

        class Voice
        {
            public AudioSource src;
            public StandeeRig rig;
            public float duck = 1f;
        }

        readonly List<Voice> _voices = new List<Voice>();
        readonly float[] _buf = new float[256];
        Voice _last;
        Coroutine _run;

        // pacing (seconds)
        const float Gap = 0.3f, AfterSpeech = 0.35f, CharTime = 0.2f;
        static readonly HashSet<string> Chatter = new HashSet<string> { "interject", "debate", "comeback" };
        static readonly HashSet<string> Lines = new HashSet<string> { "speak", "pk", "last_words", "vote", "interject", "debate", "comeback" };

        public static EpisodePlayer Create(Stage stage, Hud hud)
        {
            var go = new GameObject("EpisodePlayer");
            var p = go.AddComponent<EpisodePlayer>();
            p.Stage = stage;
            p.Hud = hud;
            for (int i = 0; i < 4; i++)
            {
                var s = go.AddComponent<AudioSource>();
                s.playOnAwake = false;
                s.spatialBlend = 0;
                p._voices.Add(new Voice { src = s });
            }
            return p;
        }

        public void Play(Episode ep)
        {
            Stop();
            Current = ep;
            _run = StartCoroutine(Run(ep));
        }

        public void Stop()
        {
            if (_run != null) StopCoroutine(_run);
            _run = null;
            Playing = false;
            StopAllCoroutines();
            foreach (var v in _voices)
            {
                v.src.Stop();
                if (v.rig) { v.rig.SetTalk(0); v.rig.SetSpeaking(false); }
                v.rig = null;
            }
        }

        void Update()
        {
            foreach (var v in _voices)
            {
                if (!v.rig) continue;
                if (!v.src.isPlaying) { v.rig.SetTalk(0); continue; }
                v.src.GetOutputData(_buf, 0);
                float s = 0;
                for (int i = 0; i < _buf.Length; i++) s += _buf[i] * _buf[i];
                v.rig.SetTalk(Mathf.Clamp01(Mathf.Sqrt(s / _buf.Length) * 7f / Mathf.Max(0.3f, v.duck)));
            }
        }

        // ------------------------------------------------------------------ loading
        IEnumerator LoadAudio(Episode ep)
        {
            foreach (var e in ep.events)
            {
                if (string.IsNullOrEmpty(e.audio)) continue;
                var path = Path.Combine(ep.Dir, e.audio);
                if (!File.Exists(path)) continue;
                using (var req = UnityWebRequestMultimedia.GetAudioClip(new Uri(path).AbsoluteUri, AudioType.MPEG))
                {
                    ((DownloadHandlerAudioClip)req.downloadHandler).streamAudio = false;
                    yield return req.SendWebRequest();
                    if (req.result == UnityWebRequest.Result.Success)
                    {
                        e.Clip = DownloadHandlerAudioClip.GetContent(req);
                        e.Clip.LoadAudioData();
                    }
                    else Debug.LogWarning($"audio load failed {path}: {req.error}");
                }
            }
        }

        // ------------------------------------------------------------------ main loop
        IEnumerator Run(Episode ep)
        {
            Playing = true;
            Hud.HideAll();
            Stage.SetCast(ep.players.ConvertAll(p => p.id), ep.players.ConvertAll(p => p.Art));
            Hud.Setup(ep, GodView);
            yield return LoadAudio(ep);
            Stage.Focus(null);
            Stage.RestoreSpots();
            yield return new WaitForSeconds(0.6f);
            Hud.ShowHint(false);

            bool revoteStarted = false;
            var evs = ep.events;
            for (int i = 0; i < evs.Count; i++)
            {
                var e = evs[i];
                var next = i + 1 < evs.Count ? evs[i + 1] : null;
                // how much of this line the next one is allowed to talk over
                float overlapNext = next != null && Lines.Contains(next.type) && next.overlap > 0 ? next.overlap : 0f;

                switch (e.type)
                {
                    case "round_start":
                        revoteStarted = false;
                        Hud.ClearVotes();
                        foreach (var r in Stage.Order) r.FaceHome();
                        Hud.SetRound(e.round);
                        StartCoroutine(Hud.Banner($"第 {e.round} 轮", e.round == 1 ? "五位 AI 选手，谁在说谎？" : "继续描述！", new Color(1f, 0.85f, 0.3f), 1.0f));
                        yield return Host(e);
                        yield return new WaitForSeconds(Gap);
                        break;

                    case "brawl_start":
                        Stage.Shake(0.1f);
                        StartCoroutine(Hud.Banner("混战开始！", "抢麦！互怼！甩锅！", new Color(1f, 0.45f, 0.5f), 0.9f));
                        yield return Host(e);
                        break;

                    case "speak":
                    case "pk":
                    case "last_words":
                    {
                        var rig = Stage.Rigs[e.player];
                        Stage.DimAllExcept(rig);
                        Stage.Focus(rig);
                        rig.StepOut(true);
                        rig.FaceHome();
                        yield return new WaitForSeconds(0.2f);
                        string tag = e.type == "pk" ? "PK 辩护" : e.type == "last_words" ? "遗言" : $"第{e.round}轮 · 描述";
                        Hud.ShowSubtitle(e.player, rig.Color, tag, e.speech);
                        if (ShowInner && !string.IsNullOrEmpty(e.inner)) Hud.ShowInner(rig, InnerText(e), e.self_undercover_prob);
                        float len = Len(e);
                        StartCoroutine(Line(e, rig, len, subtitle: true));
                        yield return Wait(len, overlapNext, AfterSpeech);
                        if (overlapNext <= 0)
                        {
                            rig.StepOut(false);
                            Hud.HideInner();
                            Stage.RestoreSpots();
                        }
                        else StartCoroutine(StepBackLater(rig, overlapNext + 0.4f));
                        break;
                    }

                    case "interject":
                    case "debate":
                    case "comeback":
                    {
                        var rig = Stage.Rigs[e.player];
                        if (e.interrupt) DuckOthers(rig);
                        Stage.Focus(null);
                        if (!string.IsNullOrEmpty(e.target) && Stage.Rigs.TryGetValue(e.target, out var tgt)) rig.FaceTowards(tgt.transform.position);
                        else if (!string.IsNullOrEmpty(e.reply_to) && Stage.Rigs.TryGetValue(e.reply_to, out var rt)) rig.FaceTowards(rt.transform.position);
                        rig.SetSpot(StandeeRig.SpotTalk);
                        if (e.type == "comeback") Stage.Shake(0.08f);
                        float len = Len(e);
                        StartCoroutine(Line(e, rig, len, subtitle: false));
                        // chatter is quick: a beat after it ends unless someone cuts in
                        yield return Wait(len, overlapNext, 0.15f);
                        if (overlapNext <= 0)
                        {
                            yield return new WaitForSeconds(0.2f);
                            foreach (var r in Stage.Order) r.FaceHome();
                            Stage.RestoreSpots();
                            Hud.HideInner();
                        }
                        break;
                    }

                    case "vote":
                    {
                        if (e.stage == "revote" && !revoteStarted)
                        {
                            revoteStarted = true;
                            Hud.ClearVotes();
                            yield return Hud.Banner("重新投票", "只能在 PK 的人里选", Color.white, 0.6f);
                        }
                        Hud.HideBubbles();
                        var rig = Stage.Rigs[e.player];
                        var target = Stage.Rigs[e.target];
                        Stage.DimAllExcept(rig);
                        target.SetSpot(0.95f);
                        Stage.Focus(null);
                        rig.FaceTowards(target.transform.position);
                        target.Emote("surprised", 1.2f);
                        Hud.ShowVote(e.player, e.target, target.Color);
                        Hud.ShowSubtitle(e.player, rig.Color, $"投票 → {e.target}", e.vote_speech);
                        if (ShowInner && !string.IsNullOrEmpty(e.inner)) Hud.ShowInner(rig, InnerText(e), e.self_undercover_prob);
                        float len = Len(e);
                        StartCoroutine(Line(e, rig, len, subtitle: true));
                        yield return Wait(len, overlapNext, 0.2f);
                        Hud.HideInner();
                        Stage.RestoreSpots();
                        break;
                    }

                    case "tally":
                        Hud.HideBubbles();
                        if (e.counts != null)
                            foreach (var kv in e.counts) Hud.SetCount(kv.Key, kv.Value);
                        Hud.HighlightTop(e.top);
                        yield return new WaitForSeconds(0.7f);
                        if (e.top != null && e.top.Count > 1)
                        {
                            Stage.Shake(0.08f);
                            StartCoroutine(Hud.Banner("平票！", string.Join(" vs ", e.top) + " 进入 PK", new Color(1f, 0.85f, 0.3f), 1.2f));
                            foreach (var n in e.top) Stage.Rigs[n].Emote("nervous", 2f);
                            yield return Host(e);
                        }
                        else if (e.top != null && e.top.Count == 1)
                        {
                            var r = Stage.Rigs[e.top[0]];
                            Stage.Focus(r, 0.12f);
                            r.Emote("surprised", 1.5f);
                            yield return Hud.Banner($"{e.top[0]} 被投出", $"{e.counts?[e.top[0]]} 票", new Color(1f, 0.85f, 0.3f), 0.8f);
                        }
                        Hud.HideVoteTags();
                        foreach (var r in Stage.Order) r.FaceHome();
                        break;

                    case "eliminated":
                    {
                        var r = Stage.Rigs[e.player];
                        Stage.Focus(r, 0.16f);
                        Stage.DimAllExcept(r);
                        StartCoroutine(Hud.Banner($"{e.player} 出局", e.is_undercover ? "是卧底！" : "不是卧底……", e.is_undercover ? new Color(1f, 0.4f, 0.5f) : new Color(0.6f, 0.9f, 1f), 1.6f));
                        StartCoroutine(Host(e));
                        yield return new WaitForSeconds(0.9f);
                        Stage.Shake(e.is_undercover ? 0.25f : 0.12f);
                        foreach (var o in Stage.Order)
                            if (o != r && !o.Eliminated) o.Emote(e.is_undercover ? "excited" : "surprised", 1.6f);
                        yield return r.Eliminate();
                        Hud.MarkOut(e.player);
                        yield return WaitVoices();
                        Stage.Focus(null);
                        Stage.RestoreSpots();
                        yield return new WaitForSeconds(Gap);
                        break;
                    }

                    case "no_elim":
                        StartCoroutine(Hud.Banner("无人出局", "平票僵持，进入下一轮", Color.white, 1.2f));
                        yield return Host(e);
                        break;

                    case "end":
                    {
                        Hud.ClearVotes();
                        Hud.HideBubbles();
                        var uc = Stage.Rigs.TryGetValue(ep.undercover, out var ur) ? ur : null;
                        if (uc && !uc.Eliminated) { Stage.Focus(uc, 0.16f); Stage.DimAllExcept(uc); uc.Emote("smug", 3f); }
                        Hud.RevealUndercover(ep);
                        bool civ = ep.winner == "civilians";
                        foreach (var o in Stage.Order)
                            if (!o.Eliminated && o != uc) o.Emote(civ ? "excited" : "angry", 3f);
                        StartCoroutine(Hud.Banner(civ ? "平民胜利" : "卧底胜利", $"卧底是 {ep.undercover}", civ ? new Color(0.6f, 0.9f, 1f) : new Color(1f, 0.4f, 0.5f), 2.2f));
                        yield return Host(e);
                        yield return new WaitForSeconds(1.2f);
                        Stage.Focus(null);
                        Stage.RestoreSpots();
                        Hud.HideSubtitle();
                        Hud.ShowEnd(ep);
                        break;
                    }
                }
            }
            yield return WaitVoices();
            Playing = false;
            Hud.ShowHint(true);
            Finished?.Invoke();
        }

        static string InnerText(GameEvent e) =>
            string.IsNullOrEmpty(e.guess_civ_word) ? e.inner : $"<color=#FFE08A>（猜平民词：{e.guess_civ_word}）</color>{e.inner}";

        // ------------------------------------------------------------------ lines
        float Len(GameEvent e)
        {
            if (e.Clip) return e.Clip.length;
            if (e.duration > 0) return e.duration;
            return Mathf.Max(1.0f, (e.Line ?? "").Length * CharTime);
        }

        /// <summary>Wait for a line: its full length (+after) — or, if the next line cuts in, only until the cut-in point.</summary>
        IEnumerator Wait(float len, float overlapNext, float after)
        {
            if (overlapNext > 0) yield return new WaitForSeconds(Mathf.Max(0.35f, len - overlapNext));
            else yield return new WaitForSeconds(len + after);
        }

        Voice FreeVoice()
        {
            foreach (var v in _voices) if (!v.src.isPlaying && v != _last) return v;
            foreach (var v in _voices) if (!v.src.isPlaying) return v;
            return _voices[0];
        }

        void DuckOthers(StandeeRig except)
        {
            foreach (var v in _voices)
                if (v.src.isPlaying && v.rig != except) StartCoroutine(Duck(v));
        }

        IEnumerator Duck(Voice v)
        {
            float from = v.src.volume;
            yield return Tween.Run(0.15f, t => { v.src.volume = Mathf.Lerp(from, 0.3f, t); v.duck = v.src.volume; });
        }

        IEnumerator Line(GameEvent e, StandeeRig rig, float len, bool subtitle)
        {
            var v = FreeVoice();
            v.src.Stop();
            v.src.volume = 1f;
            v.duck = 1f;
            if (v.rig && v.rig != rig) { v.rig.SetTalk(0); v.rig.SetSpeaking(false); }
            v.rig = rig;
            _last = v;
            if (rig)
            {
                rig.SetSpeaking(true);
                rig.Emote(e.emotion, Mathf.Min(len, 2.5f));
            }
            int token = 0;
            if (!subtitle && rig) token = Hud.ShowBubble(rig, rig ? Stage.Order.IndexOf(rig) : 0, e.Line, Tag(e));
            if (e.Clip) { v.src.clip = e.Clip; v.src.Play(); }
            float t = 0;
            while (t < len)
            {
                t += Time.deltaTime;
                if (subtitle) Hud.SetSubtitleProgress(t / (len * 0.85f));
                else Hud.BubbleProgress(rig, token, t / (len * 0.8f));
                yield return null;
            }
            if (subtitle) Hud.SetSubtitleProgress(1);
            else Hud.BubbleProgress(rig, token, 1);
            if (rig) { rig.SetTalk(0); rig.SetSpeaking(false); }
            if (v.rig == rig) v.rig = null;
            if (!subtitle)
            {
                yield return new WaitForSeconds(0.6f);
                Hud.HideBubble(rig, token);
            }
        }

        static string Tag(GameEvent e) => e.type == "interject" ? "插嘴" : e.type == "comeback" ? "反击" : e.type == "debate" ? "混战" : "";

        IEnumerator StepBackLater(StandeeRig rig, float delay)
        {
            yield return new WaitForSeconds(delay);
            rig.StepOut(false);
            Hud.HideInner();
        }

        IEnumerator WaitVoices()
        {
            while (true)
            {
                bool any = AudioListener.pause;
                foreach (var v in _voices) any |= v.src.isPlaying;
                if (!any) yield break;
                yield return null;
            }
        }

        IEnumerator Host(GameEvent e)
        {
            if (string.IsNullOrEmpty(e.host_text)) yield break;
            Hud.ShowSubtitle("主持人", new Color(1f, 0.82f, 0.2f), "", e.host_text);
            float len = Len(e);
            StartCoroutine(Line(e, null, len, subtitle: true));
            yield return new WaitForSeconds(len + 0.1f);
        }
    }
}
