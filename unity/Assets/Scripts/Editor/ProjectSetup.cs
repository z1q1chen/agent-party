using System;
using System.IO;
using System.Linq;
using TMPro;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using UnityEngine.TextCore.LowLevel;

namespace AgentParty.EditorTools
{
    /// <summary>
    /// Idempotent project setup, runnable in batchmode:
    ///   Unity.exe -batchmode -quit -projectPath unity -executeMethod AgentParty.EditorTools.ProjectSetup.Setup
    /// </summary>
    public static class ProjectSetup
    {
        const string FontPath = "Assets/Fonts/HarmonyOS_Sans_SC_Bold.ttf";
        const string FontAssetPath = "Assets/Resources/Fonts/AgentPartySC SDF.asset";
        const string ScenePath = "Assets/Scenes/Stage.unity";

        [MenuItem("Agent Party/Run Project Setup")]
        public static void Setup()
        {
            ImportTmpEssentials();
            SetupUrp();
            SetupMaterials();
            SetupFont();
            CharacterModelImporter.Refresh();
            SpriteBaker.BakeAll();
            SpriteBaker.BakeUnsorted();
            SetupScene();
            SetupPlayer();
            WriteRuntimeConfig();
            AddGameViewSize();
            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();
            Debug.Log("[AgentParty] setup done");
        }

        static void Dir(string p) { if (!AssetDatabase.IsValidFolder(p)) { Directory.CreateDirectory(p); AssetDatabase.Refresh(); } }

        static void ImportTmpEssentials()
        {
            if (File.Exists("Assets/TextMesh Pro/Resources/TMP Settings.asset")) return;
            var pkg = Path.GetFullPath("Packages/com.unity.ugui/Package Resources/TMP Essential Resources.unitypackage");
            if (!File.Exists(pkg)) { Debug.LogError("TMP essentials package not found: " + pkg); return; }
            AssetDatabase.ImportPackage(pkg, false);
            AssetDatabase.Refresh();
            Debug.Log("[AgentParty] imported TMP Essential Resources");
        }

        static void SetupUrp()
        {
            Dir("Assets/Settings");
            const string rdPath = "Assets/Settings/AgentParty_Renderer.asset", apPath = "Assets/Settings/AgentParty_URP.asset";
            var rd = AssetDatabase.LoadAssetAtPath<UniversalRendererData>(rdPath);
            if (!rd)
            {
                rd = ScriptableObject.CreateInstance<UniversalRendererData>();
                AssetDatabase.CreateAsset(rd, rdPath);
                // postProcessData etc. are filled by the editor when null
                EditorUtility.SetDirty(rd);
            }
            var asset = AssetDatabase.LoadAssetAtPath<UniversalRenderPipelineAsset>(apPath);
            if (!asset)
            {
                asset = UniversalRenderPipelineAsset.Create(rd);
                AssetDatabase.CreateAsset(asset, apPath);
            }
            asset.msaaSampleCount = 4;
            asset.supportsHDR = true;
            asset.shadowDistance = 30f;
            asset.maxAdditionalLightsCount = 8;
            EditorUtility.SetDirty(asset);
            GraphicsSettings.defaultRenderPipeline = asset;
            for (int i = 0; i < QualitySettings.names.Length; i++)
            {
                QualitySettings.SetQualityLevel(i, false);
                QualitySettings.renderPipeline = asset;
            }
            PlayerSettings.colorSpace = ColorSpace.Linear;
        }

        static Material SaveMat(string name, string shader, Action<Material> init)
        {
            Dir("Assets/Resources/Materials");
            var path = $"Assets/Resources/Materials/{name}.mat";
            var m = AssetDatabase.LoadAssetAtPath<Material>(path);
            var sh = Shader.Find(shader);
            if (!sh) { Debug.LogError("missing shader " + shader); return null; }
            if (!m) { m = new Material(sh); AssetDatabase.CreateAsset(m, path); }
            m.shader = sh;
            init(m);
            EditorUtility.SetDirty(m);
            return m;
        }

        static void SetupMaterials()
        {
            SaveMat("Lit", "Universal Render Pipeline/Lit", m => m.SetColor("_BaseColor", Color.white));
            SaveMat("LitEmissive", "Universal Render Pipeline/Lit", m =>
            {
                m.SetColor("_BaseColor", Color.white);
                m.EnableKeyword("_EMISSION");
                m.SetColor("_EmissionColor", Color.white);
                m.globalIlluminationFlags = MaterialGlobalIlluminationFlags.RealtimeEmissive;
            });
            SaveMat("Unlit", "Universal Render Pipeline/Unlit", m => m.SetColor("_BaseColor", Color.white));
            SaveMat("Line", "Universal Render Pipeline/Particles/Unlit", m => m.SetColor("_BaseColor", Color.white));
            SaveMat("Sprite", "Universal Render Pipeline/2D/Sprite-Unlit-Default", m => { });
        }

        static void SetupFont()
        {
            Dir("Assets/Resources/Fonts");
            var fa = AssetDatabase.LoadAssetAtPath<TMP_FontAsset>(FontAssetPath);
            if (!fa)
            {
                var font = AssetDatabase.LoadAssetAtPath<Font>(FontPath);
                if (!font) { Debug.LogError("font missing " + FontPath); return; }
                fa = TMP_FontAsset.CreateFontAsset(font, 90, 9, GlyphRenderMode.SDFAA, 2048, 2048, AtlasPopulationMode.Dynamic, true);
                fa.name = "AgentPartySC SDF";
                AssetDatabase.CreateAsset(fa, FontAssetPath);
                foreach (var tex in fa.atlasTextures)
                {
                    tex.name = "AgentPartySC Atlas";
                    AssetDatabase.AddObjectToAsset(tex, fa);
                }
                fa.material.name = "AgentPartySC Material";
                AssetDatabase.AddObjectToAsset(fa.material, fa);
                EditorUtility.SetDirty(fa);
                AssetDatabase.SaveAssets();
            }
            var settings = AssetDatabase.LoadAssetAtPath<TMP_Settings>("Assets/TextMesh Pro/Resources/TMP Settings.asset");
            if (settings)
            {
                var so = new SerializedObject(settings);
                var p = so.FindProperty("m_defaultFontAsset");
                if (p != null) { p.objectReferenceValue = fa; so.ApplyModifiedPropertiesWithoutUndo(); }
            }
        }

        static void SetupScene()
        {
            Dir("Assets/Scenes");
            if (!File.Exists(ScenePath))
            {
                var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
                // everything is built at runtime by AgentPartyApp (RuntimeInitializeOnLoadMethod)
                var go = new GameObject("AgentPartyApp");
                go.AddComponent<AgentPartyApp>();
                EditorSceneManager.SaveScene(scene, ScenePath);
            }
            EditorBuildSettings.scenes = new[] { new EditorBuildSettingsScene(ScenePath, true) };
        }

        static void SetupPlayer()
        {
            PlayerSettings.companyName = "AgentParty";
            PlayerSettings.productName = "AI谁是卧底";
            PlayerSettings.defaultScreenWidth = 1080;
            PlayerSettings.defaultScreenHeight = 1920;
            PlayerSettings.fullScreenMode = FullScreenMode.Windowed;
            PlayerSettings.resizableWindow = true;
            PlayerSettings.runInBackground = true;
            PlayerSettings.visibleInBackground = true;
            PlayerSettings.allowFullscreenSwitch = true;
        }

        static void WriteRuntimeConfig()
        {
            Dir("Assets/StreamingAssets");
            var pipeline = Path.GetFullPath(Path.Combine(Application.dataPath, "..", "..", "pipeline"));
            var json = "{\n  \"pipeline_dir\": " + Quote(pipeline) + ",\n  \"python\": \"python\"\n}\n";
            File.WriteAllText("Assets/StreamingAssets/agentparty.json", json);
        }

        static string Quote(string s) => "\"" + s.Replace("\\", "\\\\").Replace("\"", "\\\"") + "\"";

        /// <summary>Adds a 1080x1920 entry to the Game view's size list.</summary>
        static void AddGameViewSize()
        {
            try
            {
                var asm = typeof(Editor).Assembly;
                var sizesType = asm.GetType("UnityEditor.GameViewSizes");
                var single = typeof(ScriptableSingleton<>).MakeGenericType(sizesType);
                var instance = single.GetProperty("instance").GetValue(null);
                var group = sizesType.GetMethod("GetGroup").Invoke(instance, new object[] { (int)GameViewSizeGroupType.Standalone });
                var texts = (string[])group.GetType().GetMethod("GetDisplayTexts").Invoke(group, null);
                const string label = "抖音竖屏";
                if (texts.Any(t => t.StartsWith(label))) return;
                var sizeType = asm.GetType("UnityEditor.GameViewSize");
                var kind = asm.GetType("UnityEditor.GameViewSizeType");
                var ctor = sizeType.GetConstructor(new[] { kind, typeof(int), typeof(int), typeof(string) });
                var size = ctor.Invoke(new object[] { Enum.ToObject(kind, 1), 1080, 1920, label });
                group.GetType().GetMethod("AddCustomSize").Invoke(group, new[] { size });
                sizesType.GetMethod("SaveToHDD").Invoke(instance, null);
                Debug.Log("[AgentParty] added Game view size 1080x1920");
            }
            catch (Exception e) { Debug.LogWarning("[AgentParty] could not add Game view size: " + e.Message); }
        }

        [MenuItem("Agent Party/Build Windows")]
        public static void BuildWindows()
        {
            var opts = new BuildPlayerOptions
            {
                scenes = new[] { ScenePath },
                locationPathName = "Builds/Windows/AgentParty.exe",
                target = BuildTarget.StandaloneWindows64,
                options = BuildOptions.None,
            };
            var report = BuildPipeline.BuildPlayer(opts);
            Debug.Log($"[AgentParty] build {report.summary.result} {report.summary.totalSize / 1048576} MB");
            if (report.summary.result != UnityEditor.Build.Reporting.BuildResult.Succeeded) EditorApplication.Exit(1);
        }
    }
}
