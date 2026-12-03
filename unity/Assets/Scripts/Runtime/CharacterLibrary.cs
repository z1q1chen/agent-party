using System;
using System.Collections.Generic;
using UnityEngine;

namespace AgentParty
{
    /// <summary>
    /// Per-character look. Drop a .glb into Assets/Characters/&lt;id&gt;/ and the editor
    /// (CharacterModelImporter) fills <see cref="Entry.model"/>; otherwise a placeholder is built.
    /// </summary>
    [CreateAssetMenu(menuName = "Agent Party/Character Library")]
    public class CharacterLibrary : ScriptableObject
    {
        [Serializable]
        public class Entry
        {
            public string id;
            public Color color = Color.white;
            public Color accent = Color.black;
            public GameObject model;
            [Tooltip("Looping idle clip from the model (optional)")] public AnimationClip idleClip;
            [Tooltip("Looping talk clip from the model (optional)")] public AnimationClip talkClip;
            [Tooltip("Extra yaw so the model faces the camera")] public float yaw = 180f;
            [Tooltip("Height the model is scaled to (meters)")] public float height = 1.8f;
        }

        public List<Entry> entries = new List<Entry>();

        static CharacterLibrary _inst;
        public static CharacterLibrary Instance => _inst ? _inst : (_inst = Resources.Load<CharacterLibrary>("CharacterLibrary"));

        public Entry Get(string id)
        {
            var e = entries.Find(x => x.id == id);
            return e ?? Defaults(id);
        }

        public static Entry Defaults(string id)
        {
            switch (id)
            {
                case "K博士": return new Entry { id = id, color = new Color(1f, 0.55f, 0.2f), accent = new Color(1f, 0.93f, 0.85f) };
                case "G管家": return new Entry { id = id, color = new Color(0.62f, 0.72f, 0.85f), accent = new Color(0.2f, 0.9f, 1f) };
                case "缪缪": return new Entry { id = id, color = new Color(1f, 0.72f, 0.86f), accent = new Color(0.75f, 0.45f, 1f) };
                case "深深": return new Entry { id = id, color = new Color(0.25f, 0.5f, 1f), accent = new Color(0.75f, 0.9f, 1f) };
                case "千千": return new Entry { id = id, color = new Color(0.95f, 0.95f, 0.95f), accent = new Color(0.1f, 0.1f, 0.12f) };
                default: return new Entry { id = id, color = Color.HSVToRGB(Mathf.Abs(id.GetHashCode() % 360) / 360f, 0.6f, 1f) };
            }
        }

        public static Color ColorOf(string id) => Instance ? Instance.Get(id).color : Defaults(id).color;
    }
}
