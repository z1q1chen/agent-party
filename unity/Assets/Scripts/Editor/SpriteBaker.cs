using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;

namespace AgentParty.EditorTools
{
    /// <summary>
    /// Bakes each contestant into 2D standee sprites (transparent PNG) at
    /// Assets/Resources/Sprites/&lt;id&gt;/{front,turn,down,up}.png — from the Tripo model in
    /// Assets/Characters/&lt;id&gt;/ if there is one, otherwise from the primitive placeholder.
    ///   Unity.exe -batchmode -quit -projectPath unity -executeMethod AgentParty.EditorTools.SpriteBaker.BakeAll
    /// </summary>
    public static class SpriteBaker
    {
        public static readonly string[] Ids = { "K博士", "G管家", "缪缪", "深深", "千千" };
        const int Layer = 31;
        const int Size = 1024;
        static readonly Vector3 Origin = new Vector3(1000, 0, 0);

        static readonly (string name, Vector3 euler)[] Variants =
        {
            ("front", Vector3.zero),
            ("turn", new Vector3(0, -38, 0)),   // faces screen-right; flipped at runtime for left
            ("down", new Vector3(-16, 0, 0)),
            ("up", new Vector3(14, 0, 0)),
        };

        [MenuItem("Agent Party/Bake Character Sprites")]
        public static void BakeAll()
        {
            CharacterModelImporter.Refresh();
            var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            foreach (var id in Ids) Bake(id);
            AssetDatabase.Refresh();
            Debug.Log("[AgentParty] sprites baked");
        }

        /// <summary>Bakes a front preview of every model in Assets/Art/Unsorted (used to tell unnamed Tripo files apart).</summary>
        [MenuItem("Agent Party/Bake Unsorted Previews")]
        public static void BakeUnsorted()
        {
            const string dir = "Assets/Art/Unsorted";
            if (!AssetDatabase.IsValidFolder(dir)) return;
            EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            foreach (var f in Directory.GetFiles(dir, "*.glb"))
            {
                var go = AssetDatabase.LoadAssetAtPath<GameObject>(f.Replace('\\', '/'));
                if (!go) continue;
                var root = new GameObject("bake");
                root.transform.position = Origin;
                var inst = Object.Instantiate(go, root.transform);
                inst.transform.localRotation = Quaternion.Euler(0, 180, 0);
                Normalize(inst.transform, root.transform, 2.4f);
                RenderPng(root, Path.ChangeExtension(f, ".png"), 512);
                Object.DestroyImmediate(root);
            }
            AssetDatabase.Refresh();
        }

        static void Bake(string id)
        {
            var outDir = $"Assets/Resources/Sprites/{id}";
            Directory.CreateDirectory(outDir);
            var holder = new GameObject("holder");
            holder.transform.position = Origin;
            var rig = CharacterRig.Build(id, holder.transform);   // model if present, else placeholder
            rig.transform.localPosition = Vector3.zero;
            rig.transform.localRotation = Quaternion.identity;   // front (local -Z) faces the bake camera
            foreach (var (name, euler) in Variants)
            {
                rig.Visual.localRotation = Quaternion.Euler(euler);
                var path = $"{outDir}/{name}.png";
                RenderPng(holder, path, Size, frameFrom: name == "front" ? null : _frame);
                ImportSprite(path);
            }
            Object.DestroyImmediate(holder);
            _frame = null;
            Debug.Log($"[AgentParty] baked {id} ({(rig.IsPlaceholder ? "placeholder" : "model")})");
        }

        static void Normalize(Transform model, Transform root, float height)
        {
            var b = Bounds(model);
            model.localScale *= height / Mathf.Max(0.01f, b.size.y);
            b = Bounds(model);
            model.position += root.position - new Vector3(b.center.x, b.min.y, b.center.z);
        }

        static Bounds? _frame;

        static void RenderPng(GameObject root, string path, int size, Bounds? frameFrom = null)
        {
            foreach (var t in root.GetComponentsInChildren<Transform>(true)) t.gameObject.layer = Layer;
            var b = frameFrom ?? Bounds(root.transform);
            if (frameFrom == null) _frame = b;

            // lights
            var lightGo = new GameObject("bake key");
            var key = lightGo.AddComponent<Light>();
            key.type = LightType.Directional;
            key.intensity = 1.25f;
            key.color = new Color(1f, 0.97f, 0.93f);
            key.cullingMask = 1 << Layer;
            lightGo.transform.rotation = Quaternion.Euler(28, -25, 0);
            var fillGo = new GameObject("bake fill");
            var fill = fillGo.AddComponent<Light>();
            fill.type = LightType.Directional;
            fill.intensity = 0.45f;
            fill.color = new Color(0.85f, 0.85f, 1f);
            fill.cullingMask = 1 << Layer;
            fillGo.transform.rotation = Quaternion.Euler(10, 150, 0);
            RenderSettings.ambientMode = AmbientMode.Flat;
            RenderSettings.ambientLight = new Color(0.62f, 0.6f, 0.66f);

            var camGo = new GameObject("bake cam");
            var cam = camGo.AddComponent<Camera>();
            cam.orthographic = true;
            cam.cullingMask = 1 << Layer;
            float h = b.size.y * 1.08f;
            float half = Mathf.Max(h, b.size.x * 1.08f) * 0.5f;
            cam.orthographicSize = half;
            // feet sit at the bottom edge (2% margin) so the sprite pivot can be bottom-centre
            camGo.transform.position = new Vector3(b.center.x, b.min.y - half * 0.04f + half, b.center.z - 20f);
            cam.nearClipPlane = 0.1f;
            cam.farClipPlane = 60f;
            cam.allowHDR = false;
            cam.allowMSAA = true;

            var black = Grab(cam, size, Color.black);
            var white = Grab(cam, size, Color.white);
            var px = new Color[size * size];
            for (int i = 0; i < px.Length; i++)
            {
                var k = black[i]; var w = white[i];
                float a = Mathf.Clamp01(1f - ((w.r - k.r) + (w.g - k.g) + (w.b - k.b)) / 3f);
                px[i] = a > 0.004f ? new Color(Mathf.Clamp01(k.r / a), Mathf.Clamp01(k.g / a), Mathf.Clamp01(k.b / a), a) : new Color(0, 0, 0, 0);
            }
            px = Outline(px, size, 3, new Color(0.08f, 0.04f, 0.1f));
            var tex = new Texture2D(size, size, TextureFormat.RGBA32, false);
            tex.SetPixels(px);
            tex.Apply();
            File.WriteAllBytes(path, tex.EncodeToPNG());
            Object.DestroyImmediate(tex);
            Object.DestroyImmediate(camGo);
            Object.DestroyImmediate(lightGo);
            Object.DestroyImmediate(fillGo);
        }

        static Color[] Grab(Camera cam, int size, Color clear)
        {
            var rt = new RenderTexture(size, size, 24, RenderTextureFormat.ARGB32) { antiAliasing = 8 };
            rt.Create();
            cam.targetTexture = rt;
            cam.clearFlags = CameraClearFlags.SolidColor;
            cam.backgroundColor = clear;
            cam.aspect = 1;
            cam.Render();
            var prev = RenderTexture.active;
            RenderTexture.active = rt;
            var tex = new Texture2D(size, size, TextureFormat.RGBA32, false);
            tex.ReadPixels(new Rect(0, 0, size, size), 0, 0);
            tex.Apply();
            RenderTexture.active = prev;
            cam.targetTexture = null;
            rt.Release();
            Object.DestroyImmediate(rt);
            var px = tex.GetPixels();
            Object.DestroyImmediate(tex);
            return px;
        }

        /// <summary>Cartoon ink outline around the silhouette.</summary>
        static Color[] Outline(Color[] px, int s, int r, Color ink)
        {
            var o = (Color[])px.Clone();
            for (int y = 0; y < s; y++)
            for (int x = 0; x < s; x++)
            {
                int i = y * s + x;
                float a = px[i].a;
                if (a >= 0.98f) continue;
                float m = 0;
                for (int dy = -r; dy <= r && m < 1; dy++)
                {
                    int yy = y + dy; if (yy < 0 || yy >= s) continue;
                    for (int dx = -r; dx <= r; dx++)
                    {
                        int xx = x + dx; if (xx < 0 || xx >= s || dx * dx + dy * dy > r * r) continue;
                        m = Mathf.Max(m, px[yy * s + xx].a);
                    }
                }
                if (m <= a) continue;
                float outA = a + m * (1 - a);
                var rgb = (px[i] * a + ink * m * (1 - a)) / outA;
                rgb.a = outA;
                o[i] = rgb;
            }
            return o;
        }

        static void ImportSprite(string path)
        {
            AssetDatabase.ImportAsset(path, ImportAssetOptions.ForceUpdate);
            var ti = (TextureImporter)AssetImporter.GetAtPath(path);
            ti.textureType = TextureImporterType.Sprite;
            ti.spriteImportMode = SpriteImportMode.Single;
            ti.alphaIsTransparency = true;
            ti.mipmapEnabled = false;
            ti.wrapMode = TextureWrapMode.Clamp;
            ti.maxTextureSize = Size;
            ti.textureCompression = TextureImporterCompression.CompressedHQ;
            var settings = new TextureImporterSettings();
            ti.ReadTextureSettings(settings);
            settings.spriteAlignment = (int)SpriteAlignment.Custom;
            settings.spritePivot = new Vector2(0.5f, 0.02f);
            settings.spriteMeshType = SpriteMeshType.FullRect;
            settings.spritePixelsPerUnit = Size / (StandeeRig.Height * 1.08f);
            ti.SetTextureSettings(settings);
            ti.SaveAndReimport();
        }

        static Bounds Bounds(Transform t)
        {
            var rs = t.GetComponentsInChildren<Renderer>().Where(r => r.enabled).ToArray();
            if (rs.Length == 0) return new Bounds(t.position, Vector3.one);
            var b = rs[0].bounds;
            foreach (var r in rs) b.Encapsulate(r.bounds);
            return b;
        }
    }
}
