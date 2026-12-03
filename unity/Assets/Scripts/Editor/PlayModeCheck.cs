using System;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace AgentParty.EditorTools
{
    /// <summary>
    /// Plays an episode in Editor play mode from the command line and exits when it ends:
    ///   Unity.exe -batchmode -projectPath unity -executeMethod AgentParty.EditorTools.PlayModeCheck.Run -playcheck
    ///             -episode &lt;id&gt; [-shotdir &lt;dir&gt;]
    /// Exit code 0 = played to the end without errors, 1 = errors were logged, 2 = timed out.
    /// </summary>
    [InitializeOnLoad]
    public static class PlayModeCheck
    {
        static double _start;
        static int _errors;

        static PlayModeCheck()
        {
            if (!Environment.GetCommandLineArgs().Contains("-playcheck")) return;
            EditorApplication.update += Tick;
            Application.logMessageReceived += (msg, stack, type) =>
            {
                if (type == LogType.Error || type == LogType.Exception) { _errors++; Console.WriteLine("[playcheck] " + msg); }
            };
        }

        public static void Run()
        {
            EditorSceneManager.OpenScene("Assets/Scenes/Stage.unity");
            EditorApplication.EnterPlaymode();
        }

        static void Tick()
        {
            if (!EditorApplication.isPlaying) return;
            if (_start == 0) _start = EditorApplication.timeSinceStartup;
            double t = EditorApplication.timeSinceStartup - _start;
            var p = UnityEngine.Object.FindAnyObjectByType<EpisodePlayer>();
            if (p && p.Current != null && !p.Playing && t > 10)
            {
                Debug.Log($"[AgentParty] playcheck: episode {p.Current.Id} played to the end in {t:0}s, errors={_errors}");
                EditorApplication.Exit(_errors > 0 ? 1 : 0);
            }
            if (t > 1200)
            {
                Debug.Log("[AgentParty] playcheck: timeout");
                EditorApplication.Exit(2);
            }
        }
    }
}
