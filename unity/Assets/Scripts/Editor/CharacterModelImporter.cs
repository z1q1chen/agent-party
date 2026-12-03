using System.IO;
using System.Linq;
using UnityEditor;
using UnityEngine;

namespace AgentParty.EditorTools
{
    /// <summary>
    /// When a .glb/.gltf/.fbx lands in Assets/Characters/&lt;id&gt;/, hook it into Resources/CharacterLibrary
    /// so the stage uses it instead of the placeholder.
    /// </summary>
    public class CharacterModelImporter : AssetPostprocessor
    {
        const string LibPath = "Assets/Resources/CharacterLibrary.asset";
        static readonly string[] Exts = { ".glb", ".gltf", ".fbx" };

        static void OnPostprocessAllAssets(string[] imported, string[] deleted, string[] moved, string[] movedFrom)
        {
            if (imported.Concat(deleted).Concat(moved).Concat(movedFrom).Any(p => p.StartsWith("Assets/Characters/") && Exts.Contains(Path.GetExtension(p).ToLowerInvariant())))
                EditorApplication.delayCall += Refresh;
        }

        [MenuItem("Agent Party/Refresh Character Models")]
        public static void Refresh()
        {
            var lib = AssetDatabase.LoadAssetAtPath<CharacterLibrary>(LibPath);
            if (!lib)
            {
                Directory.CreateDirectory("Assets/Resources");
                lib = ScriptableObject.CreateInstance<CharacterLibrary>();
                AssetDatabase.CreateAsset(lib, LibPath);
            }
            foreach (var id in new[] { "K博士", "G管家", "缪缪", "深深", "千千" })
            {
                var e = lib.entries.Find(x => x.id == id);
                if (e == null) { e = CharacterLibrary.Defaults(id); lib.entries.Add(e); }
                var dir = $"Assets/Characters/{id}";
                GameObject model = null;
                if (AssetDatabase.IsValidFolder(dir))
                {
                    var file = Directory.GetFiles(dir).Where(f => Exts.Contains(Path.GetExtension(f).ToLowerInvariant())).OrderBy(f => f).FirstOrDefault();
                    if (file != null) model = AssetDatabase.LoadAssetAtPath<GameObject>(file.Replace('\\', '/'));
                }
                if (e.model != model) Debug.Log($"[AgentParty] {id}: {(model ? AssetDatabase.GetAssetPath(model) : "placeholder")}");
                e.model = model;
                e.idleClip = e.talkClip = null;
                if (model)
                {
                    var clips = AssetDatabase.LoadAllAssetsAtPath(AssetDatabase.GetAssetPath(model))
                        .OfType<AnimationClip>().Where(c => !c.name.StartsWith("__preview")).ToList();
                    bool Has(AnimationClip c, params string[] keys) => keys.Any(k => c.name.ToLowerInvariant().Contains(k));
                    e.idleClip = clips.FirstOrDefault(c => Has(c, "idle", "stand", "breath", "wait")) ?? clips.FirstOrDefault(c => !Has(c, "talk", "speak", "say"));
                    e.talkClip = clips.FirstOrDefault(c => Has(c, "talk", "speak", "say", "chat"));
                    if (clips.Count > 0) Debug.Log($"[AgentParty] {id}: clips [{string.Join(", ", clips.Select(c => c.name))}] idle={e.idleClip?.name} talk={e.talkClip?.name}");
                }
            }
            EditorUtility.SetDirty(lib);
            AssetDatabase.SaveAssets();
        }
    }
}
