using System;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.Recorder;
using UnityEditor.Recorder.Encoder;
using UnityEditor.Recorder.Input;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace AgentParty.EditorTools
{
    /// <summary>
    /// Records one episode to an MP4 (1080x1920, 30 fps, with audio) using Unity Recorder, then quits.
    /// Needs the Editor UI (no -batchmode):
    ///   Unity.exe -projectPath unity -executeMethod AgentParty.EditorTools.EpisodeRecorder.Run
    ///             -record &lt;outFileWithoutExt&gt; -episode &lt;id&gt;
    /// </summary>
    [InitializeOnLoad]
    public static class EpisodeRecorder
    {
        static RecorderController _rc;
        static double _start;
        static bool _stopping;

        static string Arg(string name)
        {
            var a = Environment.GetCommandLineArgs();
            int i = Array.IndexOf(a, name);
            return i >= 0 && i + 1 < a.Length ? a[i + 1] : null;
        }

        static EpisodeRecorder()
        {
            if (Arg("-record") == null) return;
            EditorApplication.playModeStateChanged += s =>
            {
                if (s == PlayModeStateChange.EnteredPlayMode) StartRecording();
            };
            EditorApplication.update += Tick;
        }

        public static void Run()
        {
            PlayerPrefs.SetInt("showInner", 1);
            PlayerPrefs.SetInt("godView", 1);
            PlayerPrefs.Save();
            EditorSceneManager.OpenScene("Assets/Scenes/Stage.unity");
            EditorApplication.EnterPlaymode();
        }

        static void StartRecording()
        {
            var outFile = Arg("-record");
            Directory.CreateDirectory(Path.GetDirectoryName(outFile));
            var cs = ScriptableObject.CreateInstance<RecorderControllerSettings>();
            var movie = ScriptableObject.CreateInstance<MovieRecorderSettings>();
            movie.name = "Episode";
            movie.Enabled = true;
            movie.EncoderSettings = new CoreEncoderSettings
            {
                Codec = CoreEncoderSettings.OutputCodec.MP4,
                EncodingQuality = CoreEncoderSettings.VideoEncodingQuality.High,
            };
            movie.ImageInputSettings = new GameViewInputSettings { OutputWidth = 1080, OutputHeight = 1920 };
            movie.AudioInputSettings.PreserveAudio = true;
            movie.OutputFile = outFile;
            cs.AddRecorderSettings(movie);
            cs.SetRecordModeToManual();
            cs.FrameRatePlayback = FrameRatePlayback.Constant;
            cs.FrameRate = 30;
            cs.CapFrameRate = true;
            _rc = new RecorderController(cs);
            _rc.PrepareRecording();
            _rc.StartRecording();
            _start = 0;
            Debug.Log("[AgentParty] recording → " + outFile + ".mp4");
        }

        static void Tick()
        {
            if (!EditorApplication.isPlaying || _rc == null || _stopping) return;
            if (_start == 0) _start = Time.time + 0.001;
            var p = UnityEngine.Object.FindAnyObjectByType<EpisodePlayer>();
            bool done = p && p.Current != null && !p.Playing && Time.time - _start > 10;
            if (done && _doneAt < 0) _doneAt = Time.time;
            // hold the result screen for 4 s of game time, then stop
            if ((_doneAt >= 0 && Time.time - _doneAt > 4f) || Time.time - _start > 900)
            {
                _stopping = true;
                _rc.StopRecording();
                Debug.Log($"[AgentParty] recording stopped at game time {Time.time:0.0}s");
                EditorApplication.delayCall += () => EditorApplication.Exit(0);
            }
        }

        static float _doneAt = -1;
    }
}
