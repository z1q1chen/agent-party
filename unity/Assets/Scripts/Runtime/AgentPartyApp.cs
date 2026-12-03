using System.IO;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace AgentParty
{
    /// <summary>Entry point: builds the stage and UI, owns the menu / playback / daily-wheel screens.</summary>
    public class AgentPartyApp : MonoBehaviour
    {
        Stage _stage;
        Hud _hud;
        EpisodePlayer _player;
        RectTransform _canvas, _menu, _list;
        DailyWheel _wheel;
        bool _paused;
        TextMeshProUGUI _pauseLabel;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Boot()
        {
            if (FindAnyObjectByType<AgentPartyApp>()) return;
            new GameObject("AgentPartyApp").AddComponent<AgentPartyApp>();
        }

        void Start()
        {
            Application.targetFrameRate = 60;
            QualitySettings.vSyncCount = 1;
            _stage = Stage.Create();

            var cgo = new GameObject("Canvas", typeof(Canvas), typeof(CanvasScaler), typeof(GraphicRaycaster));
            var canvas = cgo.GetComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            var scaler = cgo.GetComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1080, 1920);
            scaler.matchWidthOrHeight = 0.5f;
            _canvas = (RectTransform)cgo.transform;
            if (!FindAnyObjectByType<EventSystem>())
                new GameObject("EventSystem", typeof(EventSystem), typeof(StandaloneInputModule));

            _hud = Hud.Create(_canvas, _stage);
            _player = EpisodePlayer.Create(_stage, _hud);
            _player.ShowInner = PlayerPrefs.GetInt("showInner", 1) == 1;
            _player.GodView = PlayerPrefs.GetInt("godView", 1) == 1;

            _pauseLabel = UI.Text(_canvas, "Paused", "暂停中", 90, Color.white).Outline(Color.black, 0.25f);
            _pauseLabel.rectTransform.Place(new Vector2(0.5f, 0.5f), new Vector2(800, 200));
            _pauseLabel.gameObject.SetActive(false);

            _stage.SetCast(new[] { "K博士", "G管家", "缪缪", "深深", "千千" });
            BuildMenu();
            ShowMenu();

            // command line: -episode <id> plays it right away (handy for recording)
            var args = System.Environment.GetCommandLineArgs();
            for (int i = 0; i < args.Length - 1; i++)
            {
                if (args[i] == "-episode")
                {
                    var dir = Path.Combine(Episode.Root, args[i + 1]);
                    if (Directory.Exists(dir)) PlayEpisode(dir);
                }
                // -shotdir <dir> [-shotevery 3]: periodic screenshots, quits when playback ends (for checks)
                if (args[i] == "-shotdir") StartCoroutine(Shots(args[i + 1], args));
                if (args[i] == "-wheel") ShowWheel();
            }
        }

        System.Collections.IEnumerator Shots(string dir, string[] args)
        {
            Directory.CreateDirectory(dir);
            float every = 3f;
            for (int i = 0; i < args.Length - 1; i++)
                if (args[i] == "-shotevery") float.TryParse(args[i + 1], out every);
            int n = 0;
            yield return new WaitForSeconds(1.5f);
            while (true)
            {
                ScreenCapture.CaptureScreenshot(Path.Combine(dir, $"shot_{n++:000}.png"));
                yield return new WaitForSecondsRealtime(every);
                if (_player.Current != null && !_player.Playing && n > 2)
                {
                    yield return new WaitForSecondsRealtime(2f);
                    ScreenCapture.CaptureScreenshot(Path.Combine(dir, $"shot_{n++:000}.png"));
                    yield return new WaitForSecondsRealtime(1f);
                    Application.Quit();
                }
                if (_player.Current == null && n > 3) { Application.Quit(); yield break; }
            }
        }

        // ------------------------------------------------------------------ menu
        void BuildMenu()
        {
            _menu = UI.Rect("Menu", _canvas).Anchor(Vector2.zero, Vector2.one);
            var shade = UI.Panel(_menu, "Shade", new Color(0.04f, 0.01f, 0.08f, 0.55f));
            shade.rectTransform.Anchor(Vector2.zero, Vector2.one);
            var title = UI.Text(_menu, "Title", "<color=#FFD24A>AI</color> 谁是卧底", 130, Color.white).Outline(new Color(0.6f, 0.1f, 0.5f), 0.22f);
            title.rectTransform.Place(new Vector2(0.5f, 1), new Vector2(1000, 180), new Vector2(0, -230));
            var sub = UI.Text(_menu, "Sub", "五个 AI 同台，谁在说谎？", 46, new Color(1, 1, 1, 0.85f));
            sub.rectTransform.Place(new Vector2(0.5f, 1), new Vector2(1000, 80), new Vector2(0, -350));

            var panel = UI.Panel(_menu, "Panel", new Color(0.08f, 0.04f, 0.15f, 0.88f));
            panel.rectTransform.Place(new Vector2(0.5f, 0), new Vector2(960, 900), new Vector2(0, 60), new Vector2(0.5f, 0));
            var head = UI.Text(panel.transform, "Head", "选择一局回放", 44, new Color(1f, 0.85f, 0.3f), TextAlignmentOptions.TopLeft);
            head.rectTransform.Anchor(Vector2.zero, Vector2.one, new Vector2(40, 0), new Vector2(-40, -30));
            var refresh = UI.Button(panel.transform, "刷新", RefreshList, new Color(1, 1, 1, 0.15f), 34);
            ((RectTransform)refresh.transform).Place(new Vector2(1, 1), new Vector2(150, 70), new Vector2(-110, -60));

            _list = UI.Rect("List", panel.transform).Anchor(Vector2.zero, Vector2.one, new Vector2(36, 290), new Vector2(-36, -110));
            var vl = _list.gameObject.AddComponent<VerticalLayoutGroup>();
            vl.spacing = 14;
            vl.childForceExpandHeight = false;
            vl.childControlHeight = true;
            vl.childControlWidth = true;

            var t1 = UI.Toggle(panel.transform, "显示心声（内心独白）", _player.ShowInner, v => { _player.ShowInner = v; PlayerPrefs.SetInt("showInner", v ? 1 : 0); });
            ((RectTransform)t1.transform).Place(new Vector2(0, 0), new Vector2(430, 80), new Vector2(40, 180), new Vector2(0, 0));
            var t2 = UI.Toggle(panel.transform, "上帝视角（显示词）", _player.GodView, v => { _player.GodView = v; PlayerPrefs.SetInt("godView", v ? 1 : 0); });
            ((RectTransform)t2.transform).Place(new Vector2(1, 0), new Vector2(420, 80), new Vector2(-40, 180), new Vector2(1, 0));
            var wheel = UI.Button(panel.transform, "今日转盘", ShowWheel, new Color(1f, 0.35f, 0.55f), 48);
            ((RectTransform)wheel.transform).Place(new Vector2(0.5f, 0), new Vector2(880, 120), new Vector2(0, 40), new Vector2(0.5f, 0));
            RefreshList();
        }

        void RefreshList()
        {
            for (int i = _list.childCount - 1; i >= 0; i--) Destroy(_list.GetChild(i).gameObject);
            var eps = Episode.List();
            if (eps.Count == 0)
            {
                var t = UI.Text(_list, "Empty", "还没有对局。先运行 pipeline：\npython run_episode.py", 36, new Color(1, 1, 1, 0.7f));
                t.gameObject.AddComponent<LayoutElement>().preferredHeight = 160;
                return;
            }
            int shown = 0;
            foreach (var dir in eps)
            {
                if (shown++ >= 6) break;
                string label = Path.GetFileName(dir);
                try
                {
                    var ep = Episode.Load(dir);
                    label = $"{label}　<color=#7FE3FF>{ep.civ_word}</color>/<color=#FF6B8A>{ep.uc_word}</color>" +
                            (ep.commentary != null ? $"\n<size=70%>{ep.commentary.title}</size>" : "");
                }
                catch { label += "（读取失败）"; }
                var d = dir;
                var b = UI.Button(_list, label, () => PlayEpisode(d), new Color(0.3f, 0.2f, 0.5f, 0.9f), 34);
                b.gameObject.AddComponent<LayoutElement>().preferredHeight = 108;
            }
        }

        void ShowMenu()
        {
            _player.Stop();
            SetPaused(false);
            _hud.HideAll();
            _hud.Root.gameObject.SetActive(false);
            if (_wheel) Destroy(_wheel.gameObject);
            _menu.gameObject.SetActive(true);
            _stage.SetCast(new[] { "K博士", "G管家", "缪缪", "深深", "千千" });
            Cursor.visible = true;
            RefreshList();
        }

        void ShowWheel()
        {
            _menu.gameObject.SetActive(false);
            _wheel = DailyWheel.Create(_canvas, ShowMenu, PlayEpisode);
        }

        void PlayEpisode(string dir)
        {
            Episode ep;
            try { ep = Episode.Load(dir); }
            catch (System.Exception e) { Debug.LogError(e); return; }
            _menu.gameObject.SetActive(false);
            if (_wheel) Destroy(_wheel.gameObject);
            _hud.Root.gameObject.SetActive(true);
            Cursor.visible = false;
            _player.Play(ep);
        }

        void SetPaused(bool p)
        {
            _paused = p;
            Time.timeScale = p ? 0 : 1;
            AudioListener.pause = p;
            if (_pauseLabel) _pauseLabel.gameObject.SetActive(p);
        }

        void Update()
        {
            bool inPlayback = _hud && _hud.Root.gameObject.activeSelf;
            if (!inPlayback) return;
            if (Input.GetKeyDown(KeyCode.Space)) SetPaused(!_paused);
            if (Input.GetKeyDown(KeyCode.R) && _player.Current != null)
            {
                SetPaused(false);
                var ep = Episode.Load(_player.Current.Dir);
                _player.Play(ep);
            }
            if (Input.GetKeyDown(KeyCode.I)) { _player.ShowInner = !_player.ShowInner; if (!_player.ShowInner) _hud.HideInner(); }
            if (Input.GetKeyDown(KeyCode.G)) _player.GodView = !_player.GodView;
            if (Input.GetKeyDown(KeyCode.Escape)) ShowMenu();
        }
    }
}
