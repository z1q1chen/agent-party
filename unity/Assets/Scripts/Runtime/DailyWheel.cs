using System;
using System.Collections;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using Newtonsoft.Json;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using Debug = UnityEngine.Debug;

namespace AgentParty
{
    /// <summary>"今日转盘": spin once a day for today's game + word pair, then launch the pipeline with it.</summary>
    public class DailyWheel : MonoBehaviour
    {
        public static readonly string[] Games = { "AI谁是卧底" };

        RectTransform _root, _wheel;
        TextMeshProUGUI _result, _cmd;
        Button _spinBtn, _runBtn;
        List<(int index, string[] pair)> _slots;
        bool _spinning;
        Action _onBack;
        Action<string> _onPlay;

        static string TodayKey => "wheel_" + DateTime.Now.ToString("yyyyMMdd");

        public static DailyWheel Create(Transform canvas, Action onBack, Action<string> onPlay)
        {
            var rt = UI.Rect("DailyWheel", canvas).Anchor(Vector2.zero, Vector2.one);
            var w = rt.gameObject.AddComponent<DailyWheel>();
            w._root = rt;
            w._onBack = onBack;
            w._onPlay = onPlay;
            w.Build();
            return w;
        }

        // ------------------------------------------------------------------ data
        public static List<string[]> LoadPairs()
        {
            var path = Path.Combine(AppConfig.PipelineDir, "words.json");
            try
            {
                if (File.Exists(path)) return JsonConvert.DeserializeObject<List<string[]>>(File.ReadAllText(path));
            }
            catch (Exception e) { Debug.LogWarning("words.json: " + e.Message); }
            return new List<string[]> { new[] { "饺子", "包子" }, new[] { "火锅", "麻辣烫" }, new[] { "奶茶", "咖啡" }, new[] { "微信", "QQ" } };
        }

        List<(int, string[])> TodaySlots()
        {
            var pairs = LoadPairs();
            var rnd = new System.Random(int.Parse(DateTime.Now.ToString("yyyyMMdd")));
            var idx = new List<int>();
            for (int i = 0; i < pairs.Count; i++) idx.Add(i);
            for (int i = idx.Count - 1; i > 0; i--) { int j = rnd.Next(i + 1); (idx[i], idx[j]) = (idx[j], idx[i]); }
            var list = new List<(int, string[])>();
            for (int i = 0; i < Mathf.Min(8, idx.Count); i++) list.Add((idx[i], pairs[idx[i]]));
            return list;
        }

        // ------------------------------------------------------------------ ui
        void Build()
        {
            var bg = UI.Panel(_root, "BG", new Color(0.05f, 0.02f, 0.1f, 0.88f));
            bg.rectTransform.Anchor(Vector2.zero, Vector2.one);
            var title = UI.Text(_root, "Title", "今日转盘", 110, Color.white).Outline(new Color(0.6f, 0.1f, 0.5f), 0.22f);
            title.rectTransform.Place(new Vector2(0.5f, 1), new Vector2(1000, 160), new Vector2(0, -170));
            var date = UI.Text(_root, "Date", DateTime.Now.ToString("yyyy年M月d日") + "　今天玩什么？", 42, new Color(1f, 0.85f, 0.3f));
            date.rectTransform.Place(new Vector2(0.5f, 1), new Vector2(1000, 70), new Vector2(0, -280));

            _slots = TodaySlots();
            _wheel = UI.Rect("Wheel", _root).Place(new Vector2(0.5f, 0.56f), new Vector2(880, 880));
            var rim = UI.Panel(_root, "Rim", new Color(1f, 0.82f, 0.2f), UI.Circle);
            rim.type = Image.Type.Simple;
            rim.rectTransform.Place(new Vector2(0.5f, 0.56f), new Vector2(920, 920));
            rim.transform.SetSiblingIndex(_wheel.GetSiblingIndex());
            int n = _slots.Count;
            var colors = new[] { new Color(1f, 0.33f, 0.62f), new Color(0.3f, 0.6f, 1f), new Color(1f, 0.6f, 0.2f), new Color(0.55f, 0.35f, 0.95f), new Color(0.2f, 0.75f, 0.6f), new Color(0.95f, 0.3f, 0.35f), new Color(0.25f, 0.75f, 0.95f), new Color(0.85f, 0.45f, 0.9f) };
            for (int i = 0; i < n; i++)
            {
                var seg = UI.Panel(_wheel, "Seg" + i, colors[i % colors.Length], UI.Circle);
                seg.type = Image.Type.Filled;
                seg.fillMethod = Image.FillMethod.Radial360;
                seg.fillOrigin = (int)Image.Origin360.Top;
                seg.fillClockwise = true;
                seg.fillAmount = 1f / n;
                seg.rectTransform.Anchor(Vector2.zero, Vector2.one);
                // segment i spans clockwise from angle i*360/n (measured clockwise from the top)
                seg.rectTransform.localRotation = Quaternion.Euler(0, 0, -i * 360f / n);
                var labelHolder = UI.Rect("L" + i, _wheel).Place(new Vector2(0.5f, 0.5f), new Vector2(10, 10));
                labelHolder.localRotation = Quaternion.Euler(0, 0, -(i + 0.5f) * 360f / n);
                var lbl = UI.Text(labelHolder, "T", $"{_slots[i].pair[0]}\n<size=70%>vs</size>\n{_slots[i].pair[1]}", 38, Color.white).Outline(new Color(0, 0, 0, 0.6f), 0.2f);
                lbl.rectTransform.Place(new Vector2(0.5f, 0.5f), new Vector2(220, 200), new Vector2(0, 280));
                lbl.lineSpacing = -18;
            }
            var hub = UI.Panel(_root, "Hub", new Color(0.1f, 0.05f, 0.18f), UI.Circle);
            hub.type = Image.Type.Simple;
            hub.rectTransform.Place(new Vector2(0.5f, 0.56f), new Vector2(200, 200));
            UI.Text(hub.transform, "T", Games[0].Replace("AI", "AI\n"), 34, Color.white);
            var pointer = UI.Text(_root, "Pointer", "▼", 120, new Color(1f, 0.95f, 0.9f)).Outline(new Color(0.6f, 0.1f, 0.3f), 0.25f);
            pointer.rectTransform.Place(new Vector2(0.5f, 0.56f), new Vector2(160, 160), new Vector2(0, 470));

            _result = UI.Text(_root, "Result", "", 52, Color.white);
            _result.rectTransform.Place(new Vector2(0.5f, 0), new Vector2(1000, 160), new Vector2(0, 560));
            _spinBtn = UI.Button(_root, "转 动", Spin, new Color(1f, 0.35f, 0.55f), 56);
            ((RectTransform)_spinBtn.transform).Place(new Vector2(0.5f, 0), new Vector2(440, 120), new Vector2(0, 410));
            _runBtn = UI.Button(_root, "用这个词对跑新局", RunPipeline, new Color(0.3f, 0.55f, 1f), 46);
            ((RectTransform)_runBtn.transform).Place(new Vector2(0.5f, 0), new Vector2(640, 120), new Vector2(0, 270));
            _cmd = UI.Text(_root, "Cmd", "", 26, new Color(1, 1, 1, 0.7f));
            _cmd.rectTransform.Place(new Vector2(0.5f, 0), new Vector2(1020, 120), new Vector2(0, 160));
            var back = UI.Button(_root, "返回", () => _onBack?.Invoke(), new Color(1, 1, 1, 0.15f), 40);
            ((RectTransform)back.transform).Place(new Vector2(0, 1), new Vector2(200, 90), new Vector2(140, -70));
            Refresh();
        }

        void Refresh()
        {
            var saved = PlayerPrefs.GetString(TodayKey, "");
            if (!string.IsNullOrEmpty(saved))
            {
                var s = JsonConvert.DeserializeObject<Saved>(saved);
                int slot = _slots.FindIndex(x => x.index == s.index);
                if (slot >= 0) _wheel.localRotation = Quaternion.Euler(0, 0, (slot + 0.5f) * 360f / _slots.Count);
                _result.text = $"今日游戏：<color=#FFD24A>{s.game}</color>\n今日词对：<color=#7FE3FF>{s.a}</color> / <color=#FF6B8A>{s.b}</color>";
                _spinBtn.gameObject.SetActive(false);
                _runBtn.gameObject.SetActive(true);
                _cmd.text = "命令：" + CommandLine(s.index);
            }
            else
            {
                _result.text = "每天只能转一次哦";
                _spinBtn.gameObject.SetActive(true);
                _runBtn.gameObject.SetActive(false);
                _cmd.text = "";
            }
        }

        class Saved { public string game, a, b; public int index; }

        void Spin()
        {
            if (_spinning) return;
            StartCoroutine(SpinRoutine());
        }

        IEnumerator SpinRoutine()
        {
            _spinning = true;
            _spinBtn.gameObject.SetActive(false);
            int n = _slots.Count;
            int pick = UnityEngine.Random.Range(0, n);
            float start = _wheel.localEulerAngles.z;
            float jitter = UnityEngine.Random.Range(-0.35f, 0.35f) * 360f / n;
            // wheel rotation +z is counter-clockwise; slot k sits under the pointer at z = (k + 0.5) * 360/n
            float end = (pick + 0.5f) * 360f / n + jitter;
            float total = 360f * 6 + Mathf.Repeat(end - start, 360f);
            const float dur = 5f;
            float t = 0;
            while (t < dur)
            {
                t += Time.unscaledDeltaTime;
                float k = 1 - Mathf.Pow(1 - Mathf.Clamp01(t / dur), 4);
                _wheel.localRotation = Quaternion.Euler(0, 0, start + total * k);
                yield return null;
            }
            var p = _slots[pick];
            var saved = new Saved { game = Games[UnityEngine.Random.Range(0, Games.Length)], a = p.pair[0], b = p.pair[1], index = p.index };
            PlayerPrefs.SetString(TodayKey, JsonConvert.SerializeObject(saved));
            PlayerPrefs.Save();
            _spinning = false;
            Refresh();
        }

        static string CommandLine(int index) =>
            $"cd \"{AppConfig.PipelineDir}\" && {AppConfig.Python} run_episode.py --pair-index {index}";

        // ------------------------------------------------------------------ pipeline
        Process _proc;
        readonly System.Collections.Concurrent.ConcurrentQueue<string> _lines = new System.Collections.Concurrent.ConcurrentQueue<string>();
        readonly List<string> _tail = new List<string>();
        string _doneId;
        int _exitCode = int.MinValue;

        void RunPipeline()
        {
            if (_proc != null) return;
            var saved = JsonConvert.DeserializeObject<Saved>(PlayerPrefs.GetString(TodayKey, "{}"));
            if (saved == null || string.IsNullOrEmpty(saved.a)) return;
            try
            {
                var psi = new ProcessStartInfo(AppConfig.Python, $"-u run_episode.py --pair-index {saved.index}")
                {
                    UseShellExecute = false,
                    CreateNoWindow = true,
                    RedirectStandardOutput = true,
                    RedirectStandardError = true,
                    StandardOutputEncoding = System.Text.Encoding.UTF8,
                    StandardErrorEncoding = System.Text.Encoding.UTF8,
                    WorkingDirectory = AppConfig.PipelineDir,
                };
                psi.EnvironmentVariables["PYTHONIOENCODING"] = "utf-8";
                _proc = new Process { StartInfo = psi, EnableRaisingEvents = true };
                _proc.OutputDataReceived += (_, a) => { if (a.Data != null) _lines.Enqueue(a.Data); };
                _proc.ErrorDataReceived += (_, a) => { if (a.Data != null) _lines.Enqueue("! " + a.Data); };
                _proc.Exited += (_, __) => _exitCode = _proc.ExitCode;
                _proc.Start();
                _proc.BeginOutputReadLine();
                _proc.BeginErrorReadLine();
                _runBtn.interactable = false;
                _cmd.text = "AI 们正在开局…（约 1-3 分钟）";
            }
            catch (Exception e)
            {
                _proc = null;
                _cmd.text = "启动失败，请手动运行：\n" + CommandLine(saved.index) + "\n" + e.Message;
            }
        }

        void Update()
        {
            bool changed = false;
            while (_lines.TryDequeue(out var l))
            {
                if (l.StartsWith("done: ")) _doneId = l.Substring(6).Split(' ')[0].Trim();
                if (string.IsNullOrWhiteSpace(l)) continue;
                _tail.Add(l.Trim());
                if (_tail.Count > 3) _tail.RemoveAt(0);
                changed = true;
            }
            if (changed && _proc != null) _cmd.text = "AI 们正在开局…\n<size=85%>" + string.Join("\n", _tail) + "</size>";
            if (_proc != null && _exitCode != int.MinValue && _lines.IsEmpty)
            {
                int code = _exitCode;
                _proc.Dispose();
                _proc = null;
                _exitCode = int.MinValue;
                _runBtn.interactable = true;
                if (code == 0 && !string.IsNullOrEmpty(_doneId))
                {
                    var dir = Path.Combine(Episode.Root, _doneId);
                    _cmd.text = "新的一局准备好了：" + _doneId;
                    if (Directory.Exists(dir)) _onPlay?.Invoke(dir);
                }
                else _cmd.text = $"运行失败（退出码 {code}）：\n<size=85%>{string.Join("\n", _tail)}</size>";
            }
        }

        void OnDestroy()
        {
            // keep the pipeline running if the page closes; it still publishes into StreamingAssets
            _proc = null;
        }
    }

    /// <summary>Paths written by the editor setup into StreamingAssets/agentparty.json.</summary>
    public static class AppConfig
    {
        class Data { public string pipeline_dir, python; }
        static Data _d;

        static Data D
        {
            get
            {
                if (_d != null) return _d;
                var p = Path.Combine(Application.streamingAssetsPath, "agentparty.json");
                try { if (File.Exists(p)) _d = JsonConvert.DeserializeObject<Data>(File.ReadAllText(p)); }
                catch { /* fall through */ }
                return _d ??= new Data();
            }
        }

        public static string PipelineDir => string.IsNullOrEmpty(D.pipeline_dir)
            ? Path.GetFullPath(Path.Combine(Application.dataPath, "..", "..", "pipeline"))
            : D.pipeline_dir;

        public static string Python => string.IsNullOrEmpty(D.python) ? "python" : D.python;
    }
}
