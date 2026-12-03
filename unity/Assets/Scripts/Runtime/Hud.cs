using System.Collections;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace AgentParty
{
    /// <summary>Screen-space overlay for playback: top bar, nameplates, vote tags, subtitles, inner-voice bubble, banners.</summary>
    public class Hud : MonoBehaviour
    {
        public RectTransform Root;
        Stage _stage;

        // top bar
        TextMeshProUGUI _round, _words;
        GameObject _top;
        // subtitles
        RectTransform _subPanel;
        TextMeshProUGUI _subName, _subText, _subTag;
        Image _subChip;
        // inner voice
        RectTransform _inner;
        TextMeshProUGUI _innerHead, _innerText;
        // banner
        RectTransform _banner;
        TextMeshProUGUI _bannerText, _bannerSub;
        // end
        RectTransform _end;
        TextMeshProUGUI _hint;

        class Plate
        {
            public RectTransform root;
            public Image bg;
            public TextMeshProUGUI name, model, uc, count, voteTag;
            public RectTransform voteRt, ucRt, countRt;
            public CanvasGroup group;
        }

        readonly Dictionary<string, Plate> _plates = new Dictionary<string, Plate>();
        readonly List<LineRenderer> _arrows = new List<LineRenderer>();
        readonly Dictionary<string, int> _counts = new Dictionary<string, int>();

        public static Hud Create(Transform canvas, Stage stage)
        {
            var rt = UI.Rect("Hud", canvas).Anchor(Vector2.zero, Vector2.one);
            var h = rt.gameObject.AddComponent<Hud>();
            h.Root = rt;
            h._stage = stage;
            h.Build();
            return h;
        }

        void Build()
        {
            // --- top bar
            var top = UI.Panel(Root, "TopBar", new Color(0.08f, 0.03f, 0.15f, 0.72f));
            top.rectTransform.Anchor(new Vector2(0, 1), new Vector2(1, 1), new Vector2(24, -300), new Vector2(-24, -40));
            _top = top.gameObject;
            var logo = UI.Text(top.transform, "Logo", "<color=#FFD24A>AI</color> 谁是卧底", 46, Color.white, TextAlignmentOptions.TopLeft);
            logo.rectTransform.Anchor(Vector2.zero, Vector2.one, new Vector2(36, 0), new Vector2(-36, -26));
            _round = UI.Text(top.transform, "Round", "", 86, Color.white, TextAlignmentOptions.Top).Outline(new Color(0.5f, 0.1f, 0.5f), 0.18f);
            _round.rectTransform.Anchor(Vector2.zero, Vector2.one, new Vector2(0, 0), new Vector2(0, -60));
            _words = UI.Text(top.transform, "Words", "", 40, new Color(1, 1, 1, 0.92f), TextAlignmentOptions.Bottom);
            _words.rectTransform.Anchor(Vector2.zero, Vector2.one, new Vector2(20, 22), new Vector2(-20, 0));

            // --- subtitles
            var sp = UI.Panel(Root, "Subtitle", new Color(0.05f, 0.02f, 0.1f, 0.82f));
            _subPanel = sp.rectTransform;
            _subPanel.Place(new Vector2(0.5f, 0), new Vector2(1010, 300), new Vector2(0, 70), new Vector2(0.5f, 0));
            _subChip = UI.Panel(_subPanel, "NameChip", Color.white);
            _subChip.rectTransform.Place(new Vector2(0, 1), new Vector2(300, 78), new Vector2(34, 30), new Vector2(0, 0.5f));
            _subName = UI.Text(_subChip.transform, "Name", "", 46, new Color(0.08f, 0.04f, 0.12f));
            _subTag = UI.Text(_subPanel, "Tag", "", 34, new Color(1f, 0.85f, 0.3f), TextAlignmentOptions.TopRight);
            _subTag.rectTransform.Anchor(Vector2.zero, Vector2.one, new Vector2(0, 0), new Vector2(-34, -24));
            _subText = UI.Text(_subPanel, "Text", "", 54, Color.white, TextAlignmentOptions.Left).Outline(new Color(0, 0, 0, 0.9f), 0.15f);
            _subText.rectTransform.Anchor(Vector2.zero, Vector2.one, new Vector2(44, 30), new Vector2(-44, -82));
            _subText.lineSpacing = -6;
            _subPanel.gameObject.SetActive(false);

            // --- inner voice bubble
            var ib = UI.Panel(Root, "Inner", new Color(0.42f, 0.18f, 0.78f, 0.82f));
            _inner = ib.rectTransform;
            // fixed slot under the top bar so it never covers faces
            _inner.Place(new Vector2(0.5f, 1), new Vector2(1000, 200), new Vector2(0, -318), new Vector2(0.5f, 1));
            _innerHead = UI.Text(_inner, "Head", "", 30, new Color(1f, 0.86f, 1f), TextAlignmentOptions.TopLeft);
            _innerHead.rectTransform.Anchor(Vector2.zero, Vector2.one, new Vector2(26, 0), new Vector2(-26, -14));
            _innerText = UI.Text(_inner, "Text", "", 32, Color.white, TextAlignmentOptions.TopLeft);
            _innerText.rectTransform.Anchor(Vector2.zero, Vector2.one, new Vector2(26, 14), new Vector2(-26, -58));
            _innerText.fontStyle = FontStyles.Italic;
            _inner.gameObject.SetActive(false);

            // --- banner
            _banner = UI.Rect("Banner", Root).Place(new Vector2(0.5f, 0.66f), new Vector2(1060, 360));
            var bbg = UI.Panel(_banner, "BG", new Color(0, 0, 0, 0.45f));
            bbg.rectTransform.Anchor(Vector2.zero, Vector2.one, new Vector2(0, 30), new Vector2(0, -30));
            _bannerText = UI.Text(_banner, "Text", "", 118, Color.white).Outline(new Color(0.55f, 0.05f, 0.35f), 0.25f);
            _bannerText.rectTransform.Anchor(new Vector2(0, 0.4f), Vector2.one);
            _bannerSub = UI.Text(_banner, "Sub", "", 56, new Color(1f, 0.85f, 0.3f)).Outline(new Color(0, 0, 0, 0.8f), 0.2f);
            _bannerSub.rectTransform.Anchor(Vector2.zero, new Vector2(1, 0.45f));
            _banner.gameObject.SetActive(false);

            _hint = UI.Text(Root, "Hint", "空格 暂停　R 重播　I 心声　G 上帝视角　Esc 菜单", 28, new Color(1, 1, 1, 0.55f));
            _hint.rectTransform.Place(new Vector2(0.5f, 0), new Vector2(1000, 50), new Vector2(0, 40));
        }

        // ------------------------------------------------------------------ setup
        public void Setup(Episode ep, bool godView)
        {
            foreach (var p in _plates.Values)
            {
                Destroy(p.root.gameObject);
                Destroy(p.countRt.gameObject);
                Destroy(p.voteRt.gameObject);
            }
            _plates.Clear();
            foreach (var b in _bubbles.Values) if (b.rt) Destroy(b.rt.gameObject);
            _bubbles.Clear();
            ClearVotes();
            foreach (var pi in ep.players)
            {
                if (!_stage.Rigs.TryGetValue(pi.id, out var rig)) continue;
                var p = new Plate();
                var bg = UI.Panel(Root, "Plate " + pi.id, new Color(0.06f, 0.03f, 0.1f, 0.85f));
                p.bg = bg;
                p.root = bg.rectTransform;
                p.root.Place(new Vector2(0.5f, 0.5f), new Vector2(200, 104), Vector2.zero, new Vector2(0.5f, 1));
                p.group = bg.gameObject.AddComponent<CanvasGroup>();
                var f = bg.gameObject.AddComponent<UIFollow>();
                f.cam = _stage.Cam; f.target = rig.Feet; f.screenOffset = new Vector2(0, -14);
                var stripe = UI.Panel(p.root, "Stripe", rig.Color);
                stripe.rectTransform.Anchor(new Vector2(0, 1), new Vector2(1, 1), new Vector2(0, -10), Vector2.zero);
                p.name = UI.Text(p.root, "Name", pi.id, 40, Color.white, TextAlignmentOptions.Top);
                p.name.rectTransform.Anchor(Vector2.zero, Vector2.one, Vector2.zero, new Vector2(0, -14));
                p.name.textWrappingMode = TextWrappingModes.NoWrap;
                p.name.enableAutoSizing = true; p.name.fontSizeMin = 20; p.name.fontSizeMax = 40;
                p.model = UI.Text(p.root, "Model", $"<size=70%>{pi.ShortModel}</size>", 22, new Color(1, 1, 1, 0.7f), TextAlignmentOptions.Bottom);
                p.model.rectTransform.Anchor(Vector2.zero, Vector2.one, new Vector2(2, 6), new Vector2(-2, 0));
                p.model.lineSpacing = -20;

                var uc = UI.Panel(p.root, "UC", new Color(0.9f, 0.15f, 0.25f));
                p.ucRt = uc.rectTransform;
                p.ucRt.Place(new Vector2(0.5f, 0), new Vector2(150, 46), new Vector2(0, -26), new Vector2(0.5f, 1));
                p.uc = UI.Text(uc.transform, "T", "卧底", 30, Color.white);
                p.ucRt.gameObject.SetActive(godView && pi.id == ep.undercover);
                var wordChip = UI.Text(p.root, "Word", "", 26, new Color(1f, 0.9f, 0.5f), TextAlignmentOptions.Bottom);
                wordChip.rectTransform.Anchor(new Vector2(0, 0), new Vector2(1, 0), new Vector2(-20, -74), new Vector2(20, -30));
                wordChip.text = godView ? $"词：{pi.word}" : "";
                if (godView && pi.id == ep.undercover) wordChip.rectTransform.anchoredPosition += new Vector2(0, -44);

                var cnt = UI.Panel(Root, "Count " + pi.id, new Color(1f, 0.82f, 0.2f));
                p.countRt = cnt.rectTransform;
                p.countRt.Place(new Vector2(0.5f, 0.5f), new Vector2(116, 66), Vector2.zero);
                var cf = cnt.gameObject.AddComponent<UIFollow>();
                cf.cam = _stage.Cam; cf.target = rig.Head; cf.screenOffset = new Vector2(0, 40);
                p.count = UI.Text(cnt.transform, "T", "", 40, new Color(0.15f, 0.05f, 0.1f));
                p.countRt.gameObject.SetActive(false);

                var vt = UI.Panel(Root, "Vote " + pi.id, new Color(0.1f, 0.05f, 0.18f, 0.92f));
                p.voteRt = vt.rectTransform;
                p.voteRt.Place(new Vector2(0.5f, 0.5f), new Vector2(200, 60), Vector2.zero);
                var vf = vt.gameObject.AddComponent<UIFollow>();
                vf.cam = _stage.Cam; vf.target = rig.Head; vf.screenOffset = new Vector2(0, -20);
                p.voteTag = UI.Text(vt.transform, "T", "", 30, Color.white);
                p.voteRt.gameObject.SetActive(false);
                _plates[pi.id] = p;
            }
            _top.SetActive(true);
            _round.text = "";
            _words.text = godView ? $"平民词 <color=#7FE3FF>{ep.civ_word}</color>　·　卧底词 <color=#FF6B8A>{ep.uc_word}</color>" : "<color=#BBBBBB>你能看出谁是卧底吗？</color>";
            _subPanel.gameObject.SetActive(false);
            _inner.gameObject.SetActive(false);
            _banner.gameObject.SetActive(false);
            if (_end) Destroy(_end.gameObject);
            // dialogue layers above nameplates / vote tags
            _subPanel.SetAsLastSibling();
            _inner.SetAsLastSibling();
            _banner.SetAsLastSibling();
            _hint.transform.SetAsLastSibling();
            ShowHint(true);
        }

        public void ShowHint(bool on) => _hint.gameObject.SetActive(on);

        public void SetRound(int r) => _round.text = $"第 {r} 轮";

        // ------------------------------------------------------------------ subtitles
        public void ShowSubtitle(string who, Color c, string tag, string text)
        {
            _subPanel.gameObject.SetActive(true);
            _subChip.color = c;
            _subName.text = who;
            _subTag.text = tag;
            _subText.text = text;
            _subText.maxVisibleCharacters = 0;
            StartCoroutine(Pop(_subPanel, 0.18f));
        }

        public void SetSubtitleProgress(float t)
        {
            _subText.maxVisibleCharacters = Mathf.CeilToInt(_subText.textInfo.characterCount * Mathf.Clamp01(t)) + (t >= 1 ? 999 : 0);
        }

        public void HideSubtitle() => _subPanel.gameObject.SetActive(false);

        // ------------------------------------------------------------------ inner voice
        public void ShowInner(StandeeRig rig, string text, int ucProb)
        {
            _innerHead.text = $"<b><color=#{ColorUtility.ToHtmlStringRGB(rig.Color)}>{rig.Id}</color> 的心声</b>　<size=80%>自觉卧底概率 {ucProb}%</size>";
            _innerText.text = text;
            _innerText.ForceMeshUpdate();
            float h = Mathf.Clamp(_innerText.preferredHeight + 80, 130, 300);
            _inner.sizeDelta = new Vector2(1000, h);
            _inner.gameObject.SetActive(true);
            StartCoroutine(Pop(_inner, 0.22f));
        }

        public void HideInner() => _inner.gameObject.SetActive(false);

        // ------------------------------------------------------------------ chatter bubbles (overlapping talk)
        class Bubble
        {
            public RectTransform rt;
            public TextMeshProUGUI text, name;
            public Image chip;
            public int token;
        }

        readonly Dictionary<string, Bubble> _bubbles = new Dictionary<string, Bubble>();

        Bubble GetBubble(StandeeRig rig, int slot)
        {
            if (_bubbles.TryGetValue(rig.Id, out var b) && b.rt) return b;
            b = new Bubble();
            var bg = UI.Panel(Root, "Bubble " + rig.Id, new Color(1f, 0.98f, 0.93f, 0.97f));
            b.rt = bg.rectTransform;
            b.rt.Place(new Vector2(0.5f, 0.5f), new Vector2(420, 150), Vector2.zero, new Vector2(0.5f, 0));
            var f = bg.gameObject.AddComponent<UIFollow>();
            f.cam = _stage.Cam;
            f.target = rig.Head;
            f.screenOffset = new Vector2(0, 30 + (slot % 3) * 135);
            f.clampHalfWidth = 210;
            var border = UI.Panel(b.rt, "Border", rig.Color);
            border.rectTransform.Anchor(new Vector2(0, 0), new Vector2(0, 1), Vector2.zero, new Vector2(12, 0));
            b.chip = UI.Panel(b.rt, "Chip", rig.Color);
            b.chip.rectTransform.Place(new Vector2(0, 1), new Vector2(150, 48), new Vector2(18, 10), new Vector2(0, 0.5f));
            b.name = UI.Text(b.chip.transform, "N", rig.Id, 30, new Color(0.08f, 0.04f, 0.12f));
            b.text = UI.Text(b.rt, "T", "", 36, new Color(0.1f, 0.05f, 0.15f), TextAlignmentOptions.Left);
            b.text.rectTransform.Anchor(Vector2.zero, Vector2.one, new Vector2(30, 14), new Vector2(-18, -26));
            b.text.lineSpacing = -10;
            _bubbles[rig.Id] = b;
            _subPanel.SetAsLastSibling();
            _inner.SetAsLastSibling();
            _banner.SetAsLastSibling();
            return b;
        }

        /// <summary>Shows a comic bubble over a contestant; returns a token for progress / hide.</summary>
        public int ShowBubble(StandeeRig rig, int slot, string text, string tag)
        {
            var b = GetBubble(rig, slot);
            b.token++;
            b.text.text = text;
            b.name.text = string.IsNullOrEmpty(tag) ? rig.Id : $"{rig.Id} <size=75%>{tag}</size>";
            b.text.ForceMeshUpdate();
            float w = Mathf.Clamp(b.text.preferredWidth + 60, 260, 440);
            b.rt.sizeDelta = new Vector2(w, 150);
            b.text.ForceMeshUpdate();
            float h = Mathf.Clamp(b.text.preferredHeight + 50, 110, 260);
            b.rt.sizeDelta = new Vector2(w, h);
            b.rt.GetComponent<UIFollow>().clampHalfWidth = w / 2;
            b.text.maxVisibleCharacters = 0;
            b.rt.gameObject.SetActive(true);
            b.rt.SetAsLastSibling();
            _banner.SetAsLastSibling();
            StartCoroutine(Pop(b.rt, 0.2f));
            return b.token;
        }

        public void BubbleProgress(StandeeRig rig, int token, float t)
        {
            if (!_bubbles.TryGetValue(rig.Id, out var b) || b.token != token) return;
            b.text.maxVisibleCharacters = t >= 1 ? 9999 : Mathf.CeilToInt(b.text.textInfo.characterCount * Mathf.Clamp01(t));
        }

        public void HideBubble(StandeeRig rig, int token)
        {
            if (_bubbles.TryGetValue(rig.Id, out var b) && b.token == token && b.rt) b.rt.gameObject.SetActive(false);
        }

        public void HideBubbles()
        {
            foreach (var b in _bubbles.Values) if (b.rt) b.rt.gameObject.SetActive(false);
        }

        // ------------------------------------------------------------------ banner
        public IEnumerator Banner(string text, string sub, Color subColor, float hold)
        {
            _banner.gameObject.SetActive(true);
            _bannerText.text = text;
            _bannerSub.text = sub ?? "";
            _bannerSub.color = subColor;
            yield return Tween.Run(0.35f, t => _banner.localScale = Vector3.one * Mathf.LerpUnclamped(0.3f, 1f, Tween.EaseOutBack(t)));
            yield return new WaitForSeconds(hold);
            yield return Tween.Run(0.2f, t => _banner.localScale = Vector3.one * (1 - t));
            _banner.gameObject.SetActive(false);
        }

        static IEnumerator Pop(RectTransform rt, float dur)
        {
            yield return Tween.Run(dur, t => rt.localScale = Vector3.one * Mathf.LerpUnclamped(0.6f, 1f, Tween.EaseOutBack(t)));
        }

        // ------------------------------------------------------------------ votes
        public void ClearVotes()
        {
            foreach (var a in _arrows) if (a) Destroy(a.gameObject);
            _arrows.Clear();
            _counts.Clear();
            foreach (var p in _plates.Values)
            {
                p.voteRt.gameObject.SetActive(false);
                p.countRt.gameObject.SetActive(false);
            }
        }

        public void ShowVote(string voter, string target, Color targetColor)
        {
            if (!_plates.TryGetValue(voter, out var p)) return;
            p.voteRt.gameObject.SetActive(true);
            p.voteTag.text = $"投 <color=#{ColorUtility.ToHtmlStringRGB(targetColor)}>{target}</color>";
            StartCoroutine(Pop(p.voteRt, 0.25f));
            _counts.TryGetValue(target, out var n);
            SetCount(target, n + 1);
            var from = _stage.Rigs[voter].Head.position;
            var to = _stage.Rigs[target].Head.position;
            StartCoroutine(Arrow(from, to, targetColor));
        }

        public void SetCount(string id, int n)
        {
            _counts[id] = n;
            if (!_plates.TryGetValue(id, out var p)) return;
            p.countRt.gameObject.SetActive(n > 0);
            p.count.text = $"{n}票";
            StartCoroutine(Pop(p.countRt, 0.25f));
        }

        public void HighlightTop(IList<string> top)
        {
            foreach (var kv in _plates)
                kv.Value.countRt.GetComponent<Image>().color = top.Contains(kv.Key) ? new Color(1f, 0.3f, 0.35f) : new Color(1f, 0.82f, 0.2f);
        }

        public void HideVoteTags()
        {
            foreach (var p in _plates.Values) p.voteRt.gameObject.SetActive(false);
            foreach (var a in _arrows) if (a) Destroy(a.gameObject);
            _arrows.Clear();
        }

        IEnumerator Arrow(Vector3 from, Vector3 to, Color c)
        {
            var go = new GameObject("Arrow");
            go.transform.SetParent(_stage.transform, false);
            var lr = go.AddComponent<LineRenderer>();
            lr.material = new Material(Mats.LineBase);
            lr.material.SetColor("_BaseColor", c * 1.8f);
            lr.startColor = lr.endColor = Color.white;
            lr.widthCurve = new AnimationCurve(new Keyframe(0, 0.03f), new Keyframe(0.85f, 0.07f), new Keyframe(0.86f, 0.2f), new Keyframe(1f, 0f));
            lr.numCapVertices = 4;
            lr.useWorldSpace = true;
            _arrows.Add(lr);
            const int n = 24;
            var mid = (from + to) / 2 + Vector3.up * (0.6f + Vector3.Distance(from, to) * 0.18f) + Vector3.back * 0.6f;
            to += Vector3.up * 0.05f;
            yield return Tween.Run(0.4f, t =>
            {
                if (!lr) return;
                float e = Tween.EaseOutCubic(t);
                lr.positionCount = n;
                for (int i = 0; i < n; i++)
                {
                    float u = i / (n - 1f) * e;
                    lr.SetPosition(i, (1 - u) * (1 - u) * from + 2 * (1 - u) * u * mid + u * u * to);
                }
            });
        }

        // ------------------------------------------------------------------ elimination / end
        public void MarkOut(string id)
        {
            if (!_plates.TryGetValue(id, out var p)) return;
            p.group.alpha = 0.45f;
            p.name.text = $"<s>{id}</s>";
            p.countRt.gameObject.SetActive(false);
            p.voteRt.gameObject.SetActive(false);
        }

        public void RevealUndercover(Episode ep)
        {
            foreach (var kv in _plates)
            {
                kv.Value.ucRt.gameObject.SetActive(kv.Key == ep.undercover);
                if (kv.Key == ep.undercover) StartCoroutine(Pop(kv.Value.ucRt, 0.3f));
            }
            _words.text = $"平民词 <color=#7FE3FF>{ep.civ_word}</color>　·　卧底词 <color=#FF6B8A>{ep.uc_word}</color>";
        }

        public void ShowEnd(Episode ep)
        {
            var bg = UI.Panel(Root, "End", new Color(0.07f, 0.03f, 0.13f, 0.9f));
            _end = bg.rectTransform;
            _end.Place(new Vector2(0.5f, 0.5f), new Vector2(980, 1000), new Vector2(0, 160));
            bool civ = ep.winner == "civilians";
            var head = UI.Text(_end, "Win", civ ? "平民胜利！" : "卧底胜利！", 100, civ ? new Color(0.5f, 0.9f, 1f) : new Color(1f, 0.4f, 0.5f)).Outline(Color.black, 0.2f);
            head.rectTransform.Anchor(new Vector2(0, 1), new Vector2(1, 1), new Vector2(0, -150), new Vector2(0, -30));
            var who = UI.Text(_end, "Who", $"卧底是 <color=#FF6B8A>{ep.undercover}</color>（{ep.Player(ep.undercover)?.brand}）\n平民词「{ep.civ_word}」 · 卧底词「{ep.uc_word}」", 40, Color.white);
            who.rectTransform.Anchor(new Vector2(0, 1), new Vector2(1, 1), new Vector2(30, -290), new Vector2(-30, -160));
            var sb = new System.Text.StringBuilder();
            var c = ep.commentary;
            if (c != null)
            {
                sb.Append($"<size=120%><color=#FFD24A>{c.title}</color></size>\n\n");
                if (c.highlights != null)
                    foreach (var h in c.highlights)
                        sb.Append($"<color=#FFD24A>★ {h.title}</color>  <size=85%><color=#BBBBBB>第{h.round}轮 · {h.player}</color></size>\n{h.text}\n\n");
                sb.Append($"<size=85%><color=#DDDDDD>{c.summary}</color></size>");
            }
            var body = UI.Text(_end, "Body", sb.ToString(), 38, Color.white, TextAlignmentOptions.TopLeft);
            body.rectTransform.Anchor(Vector2.zero, Vector2.one, new Vector2(50, 40), new Vector2(-50, -310));
            StartCoroutine(Pop(_end, 0.35f));
        }

        public void HideAll()
        {
            HideBubbles();
            _subPanel.gameObject.SetActive(false);
            _inner.gameObject.SetActive(false);
            _banner.gameObject.SetActive(false);
            if (_end) Destroy(_end.gameObject);
        }
    }
}
