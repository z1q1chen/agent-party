using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Animations;
using UnityEngine.Playables;

namespace AgentParty
{
    /// <summary>One contestant on stage: placeholder body or imported model, plus talk/step/turn/eliminate animation.</summary>
    public class CharacterRig : MonoBehaviour
    {
        public string Id;
        public Color Color;
        public Transform Visual;     // bounce target, pivot at the feet
        public Transform Head;       // anchor for bubbles
        public Transform Feet;       // anchor for nameplate
        public Light Spot;
        public bool IsPlaceholder;
        public bool Eliminated;

        Vector3 _home;
        Vector3 _stepDir;
        float _step, _stepTarget;
        float _amp, _ampTarget;
        float _spotTarget = 1.2f;
        Quaternion _faceHome, _faceTarget;
        readonly List<(Material m, Color c)> _mats = new List<(Material, Color)>();
        Transform _eyes;
        Transform[] _pupils;
        float _blinkAt;
        float _seed;

        public const float SpotIdle = 1.2f, SpotTalk = 9f, SpotOff = 0f;

        public void Init(Vector3 home, Vector3 camPos)
        {
            _home = home;
            transform.position = home;
            var d = camPos - home; d.y = 0;
            _stepDir = d.normalized;
            _faceHome = Quaternion.LookRotation(-_stepDir);
            _faceTarget = _faceHome;
            transform.rotation = _faceHome;
            foreach (var r in GetComponentsInChildren<Renderer>())
            foreach (var m in r.materials)
            {
                if (m.HasProperty("_BaseColor")) _mats.Add((m, m.GetColor("_BaseColor")));
                else if (m.HasProperty("baseColorFactor")) _mats.Add((m, m.GetColor("baseColorFactor")));
                else if (m.HasProperty("_Color")) _mats.Add((m, m.GetColor("_Color")));
            }
            _seed = Random.value * 10f;
            _blinkAt = Time.time + Random.Range(1f, 4f);
        }

        // ------------------------------------------------------------------ control
        public void SetTalk(float amp) => _ampTarget = amp;
        public void StepOut(bool on) => _stepTarget = on ? 0.7f : 0f;
        public void SetSpot(float intensity) => _spotTarget = intensity;
        public void FaceHome() => _faceTarget = _faceHome;

        public void FaceTowards(Vector3 worldPos)
        {
            var d = worldPos - transform.position; d.y = 0;
            if (d.sqrMagnitude > 0.001f) _faceTarget = Quaternion.LookRotation(-d.normalized);
        }

        public void SetGray(float t)
        {
            foreach (var (m, c) in _mats)
            {
                float l = c.r * 0.3f + c.g * 0.59f + c.b * 0.11f;
                var g = Color.Lerp(c, new Color(l, l, l, c.a) * 0.45f, t);
                if (m.HasProperty("_BaseColor")) m.SetColor("_BaseColor", g);
                if (m.HasProperty("baseColorFactor")) m.SetColor("baseColorFactor", g);
                if (m.HasProperty("_Color")) m.SetColor("_Color", g);
            }
        }

        public IEnumerator Eliminate()
        {
            Eliminated = true;
            _ampTarget = 0;
            _stepTarget = 0;
            yield return Tween.Run(0.6f, t => SetGray(t));
            _spotTarget = SpotOff;
            var start = transform.position;
            var rot = transform.rotation;
            yield return Tween.Run(0.9f, t =>
            {
                float e = t * t;
                transform.position = start + Vector3.down * (4.5f * e) + Vector3.up * Mathf.Sin(t * Mathf.PI) * 0.4f;
                transform.rotation = rot * Quaternion.Euler(-70f * e, 0, 25f * e);
            });
            Visual.gameObject.SetActive(false);
        }

        // ------------------------------------------------------------------ animation
        void Update()
        {
            float dt = Time.deltaTime;
            _amp = Mathf.Lerp(_amp, _ampTarget, 1 - Mathf.Exp(-dt * 18f));
            if (!Eliminated)
            {
                _step = Mathf.Lerp(_step, _stepTarget, 1 - Mathf.Exp(-dt * 6f));
                transform.position = _home + _stepDir * _step;
                transform.rotation = Quaternion.Slerp(transform.rotation, _faceTarget, 1 - Mathf.Exp(-dt * 7f));

                float t = Time.time + _seed;
                float breathe = Mathf.Sin(t * 2.2f) * 0.012f;
                if (_mixer.IsValid())
                {
                    _talkWeight = Mathf.MoveTowards(_talkWeight, _speaking ? 1 : 0, dt * 5f);
                    _mixer.SetInputWeight(0, 1 - _talkWeight);
                    _mixer.SetInputWeight(1, _talkWeight);
                }
                // a real talk clip carries the performance; keep only a little procedural bounce on top
                float a = _amp * (HasTalkClip ? 0.35f : 1f);
                Visual.localScale = new Vector3(1 - a * 0.06f - breathe, 1 + a * 0.14f + breathe, 1 - a * 0.06f - breathe);
                Visual.localRotation = Quaternion.Euler(Mathf.Sin(t * 13f) * 7f * a + a * 4f, Mathf.Sin(t * 7f) * 6f * a, Mathf.Sin(t * 1.3f) * 1.5f);
            }
            if (Spot) Spot.intensity = Mathf.Lerp(Spot.intensity, _spotTarget, 1 - Mathf.Exp(-dt * 8f));

            if (_eyes)
            {
                float s = 1f;
                if (Time.time > _blinkAt)
                {
                    float k = (Time.time - _blinkAt) / 0.14f;
                    s = k < 1 ? Mathf.Abs(1 - 2 * k) : 1;
                    if (k >= 1) _blinkAt = Time.time + Random.Range(2f, 5f);
                }
                _eyes.localScale = new Vector3(1, Mathf.Max(0.08f, s), 1);
            }
        }

        // ------------------------------------------------------------------ construction
        public static CharacterRig Build(string id, Transform parent)
        {
            var root = new GameObject("Char " + id);
            root.transform.SetParent(parent, false);
            var rig = root.AddComponent<CharacterRig>();
            var entry = CharacterLibrary.Instance ? CharacterLibrary.Instance.Get(id) : CharacterLibrary.Defaults(id);
            rig.Id = id;
            rig.Color = entry.color;
            rig.Visual = new GameObject("Visual").transform;
            rig.Visual.SetParent(root.transform, false);

            float height;
            if (entry.model)
            {
                height = rig.BuildModel(entry);
            }
            else
            {
                rig.IsPlaceholder = true;
                height = rig.BuildPlaceholder(entry);
            }

            rig.Head = new GameObject("Head").transform;
            rig.Head.SetParent(root.transform, false);
            rig.Head.localPosition = new Vector3(0, height + 0.15f, 0);
            rig.Feet = new GameObject("Feet").transform;
            rig.Feet.SetParent(root.transform, false);
            rig.Feet.localPosition = Vector3.zero;
            return rig;
        }

        // ---- model animation (legacy Animation or Playables on an Animator)
        Animation _legacy;
        PlayableGraph _graph;
        AnimationMixerPlayable _mixer;
        AnimationClip _idle, _talkClip;
        bool _speaking;
        float _talkWeight;

        /// <summary>True while this character's line is playing (drives the talk clip if the model has one).</summary>
        public void SetSpeaking(bool on)
        {
            _speaking = on;
            if (_legacy && _talkClip) _legacy.CrossFade(on ? _talkClip.name : (_idle ? _idle.name : _talkClip.name), 0.2f);
        }

        bool HasTalkClip => _talkClip != null;

        void SetupAnimation(GameObject inst, CharacterLibrary.Entry e)
        {
            _idle = e.idleClip;
            _talkClip = e.talkClip;
            var any = _idle ? _idle : _talkClip;
            if (!any) return;
            if (any.legacy)
            {
                _legacy = inst.GetComponent<Animation>() ?? inst.AddComponent<Animation>();
                foreach (var c in new[] { _idle, _talkClip })
                    if (c && !_legacy.GetClip(c.name)) _legacy.AddClip(c, c.name);
                _legacy.wrapMode = WrapMode.Loop;
                _legacy.Play((_idle ? _idle : _talkClip).name);
            }
            else
            {
                var animator = inst.GetComponent<Animator>() ?? inst.AddComponent<Animator>();
                _graph = PlayableGraph.Create("Char " + Id);
                _mixer = AnimationMixerPlayable.Create(_graph, 2);
                var idle = AnimationClipPlayable.Create(_graph, _idle ? _idle : _talkClip);
                var talk = AnimationClipPlayable.Create(_graph, _talkClip ? _talkClip : _idle);
                _graph.Connect(idle, 0, _mixer, 0);
                _graph.Connect(talk, 0, _mixer, 1);
                _mixer.SetInputWeight(0, 1);
                _mixer.SetInputWeight(1, 0);
                AnimationPlayableOutput.Create(_graph, "out", animator).SetSourcePlayable(_mixer);
                _graph.Play();
            }
        }

        void OnDestroy()
        {
            if (_graph.IsValid()) _graph.Destroy();
        }

        float BuildModel(CharacterLibrary.Entry e)
        {
            var inst = Instantiate(e.model, Visual);
            inst.transform.localRotation = Quaternion.Euler(0, e.yaw, 0);
            SetupAnimation(inst, e);
            var rs = inst.GetComponentsInChildren<Renderer>();
            if (rs.Length == 0) return e.height;
            var b = rs[0].bounds;
            foreach (var r in rs) b.Encapsulate(r.bounds);
            float s = e.height / Mathf.Max(0.01f, b.size.y);
            inst.transform.localScale *= s;
            b = rs[0].bounds;
            foreach (var r in rs) b.Encapsulate(r.bounds);
            var off = Visual.position - new Vector3(b.center.x, b.min.y, b.center.z);
            inst.transform.position += off;
            return e.height;
        }

        GameObject Prim(PrimitiveType t, string name, Vector3 pos, Vector3 scale, Material m, Transform parent = null, Vector3 euler = default)
        {
            var g = GameObject.CreatePrimitive(t);
            g.name = name;
            if (Application.isPlaying) Destroy(g.GetComponent<Collider>()); else DestroyImmediate(g.GetComponent<Collider>());
            g.transform.SetParent(parent ? parent : Visual, false);
            g.transform.localPosition = pos;
            g.transform.localScale = scale;
            g.transform.localRotation = Quaternion.Euler(euler);
            g.GetComponent<Renderer>().sharedMaterial = m;
            return g;
        }

        // Front of the character is local -Z (it faces the camera).
        float BuildPlaceholder(CharacterLibrary.Entry e)
        {
            var body = Mats.Lit(e.color, 0.55f);
            var accent = Mats.Lit(e.accent, 0.5f);
            var white = Mats.Lit(Color.white, 0.85f);
            var black = Mats.Lit(new Color(0.05f, 0.05f, 0.07f), 0.9f);
            var dark = Mats.Lit(new Color(0.08f, 0.08f, 0.1f), 0.3f);

            Prim(PrimitiveType.Capsule, "Body", new Vector3(0, 0.8f, 0), new Vector3(0.78f, 0.8f, 0.7f), body);
            Prim(PrimitiveType.Sphere, "Belly", new Vector3(0, 0.62f, -0.2f), new Vector3(0.52f, 0.6f, 0.36f), Id == "千千" ? white : accent);
            Prim(PrimitiveType.Capsule, "ArmL", new Vector3(-0.42f, 0.78f, 0), new Vector3(0.18f, 0.28f, 0.18f), Id == "千千" ? dark : body, null, new Vector3(0, 0, -25));
            Prim(PrimitiveType.Capsule, "ArmR", new Vector3(0.42f, 0.78f, 0), new Vector3(0.18f, 0.28f, 0.18f), Id == "千千" ? dark : body, null, new Vector3(0, 0, 25));

            _eyes = new GameObject("Eyes").transform;
            _eyes.SetParent(Visual, false);
            _eyes.localPosition = new Vector3(0, 1.17f, -0.27f);
            var pupils = new List<Transform>();
            foreach (var sx in new[] { -1f, 1f })
            {
                if (Id == "千千") Prim(PrimitiveType.Sphere, "Patch", new Vector3(sx * 0.17f, 1.15f, -0.24f), new Vector3(0.3f, 0.36f, 0.14f), dark, null, new Vector3(0, 0, sx * -20));
                var eye = Prim(PrimitiveType.Sphere, "Eye", new Vector3(sx * 0.16f, 0, 0), new Vector3(0.25f, 0.29f, 0.14f), white, _eyes);
                var p = Prim(PrimitiveType.Sphere, "Pupil", new Vector3(sx * 0.15f, -0.01f, -0.07f), new Vector3(0.13f, 0.16f, 0.06f), black, _eyes);
                Prim(PrimitiveType.Sphere, "Glint", new Vector3(sx * 0.15f + 0.03f, 0.04f, -0.1f), new Vector3(0.04f, 0.04f, 0.02f), white, _eyes);
                pupils.Add(p.transform);
            }
            _pupils = pupils.ToArray();
            // blush
            var blush = Mats.Lit(new Color(1f, 0.45f, 0.55f), 0.2f);
            Prim(PrimitiveType.Sphere, "BlushL", new Vector3(-0.27f, 1.0f, -0.26f), new Vector3(0.1f, 0.05f, 0.04f), blush);
            Prim(PrimitiveType.Sphere, "BlushR", new Vector3(0.27f, 1.0f, -0.26f), new Vector3(0.1f, 0.05f, 0.04f), blush);

            switch (Id)
            {
                case "K博士": // fox scholar: pointy ears + mortarboard
                    Prim(PrimitiveType.Cube, "EarL", new Vector3(-0.22f, 1.58f, 0), new Vector3(0.2f, 0.2f, 0.08f), body, null, new Vector3(0, 0, 45));
                    Prim(PrimitiveType.Cube, "EarR", new Vector3(0.22f, 1.58f, 0), new Vector3(0.2f, 0.2f, 0.08f), body, null, new Vector3(0, 0, 45));
                    Prim(PrimitiveType.Cube, "Cap", new Vector3(0, 1.66f, 0), new Vector3(0.62f, 0.05f, 0.62f), dark, null, new Vector3(0, 45, 0));
                    Prim(PrimitiveType.Cylinder, "CapBase", new Vector3(0, 1.6f, 0), new Vector3(0.34f, 0.06f, 0.34f), dark);
                    Prim(PrimitiveType.Sphere, "Tassel", new Vector3(0.28f, 1.55f, -0.05f), new Vector3(0.07f, 0.12f, 0.07f), Mats.Lit(new Color(1f, 0.8f, 0.2f)));
                    break;
                case "G管家": // robot butler: antenna + bow tie
                    Prim(PrimitiveType.Cylinder, "Antenna", new Vector3(0, 1.72f, 0), new Vector3(0.04f, 0.14f, 0.04f), dark);
                    Prim(PrimitiveType.Sphere, "Bulb", new Vector3(0, 1.9f, 0), Vector3.one * 0.13f, Mats.Emissive(e.accent, 3f));
                    Prim(PrimitiveType.Cube, "TieL", new Vector3(-0.08f, 0.88f, -0.36f), new Vector3(0.14f, 0.1f, 0.05f), dark, null, new Vector3(0, 0, 20));
                    Prim(PrimitiveType.Cube, "TieR", new Vector3(0.08f, 0.88f, -0.36f), new Vector3(0.14f, 0.1f, 0.05f), dark, null, new Vector3(0, 0, -20));
                    break;
                case "缪缪": // alpaca artist: fluffy tuft + beret
                    for (int i = 0; i < 5; i++)
                        Prim(PrimitiveType.Sphere, "Fluff", new Vector3((i - 2) * 0.09f, 1.56f + (i % 2) * 0.04f, 0.02f), Vector3.one * 0.18f, white);
                    Prim(PrimitiveType.Sphere, "Beret", new Vector3(0.08f, 1.68f, 0), new Vector3(0.48f, 0.12f, 0.44f), accent, null, new Vector3(0, 0, -14));
                    Prim(PrimitiveType.Cube, "EarL", new Vector3(-0.3f, 1.5f, 0.05f), new Vector3(0.08f, 0.22f, 0.06f), body, null, new Vector3(0, 0, 30));
                    Prim(PrimitiveType.Cube, "EarR", new Vector3(0.3f, 1.5f, 0.05f), new Vector3(0.08f, 0.22f, 0.06f), body, null, new Vector3(0, 0, -30));
                    break;
                case "深深": // diving whale: goggles strap + water spout
                    Prim(PrimitiveType.Cube, "Strap", new Vector3(0, 1.17f, 0), new Vector3(0.82f, 0.06f, 0.74f), Mats.Lit(new Color(1f, 0.85f, 0.1f)));
                    var water = Mats.Emissive(new Color(0.5f, 0.85f, 1f), 1.5f);
                    Prim(PrimitiveType.Sphere, "Spout1", new Vector3(0, 1.72f, 0), new Vector3(0.1f, 0.2f, 0.1f), water);
                    Prim(PrimitiveType.Sphere, "Spout2", new Vector3(-0.12f, 1.86f, 0), Vector3.one * 0.1f, water);
                    Prim(PrimitiveType.Sphere, "Spout3", new Vector3(0.12f, 1.86f, 0), Vector3.one * 0.1f, water);
                    Prim(PrimitiveType.Cube, "Tail", new Vector3(0, 0.25f, 0.4f), new Vector3(0.6f, 0.08f, 0.22f), body, null, new Vector3(20, 0, 0));
                    break;
                case "千千": // panda: round black ears
                    Prim(PrimitiveType.Sphere, "EarL", new Vector3(-0.28f, 1.56f, 0.02f), Vector3.one * 0.2f, dark);
                    Prim(PrimitiveType.Sphere, "EarR", new Vector3(0.28f, 1.56f, 0.02f), Vector3.one * 0.2f, dark);
                    Prim(PrimitiveType.Sphere, "Nose", new Vector3(0, 1.03f, -0.33f), new Vector3(0.08f, 0.05f, 0.05f), dark);
                    break;
            }
            return 1.75f;
        }

        public void LookPupils(Vector3 worldTarget)
        {
            if (_pupils == null) return;
            var local = _eyes.InverseTransformPoint(worldTarget);
            float x = Mathf.Clamp(local.x * 0.02f, -0.04f, 0.04f);
            foreach (var p in _pupils)
            {
                var lp = p.localPosition;
                p.localPosition = new Vector3(Mathf.Sign(lp.x) * 0.15f + x, lp.y, lp.z);
            }
        }
    }
}
