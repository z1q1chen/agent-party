using System;
using System.Collections;
using TMPro;
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.UI;

namespace AgentParty
{
    /// <summary>Materials loaded from Resources/Materials (created by the editor setup so URP keeps their shaders in builds).</summary>
    public static class Mats
    {
        static Material _lit, _litEmissive, _unlit, _line;
        public static Material LitBase => _lit ? _lit : (_lit = Resources.Load<Material>("Materials/Lit"));
        public static Material EmissiveBase => _litEmissive ? _litEmissive : (_litEmissive = Resources.Load<Material>("Materials/LitEmissive"));
        public static Material UnlitBase => _unlit ? _unlit : (_unlit = Resources.Load<Material>("Materials/Unlit"));
        public static Material LineBase => _line ? _line : (_line = Resources.Load<Material>("Materials/Line"));

        public static Material Lit(Color c, float smooth = 0.4f, float metal = 0f)
        {
            var m = new Material(LitBase);
            m.SetColor("_BaseColor", c);
            m.SetFloat("_Smoothness", smooth);
            m.SetFloat("_Metallic", metal);
            return m;
        }

        public static Material Emissive(Color c, float intensity)
        {
            var m = new Material(EmissiveBase);
            m.SetColor("_BaseColor", c);
            m.SetColor("_EmissionColor", c * intensity);
            return m;
        }

        public static Material Unlit(Color c)
        {
            var m = new Material(UnlitBase);
            m.SetColor("_BaseColor", c);
            return m;
        }
    }

    /// <summary>Runtime uGUI + TextMeshPro builders.</summary>
    public static class UI
    {
        static TMP_FontAsset _font;
        public static TMP_FontAsset Font => _font ? _font : (_font = Resources.Load<TMP_FontAsset>("Fonts/AgentPartySC SDF"));

        static Sprite _round, _circle;

        public static Sprite Round
        {
            get
            {
                if (_round) return _round;
                const int s = 64, r = 28;
                var t = new Texture2D(s, s, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp };
                for (int y = 0; y < s; y++)
                for (int x = 0; x < s; x++)
                {
                    float dx = Mathf.Max(0, Mathf.Max(r - x, x - (s - 1 - r)));
                    float dy = Mathf.Max(0, Mathf.Max(r - y, y - (s - 1 - r)));
                    float d = Mathf.Sqrt(dx * dx + dy * dy);
                    t.SetPixel(x, y, new Color(1, 1, 1, Mathf.Clamp01(r - d + 0.5f)));
                }
                t.Apply();
                return _round = Sprite.Create(t, new Rect(0, 0, s, s), new Vector2(0.5f, 0.5f), 100, 0, SpriteMeshType.FullRect, new Vector4(r + 2, r + 2, r + 2, r + 2));
            }
        }

        public static Sprite Circle
        {
            get
            {
                if (_circle) return _circle;
                const int s = 512;
                var t = new Texture2D(s, s, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp };
                float c = (s - 1) / 2f;
                for (int y = 0; y < s; y++)
                for (int x = 0; x < s; x++)
                {
                    float d = Mathf.Sqrt((x - c) * (x - c) + (y - c) * (y - c));
                    t.SetPixel(x, y, new Color(1, 1, 1, Mathf.Clamp01(c - d)));
                }
                t.Apply();
                return _circle = Sprite.Create(t, new Rect(0, 0, s, s), new Vector2(0.5f, 0.5f), 100);
            }
        }

        public static RectTransform Rect(string name, Transform parent)
        {
            var go = new GameObject(name, typeof(RectTransform));
            go.transform.SetParent(parent, false);
            return (RectTransform)go.transform;
        }

        public static RectTransform Anchor(this RectTransform rt, Vector2 min, Vector2 max, Vector2 offMin = default, Vector2 offMax = default)
        {
            rt.anchorMin = min; rt.anchorMax = max; rt.offsetMin = offMin; rt.offsetMax = offMax;
            return rt;
        }

        public static RectTransform Place(this RectTransform rt, Vector2 anchor, Vector2 size, Vector2 pos = default, Vector2? pivot = null)
        {
            rt.anchorMin = rt.anchorMax = anchor;
            rt.pivot = pivot ?? new Vector2(0.5f, 0.5f);
            rt.sizeDelta = size;
            rt.anchoredPosition = pos;
            return rt;
        }

        public static Image Panel(Transform parent, string name, Color c, Sprite sprite = null)
        {
            var rt = Rect(name, parent);
            var img = rt.gameObject.AddComponent<Image>();
            img.sprite = sprite ? sprite : Round;
            img.type = Image.Type.Sliced;
            img.color = c;
            img.raycastTarget = false;
            return img;
        }

        public static TextMeshProUGUI Text(Transform parent, string name, string text, float size, Color c,
            TextAlignmentOptions align = TextAlignmentOptions.Center)
        {
            var rt = Rect(name, parent);
            var t = rt.gameObject.AddComponent<TextMeshProUGUI>();
            t.font = Font;
            t.text = text;
            t.fontSize = size;
            t.color = c;
            t.alignment = align;
            t.textWrappingMode = TextWrappingModes.Normal;
            t.raycastTarget = false;
            t.overflowMode = TextOverflowModes.Overflow;
            rt.Anchor(Vector2.zero, Vector2.one);
            return t;
        }

        public static TextMeshProUGUI Outline(this TextMeshProUGUI t, Color c, float w = 0.2f)
        {
            t.fontMaterial.EnableKeyword("OUTLINE_ON");
            t.outlineColor = c;
            t.outlineWidth = w;
            return t;
        }

        public static Button Button(Transform parent, string label, UnityAction onClick, Color bg, float fontSize = 44)
        {
            var img = Panel(parent, "Btn " + label, bg);
            img.raycastTarget = true;
            var b = img.gameObject.AddComponent<Button>();
            var colors = b.colors;
            colors.highlightedColor = new Color(1.15f, 1.15f, 1.15f);
            colors.pressedColor = new Color(0.8f, 0.8f, 0.8f);
            b.colors = colors;
            b.onClick.AddListener(onClick);
            Text(img.transform, "Label", label, fontSize, Color.white);
            return b;
        }

        public static Toggle Toggle(Transform parent, string label, bool on, Action<bool> changed)
        {
            var bg = Panel(parent, "Toggle " + label, new Color(1, 1, 1, 0.08f));
            bg.raycastTarget = true;
            var tg = bg.gameObject.AddComponent<Toggle>();
            var box = Panel(bg.transform, "Box", new Color(1, 1, 1, 0.25f));
            box.rectTransform.Place(new Vector2(0, 0.5f), new Vector2(56, 56), new Vector2(44, 0));
            var check = Panel(box.transform, "Check", new Color(1f, 0.82f, 0.2f));
            check.rectTransform.Anchor(Vector2.zero, Vector2.one, new Vector2(9, 9), new Vector2(-9, -9));
            var t = Text(bg.transform, "Label", label, 38, Color.white, TextAlignmentOptions.Left);
            t.rectTransform.Anchor(Vector2.zero, Vector2.one, new Vector2(96, 0), Vector2.zero);
            tg.graphic = check;
            tg.targetGraphic = bg;
            tg.isOn = on;
            tg.onValueChanged.AddListener(v => changed(v));
            return tg;
        }
    }

    public static class Tween
    {
        public static float EaseOutBack(float t) { const float c1 = 1.70158f, c3 = c1 + 1; return 1 + c3 * Mathf.Pow(t - 1, 3) + c1 * Mathf.Pow(t - 1, 2); }
        public static float EaseOutCubic(float t) => 1 - Mathf.Pow(1 - t, 3);
        public static float EaseInOut(float t) => t < 0.5f ? 4 * t * t * t : 1 - Mathf.Pow(-2 * t + 2, 3) / 2;

        public static IEnumerator Run(float dur, Action<float> step)
        {
            float t = 0;
            while (t < dur)
            {
                t += Time.deltaTime;
                step(Mathf.Clamp01(t / dur));
                yield return null;
            }
            step(1);
        }
    }

    /// <summary>Keeps a UI element over a world position.</summary>
    public class UIFollow : MonoBehaviour
    {
        public Transform target;
        public Vector3 worldOffset;
        public Vector2 screenOffset;
        public float clampHalfWidth;   // keep the element on screen (canvas units, 0 = off)
        public Camera cam;
        RectTransform _rt, _parent;

        void Awake()
        {
            _rt = (RectTransform)transform;
            _parent = (RectTransform)transform.parent;
        }

        void LateUpdate()
        {
            if (!target || !cam) return;
            var sp = cam.WorldToScreenPoint(target.position + worldOffset);
            if (RectTransformUtility.ScreenPointToLocalPointInRectangle(_parent, sp, null, out var lp))
            {
                var p = lp + screenOffset;
                if (clampHalfWidth > 0)
                {
                    float lim = _parent.rect.width / 2 - clampHalfWidth - 16;
                    p.x = Mathf.Clamp(p.x, -lim, lim);
                }
                _rt.anchoredPosition = p;
            }
        }
    }
}
