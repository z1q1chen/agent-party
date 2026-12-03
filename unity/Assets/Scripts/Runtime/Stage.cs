using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace AgentParty
{
    /// <summary>Variety-show stage: camera, lights, backdrop, floor and the row of contestants.</summary>
    public class Stage : MonoBehaviour
    {
        public Camera Cam;
        public readonly Dictionary<string, StandeeRig> Rigs = new Dictionary<string, StandeeRig>();
        public readonly List<StandeeRig> Order = new List<StandeeRig>();

        Transform _charRoot;
        readonly List<(Material m, Color c, float phase)> _leds = new List<(Material, Color, float)>();
        Light _key;
        Vector3 _focus;           // world x of focus, zoom in z
        float _zoom, _zoomTarget, _focusX, _focusXTarget;
        float _shake;

        const float HalfWidth = 3.25f, Pitch = 9f;
        static readonly Vector3 LookAt = new Vector3(0, 1.55f, 0);

        public static Stage Create()
        {
            var go = new GameObject("Stage");
            var s = go.AddComponent<Stage>();
            s.Build();
            return s;
        }

        void Build()
        {
            // camera
            var camGo = new GameObject("Main Camera") { tag = "MainCamera" };
            camGo.transform.SetParent(transform, false);
            Cam = camGo.AddComponent<Camera>();
            Cam.orthographic = true;
            Cam.clearFlags = CameraClearFlags.SolidColor;
            Cam.backgroundColor = new Color(0.05f, 0.02f, 0.1f);
            Cam.nearClipPlane = 0.1f;
            Cam.farClipPlane = 80f;
            camGo.AddComponent<AudioListener>();
            var data = Cam.GetUniversalAdditionalCameraData();
            data.renderPostProcessing = true;
            data.antialiasing = AntialiasingMode.SubpixelMorphologicalAntiAliasing;

            // post
            var volGo = new GameObject("PostFX");
            volGo.transform.SetParent(transform, false);
            var vol = volGo.AddComponent<Volume>();
            vol.isGlobal = true;
            var prof = ScriptableObject.CreateInstance<VolumeProfile>();
            var bloom = prof.Add<Bloom>(true);
            bloom.intensity.Override(1.1f);
            bloom.threshold.Override(0.95f);
            bloom.scatter.Override(0.75f);
            prof.Add<Tonemapping>(true).mode.Override(TonemappingMode.ACES);
            var vig = prof.Add<Vignette>(true);
            vig.intensity.Override(0.32f);
            vig.smoothness.Override(0.5f);
            var ca = prof.Add<ColorAdjustments>(true);
            ca.saturation.Override(12f);
            ca.postExposure.Override(0.25f);
            vol.sharedProfile = prof;

            // lights
            RenderSettings.ambientMode = AmbientMode.Trilight;
            RenderSettings.ambientSkyColor = new Color(0.42f, 0.35f, 0.6f);
            RenderSettings.ambientEquatorColor = new Color(0.3f, 0.22f, 0.4f);
            RenderSettings.ambientGroundColor = new Color(0.12f, 0.08f, 0.16f);
            var keyGo = new GameObject("Key Light");
            keyGo.transform.SetParent(transform, false);
            keyGo.transform.rotation = Quaternion.Euler(38, -18, 0);
            _key = keyGo.AddComponent<Light>();
            _key.type = LightType.Directional;
            _key.intensity = 0.9f;
            _key.color = new Color(1f, 0.94f, 0.9f);
            _key.shadows = LightShadows.Soft;
            AddPoint(new Vector3(-4, 3, 2), new Color(1f, 0.2f, 0.7f), 6f, 10f);
            AddPoint(new Vector3(4, 3, 2), new Color(0.2f, 0.7f, 1f), 6f, 10f);

            BuildSet();
            _charRoot = new GameObject("Characters").transform;
            _charRoot.SetParent(transform, false);
            UpdateCamera(true);
        }

        void AddPoint(Vector3 pos, Color c, float intensity, float range)
        {
            var g = new GameObject("Rim");
            g.transform.SetParent(transform, false);
            g.transform.position = pos;
            var l = g.AddComponent<Light>();
            l.type = LightType.Point;
            l.color = c;
            l.intensity = intensity;
            l.range = range;
        }

        GameObject Prim(PrimitiveType t, string name, Vector3 pos, Vector3 scale, Material m, Vector3 euler = default)
        {
            var g = GameObject.CreatePrimitive(t);
            g.name = name;
            Destroy(g.GetComponent<Collider>());
            g.transform.SetParent(transform, false);
            g.transform.position = pos;
            g.transform.localScale = scale;
            g.transform.rotation = Quaternion.Euler(euler);
            g.GetComponent<Renderer>().sharedMaterial = m;
            return g;
        }

        void BuildSet()
        {
            // floor: glossy disc, glowing rim, front step
            Prim(PrimitiveType.Cylinder, "Floor", new Vector3(0, -0.05f, 1.2f), new Vector3(9.5f, 0.05f, 6.5f), Mats.Lit(new Color(0.16f, 0.1f, 0.26f), 0.92f, 0.2f));
            var rim = Mats.Emissive(new Color(1f, 0.3f, 0.85f), 2.2f);
            Prim(PrimitiveType.Cylinder, "FloorRim", new Vector3(0, -0.09f, 1.2f), new Vector3(9.7f, 0.05f, 6.7f), rim);
            _leds.Add((rim, new Color(1f, 0.3f, 0.85f), 0f));
            Prim(PrimitiveType.Cylinder, "Ground", new Vector3(0, -0.4f, 2f), new Vector3(40f, 0.3f, 40f), Mats.Lit(new Color(0.05f, 0.03f, 0.08f), 0.6f));
            // center marker ring
            Prim(PrimitiveType.Cylinder, "Center", new Vector3(0, -0.02f, 0.3f), new Vector3(2.4f, 0.02f, 1.2f), Mats.Lit(new Color(0.3f, 0.18f, 0.45f), 0.95f, 0.3f));

            // backdrop: curved wall of panels with LED strips
            var panel = Mats.Lit(new Color(0.12f, 0.07f, 0.22f), 0.5f);
            var palette = new[] { new Color(1f, 0.25f, 0.75f), new Color(0.25f, 0.8f, 1f), new Color(1f, 0.8f, 0.25f), new Color(0.6f, 0.35f, 1f) };
            const int n = 13;
            for (int i = 0; i < n; i++)
            {
                float a = Mathf.Lerp(-68f, 68f, i / (float)(n - 1)) * Mathf.Deg2Rad;
                var pos = new Vector3(Mathf.Sin(a) * 8.5f, 4.2f, 4.5f + (1 - Mathf.Cos(a)) * -6f + 2.5f);
                var rot = new Vector3(0, a * Mathf.Rad2Deg, 0);
                Prim(PrimitiveType.Cube, "Panel", pos, new Vector3(1.9f, 9f, 0.2f), panel, rot);
                var c = palette[i % palette.Length];
                var m = Mats.Emissive(c, 2.5f);
                _leds.Add((m, c, i * 0.45f));
                if (Mathf.Abs(i - (n - 1) / 2) >= 3) Prim(PrimitiveType.Cube, "LED", pos + Quaternion.Euler(rot) * new Vector3(0.98f, 0, -0.12f), new Vector3(0.07f, 9f, 0.07f), m, rot);
            }
            // horizontal light bars
            for (int k = 0; k < 3; k++)
            {
                var c = palette[(k + 1) % palette.Length];
                var m = Mats.Emissive(c, 2f);
                _leds.Add((m, c, k * 1.3f + 0.7f));
                Prim(PrimitiveType.Cube, "Bar", new Vector3(0, 6.2f + k * 0.55f, 4.6f), new Vector3(7.5f - k * 1.4f, 0.06f, 0.06f), m);
            }
            // big circle behind the contestants
            var ringM = Mats.Emissive(new Color(1f, 0.85f, 0.3f), 1.8f);
            _leds.Add((ringM, new Color(1f, 0.85f, 0.3f), 2f));
            for (int i = 0; i < 36; i++)
            {
                float a = i / 36f * Mathf.PI * 2;
                Prim(PrimitiveType.Sphere, "Bulb", new Vector3(Mathf.Cos(a) * 2.6f, 3.4f + Mathf.Sin(a) * 2.6f, 4.3f), Vector3.one * 0.16f, ringM);
            }

            // neon title on the wall
            var titleGo = new GameObject("Title3D");
            titleGo.transform.SetParent(transform, false);
            titleGo.transform.position = new Vector3(0, 3.45f, 4.2f);
            var tmp = titleGo.AddComponent<TextMeshPro>();
            tmp.font = UI.Font;
            tmp.text = "谁是卧底";
            tmp.fontSize = 10;
            tmp.alignment = TextAlignmentOptions.Center;
            tmp.color = new Color(1f, 0.95f, 0.8f);
            tmp.rectTransform.sizeDelta = new Vector2(8, 3);
            tmp.fontMaterial.EnableKeyword("GLOW_ON");
            tmp.fontMaterial.SetColor("_GlowColor", new Color(1f, 0.4f, 0.8f, 0.8f));
            tmp.fontMaterial.SetFloat("_GlowOuter", 0.6f);
            tmp.fontMaterial.SetFloat("_GlowPower", 0.6f);
            var sub = new GameObject("Sub3D");
            sub.transform.SetParent(transform, false);
            sub.transform.position = new Vector3(0, 2.4f, 4.2f);
            var t2 = sub.AddComponent<TextMeshPro>();
            t2.font = UI.Font;
            t2.text = "AI  PARTY  NIGHT";
            t2.fontSize = 4;
            t2.characterSpacing = 20;
            t2.alignment = TextAlignmentOptions.Center;
            t2.color = new Color(0.6f, 0.9f, 1f);
            t2.rectTransform.sizeDelta = new Vector2(8, 1);
        }

        // ------------------------------------------------------------------ cast
        public void SetCast(IList<string> ids, IList<string> art = null)
        {
            foreach (var r in Order) Destroy(r.gameObject);
            Rigs.Clear();
            Order.Clear();
            for (int i = 0; i < ids.Count; i++)
            {
                var rig = StandeeRig.Build(ids[i], _charRoot, Cam, art != null ? art[i] : null);
                float k = i - (ids.Count - 1) / 2f;
                // outer contestants sit a touch higher/further back: a gentle arc
                var home = new Vector3(k * 1.22f, 0.05f * k * k, 0.25f * k * k);
                rig.Init(home, 0);
                rig.SetBaseOrder(5 - (int)Mathf.Abs(k));
                Rigs[ids[i]] = rig;
                Order.Add(rig);
            }
        }

        public void DimAllExcept(StandeeRig hero)
        {
            foreach (var r in Order)
                if (!r.Eliminated) r.SetSpot(r == hero ? StandeeRig.SpotTalk : StandeeRig.SpotDim);
        }

        public void RestoreSpots()
        {
            foreach (var r in Order)
                if (!r.Eliminated) r.SetSpot(StandeeRig.SpotIdle);
        }

        // ------------------------------------------------------------------ camera
        public void Focus(StandeeRig r, float zoom = 0.07f)
        {
            _focusXTarget = r ? r.transform.position.x * 0.2f : 0;
            _zoomTarget = r ? zoom : 0;
        }

        public void Shake(float amount = 0.12f) => _shake = amount;

        void LateUpdate() => UpdateCamera(false);

        void UpdateCamera(bool snap)
        {
            float dt = snap ? 1 : 1 - Mathf.Exp(-Time.deltaTime * 3.2f);
            _zoom = Mathf.Lerp(_zoom, _zoomTarget, dt);
            _focusX = Mathf.Lerp(_focusX, _focusXTarget, dt);
            float aspect = Mathf.Max(0.3f, Cam.aspect);
            Cam.orthographicSize = HalfWidth / aspect * (1 - _zoom);
            var rot = Quaternion.Euler(Pitch, 0, 0);
            var look = LookAt + new Vector3(_focusX, -_zoom * 1.4f, 0);
            var pos = look - rot * Vector3.forward * 25f;
            if (_shake > 0.001f)
            {
                pos += (Vector3)Random.insideUnitCircle * _shake;
                _shake = Mathf.Lerp(_shake, 0, Time.deltaTime * 6f);
            }
            Cam.transform.position = pos;
            Cam.transform.rotation = rot;

            float t = Time.time;
            foreach (var (m, c, ph) in _leds)
                m.SetColor("_EmissionColor", c * (1.6f + Mathf.Sin(t * 2.4f + ph) * 0.9f));
        }
    }
}
