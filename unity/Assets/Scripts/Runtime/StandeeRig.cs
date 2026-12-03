using System.Collections;
using TMPro;
using UnityEngine;

namespace AgentParty
{
    /// <summary>
    /// A 2D contestant: baked standee sprites (Resources/Sprites/&lt;id&gt;/front|turn|down|up) animated procedurally —
    /// squash &amp; stretch with the voice, hops, shakes, turning toward whoever they address, emotes, and getting launched off stage.
    /// </summary>
    public class StandeeRig : MonoBehaviour
    {
        public string Id;
        public Color Color;
        public Transform Head, Feet;
        public bool Eliminated;

        public const float Height = 2.6f;          // world height of a standee
        public const float SpotIdle = 0.86f, SpotTalk = 1f, SpotDim = 0.5f;

        SpriteRenderer _body, _shadow, _beam;
        Transform _pivot;                            // squash/rotation pivot at the feet
        Sprite _front, _turn, _down, _up;
        TextMeshPro _emote;
        Camera _cam;

        Vector3 _home;
        float _amp, _ampTarget, _step, _stepTarget, _light = SpotIdle, _lightTarget = SpotIdle;
        int _face;                                   // -1 left, 0 front, +1 right
        float _lean;
        string _emotion = "calm";
        float _emotionUntil, _emoteAge = 99f;
        float _hop;                                  // impulse
        float _hopVel;
        float _gray;
        bool _speaking;
        float _seed;

        static Material _spriteMat;
        static Material SpriteMat => _spriteMat ? _spriteMat : (_spriteMat = Resources.Load<Material>("Materials/Sprite"));

        // ------------------------------------------------------------------ build
        public static StandeeRig Build(string id, Transform parent, Camera cam, string art = null)
        {
            art = string.IsNullOrEmpty(art) ? id : art;
            var go = new GameObject("Standee " + id);
            go.transform.SetParent(parent, false);
            var r = go.AddComponent<StandeeRig>();
            r.Id = id;
            r._cam = cam;
            r.Color = CharacterLibrary.ColorOf(art);
            r._front = Resources.Load<Sprite>($"Sprites/{art}/front");
            r._turn = Resources.Load<Sprite>($"Sprites/{art}/turn") ?? r._front;
            r._down = Resources.Load<Sprite>($"Sprites/{art}/down") ?? r._front;
            r._up = Resources.Load<Sprite>($"Sprites/{art}/up") ?? r._front;
            if (!r._front) r._front = r._turn = r._down = r._up = Fallback(r.Color);

            r._beam = MakeSprite("Beam", go.transform, BeamSprite, new Color(1f, 0.95f, 0.8f, 0f), -2);
            r._beam.transform.localPosition = new Vector3(0, 0, 0.3f);
            r._beam.transform.localScale = new Vector3(2.4f, 6.5f, 1);
            r._shadow = MakeSprite("Shadow", go.transform, Ellipse, new Color(0, 0, 0, 0.45f), -1);
            r._shadow.transform.localScale = new Vector3(1.5f, 0.32f, 1);
            r._pivot = new GameObject("Pivot").transform;
            r._pivot.SetParent(go.transform, false);
            r._body = MakeSprite("Body", r._pivot, r._front, Color.white, 0);

            r.Head = new GameObject("Head").transform;
            r.Head.SetParent(r._pivot, false);
            r.Head.localPosition = new Vector3(0, Height * 0.92f, 0);
            r.Feet = new GameObject("Feet").transform;
            r.Feet.SetParent(go.transform, false);

            var emoteGo = new GameObject("Emote");
            emoteGo.transform.SetParent(r._pivot, false);
            emoteGo.transform.localPosition = new Vector3(0.55f, Height * 0.95f, -0.05f);
            r._emote = emoteGo.AddComponent<TextMeshPro>();
            r._emote.font = UI.Font;
            r._emote.fontSize = 6;
            r._emote.alignment = TextAlignmentOptions.Center;
            r._emote.rectTransform.sizeDelta = new Vector2(3, 1);
            r._emote.text = "";
            r._emote.sortingOrder = 50;
            r._emote.outlineWidth = 0.25f;
            r._emote.outlineColor = new Color32(30, 10, 30, 255);
            r._seed = Random.value * 10f;
            return r;
        }

        static SpriteRenderer MakeSprite(string name, Transform parent, Sprite s, Color c, int order)
        {
            var g = new GameObject(name);
            g.transform.SetParent(parent, false);
            var sr = g.AddComponent<SpriteRenderer>();
            sr.sprite = s;
            sr.color = c;
            sr.sortingOrder = order;
            if (SpriteMat) sr.sharedMaterial = SpriteMat;
            return sr;
        }

        public void Init(Vector3 home, int order)
        {
            _home = home;
            transform.position = home;
            SetOrder(order);
        }

        public void SetOrder(int baseOrder)
        {
            _beam.sortingOrder = baseOrder * 10 - 3;
            _shadow.sortingOrder = baseOrder * 10 - 2;
            _body.sortingOrder = baseOrder * 10;
        }

        // ------------------------------------------------------------------ control (same surface the player uses)
        public void SetTalk(float amp) => _ampTarget = amp;
        public void SetSpeaking(bool on) { _speaking = on; if (on) _hopVel += 1.2f; }
        public void StepOut(bool on) { _stepTarget = on ? 1f : 0f; SetOrder(on ? 20 : _baseOrder); }
        public void SetSpot(float v) => _lightTarget = v;
        public void FaceHome() { _face = 0; }
        public void LookPupils(Vector3 _) { }

        int _baseOrder;
        public void SetBaseOrder(int o) { _baseOrder = o; SetOrder(o); }

        public void FaceTowards(Vector3 world)
        {
            float dx = world.x - transform.position.x;
            _face = Mathf.Abs(dx) < 0.05f ? 0 : (dx > 0 ? 1 : -1);
        }

        public void Emote(string emotion, float seconds = 2.2f)
        {
            if (string.IsNullOrEmpty(emotion) || emotion == "calm") return;
            _emotion = emotion;
            _emotionUntil = Time.time + seconds;
            _emoteAge = 0;
            switch (emotion)
            {
                case "angry": _emote.text = "<color=#FF3B3B>怒!!</color>"; break;
                case "surprised": _emote.text = "<color=#FFE14A>?!</color>"; _hopVel += 4.5f; break;
                case "nervous": _emote.text = "<color=#7FD3FF>慌…</color>"; break;
                case "smug": _emote.text = "<color=#FFB0F0>嘿嘿</color>"; break;
                case "excited": _emote.text = "<color=#7CFF9A>耶!</color>"; _hopVel += 3f; break;
                default: _emote.text = ""; break;
            }
        }

        public void SetGray(float t) => _gray = t;

        public IEnumerator Eliminate()
        {
            Eliminated = true;
            _speaking = false;
            _ampTarget = 0;
            _emote.text = "<color=#FFFFFF>啊——</color>";
            _emoteAge = 0;
            _emotionUntil = Time.time + 3f;
            yield return Tween.Run(0.45f, t => { _gray = t; _pivot.localScale = new Vector3(1 + 0.25f * t, 1 - 0.3f * t, 1); });
            float dir = transform.position.x >= 0 ? 1f : -1f;
            if (Mathf.Abs(transform.position.x) < 0.1f) dir = Random.value < 0.5f ? -1 : 1;
            var start = transform.position;
            var v = new Vector3(dir * Random.Range(5f, 7f), Random.Range(10f, 12f), 0);
            float spin = -dir * Random.Range(540f, 900f);
            _beam.color = Color.clear;
            _shadow.color = Color.clear;
            float time = 0;
            while (time < 1.6f)
            {
                time += Time.deltaTime;
                var p = start + v * time + Vector3.down * (9f * time * time);
                transform.position = p;
                _pivot.localRotation = Quaternion.Euler(0, 0, spin * time);
                _pivot.localScale = Vector3.one * (1 + time * 0.6f);
                yield return null;
            }
            _pivot.gameObject.SetActive(false);
        }

        // ------------------------------------------------------------------ animation
        void Update()
        {
            float dt = Time.deltaTime;
            float t = Time.time + _seed;
            if (_cam) transform.rotation = _cam.transform.rotation;   // billboard
            if (Eliminated) { Tint(); return; }

            _amp = Mathf.Lerp(_amp, _ampTarget, 1 - Mathf.Exp(-dt * 20f));
            _step = Mathf.Lerp(_step, _stepTarget, 1 - Mathf.Exp(-dt * 7f));
            _light = Mathf.Lerp(_light, _lightTarget, 1 - Mathf.Exp(-dt * 8f));
            _lean = Mathf.Lerp(_lean, _face * 7f, 1 - Mathf.Exp(-dt * 8f));

            // hop physics
            _hopVel -= dt * 30f;
            _hop = Mathf.Max(0, _hop + _hopVel * dt);
            if (_hop <= 0 && _hopVel < 0) _hopVel = 0;

            bool emoting = Time.time < _emotionUntil;
            string emo = emoting ? _emotion : "calm";
            float shake = 0, tremble = 0, sway = 0;
            switch (emo)
            {
                case "angry": shake = 0.05f; break;
                case "nervous": tremble = 0.02f; break;
                case "smug": sway = 4f; break;
                case "excited": if (_hop <= 0.001f && _hopVel == 0) _hopVel = 3.2f; break;
            }

            // sprite variant
            Sprite s = _front;
            if (_face != 0) s = _turn;
            else if (emo == "nervous") s = _down;
            else if (emo == "smug" || emo == "surprised" || (_speaking && _amp > 0.55f)) s = _up;
            _body.sprite = s;
            _body.flipX = _face < 0;

            float a = _amp;
            float breathe = Mathf.Sin(t * 2.3f) * 0.015f;
            float sy = 1 + a * 0.18f + breathe - (_hopVel < 0 && _hop < 0.05f ? 0.06f : 0);
            float sx = 1 - a * 0.09f - breathe * 0.6f;
            float scale = 1 + _step * 0.16f + (_speaking ? 0.04f : 0);
            float rot = Mathf.Sin(t * 13f) * 6f * a + _lean * (_face != 0 ? 1 : 0) + Mathf.Sin(t * 1.7f) * sway;
            var jitter = new Vector3(Mathf.Sin(t * 61f) * shake + Mathf.Sin(t * 47f) * tremble, Mathf.Abs(Mathf.Sin(t * 9f)) * a * 0.12f, 0);

            transform.position = _home + new Vector3(0, -_step * 0.35f, -_step * 0.5f);
            _pivot.localPosition = jitter + new Vector3(0, _hop * 0.45f, 0);
            _pivot.localScale = new Vector3(sx * scale, sy * scale, 1);
            _pivot.localRotation = Quaternion.Euler(0, 0, -rot);

            _shadow.transform.localScale = new Vector3(1.5f * scale * (1 - _hop * 0.25f), 0.32f, 1);
            Tint();

            // emote pop
            _emoteAge += dt;
            float pop = _emoteAge < 0.25f ? Tween.EaseOutBack(_emoteAge / 0.25f) : 1f;
            _emote.transform.localScale = Vector3.one * (emoting ? pop : Mathf.Max(0, 1 - (Time.time - _emotionUntil) * 5f));
            if (!emoting && Time.time - _emotionUntil > 0.3f) _emote.text = "";
        }

        void Tint()
        {
            var c = Color.Lerp(new Color(0.25f, 0.22f, 0.32f), Color.white, _light);
            float l = 0.55f;
            c = Color.Lerp(c, new Color(l, l, l) * 0.7f, _gray);
            if (Time.time < _emotionUntil && _emotion == "angry") c = Color.Lerp(c, new Color(1f, 0.55f, 0.5f), 0.35f + Mathf.Sin(Time.time * 18f) * 0.15f);
            _body.color = c;
            _beam.color = new Color(1f, 0.95f, 0.8f, Mathf.Clamp01((_light - 0.88f) * 3.5f) * 0.35f * (1 - _gray));
        }

        // ------------------------------------------------------------------ generated sprites
        static Sprite _ellipse, _beamSprite;

        static Sprite Ellipse
        {
            get
            {
                if (_ellipse) return _ellipse;
                const int S = 128;
                var t = new Texture2D(S, S, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp };
                for (int y = 0; y < S; y++)
                for (int x = 0; x < S; x++)
                {
                    float dx = (x + 0.5f) / S * 2 - 1, dy = (y + 0.5f) / S * 2 - 1;
                    float d = Mathf.Sqrt(dx * dx + dy * dy);
                    t.SetPixel(x, y, new Color(1, 1, 1, Mathf.Clamp01(1 - d) * Mathf.Clamp01(1 - d) * 1.6f));
                }
                t.Apply();
                return _ellipse = Sprite.Create(t, new Rect(0, 0, S, S), new Vector2(0.5f, 0.5f), S);
            }
        }

        static Sprite BeamSprite
        {
            get
            {
                if (_beamSprite) return _beamSprite;
                const int W = 64, H = 256;
                var t = new Texture2D(W, H, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp };
                for (int y = 0; y < H; y++)
                for (int x = 0; x < W; x++)
                {
                    float v = (y + 0.5f) / H;                // 0 bottom .. 1 top
                    float half = Mathf.Lerp(0.5f, 0.08f, v);  // cone narrows upward
                    float dx = Mathf.Abs((x + 0.5f) / W - 0.5f);
                    float edge = Mathf.Clamp01((half - dx) / (half * 0.6f));
                    t.SetPixel(x, y, new Color(1, 1, 1, edge * Mathf.Lerp(1f, 0.25f, v)));
                }
                t.Apply();
                return _beamSprite = Sprite.Create(t, new Rect(0, 0, W, H), new Vector2(0.5f, 0f), W);
            }
        }

        static Sprite Fallback(Color c)
        {
            const int S = 256;
            var t = new Texture2D(S, S, TextureFormat.RGBA32, false);
            for (int y = 0; y < S; y++)
            for (int x = 0; x < S; x++)
            {
                float dx = (x + 0.5f) / S * 2 - 1, dy = (y + 0.5f) / S * 2 - 1;
                float d = dx * dx * 1.6f + dy * dy;
                t.SetPixel(x, y, d < 0.95f ? c : Color.clear);
            }
            t.Apply();
            return Sprite.Create(t, new Rect(0, 0, S, S), new Vector2(0.5f, 0f), S / Height);
        }
    }
}
