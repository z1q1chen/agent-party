# AI 谁是卧底 — Mac 上的环境搭建

这个包来自 Windows 上的 `D:\Development\agent-party`，包含 git 历史（`.git`）。
解压到任意位置即可，例如 `~/Development/agent-party`。

## 1. Unity

- 版本：**Unity 6000.0.38f1**（Unity 6）。在 Unity Hub → Installs → Install Editor → Archive 里找这个版本。
- 模块：**Mac Build Support (Mono 或 IL2CPP)**。Windows 构建的模块不用装。
- 打开 `unity/` 文件夹作为工程。第一次打开会重新生成 `Library/`，需要几分钟。
- 用到的包已经写在 `unity/Packages/manifest.json`，会自动安装：URP 17.0.3、glTFast 6.10.3、uGUI/TextMeshPro 2.0、Newtonsoft JSON、Unity Recorder 5.1.2。
- 打开后运行一次菜单 **Agent Party → Run Project Setup**。它会：
  - 重新写 `Assets/StreamingAssets/agentparty.json`。这个文件里现在是 Windows 路径 `D:\...\pipeline` 和 `python`，Setup 会改成 Mac 上的路径。
  - 重新烘焙 2D 立绘、配置 URP，并添加 Game 视图尺寸“抖音竖屏 1080x1920”。
- Setup 写进 `agentparty.json` 的 `"python"` 字段是 `python`，Mac 上要改成 `python3`（或 venv 里 python 的完整路径），每日转盘的“一键跑新局”才能用。改的地方：`Assets/Scripts/Editor/ProjectSetup.cs` 里的 `WriteRuntimeConfig`，或者 Setup 之后直接改 json。
- 构建：`ProjectSetup.BuildWindows` 只做 Windows 构建。Mac 上直接在 Editor 里 Play 和录屏就行；需要 Mac 构建的话用 File → Build Profiles → macOS。
- 字体：工程自带 `Assets/Fonts/HarmonyOS_Sans_SC_Bold.ttf`，TMP 字体资源是从它生成的动态字体。不依赖 Windows 的 msyh（微软雅黑）。
- 2D 立绘的源模型：`art/tripo/*.glb`，和 `unity/Assets/Characters/<名字>/` 里的副本。换模型后运行 **Agent Party → Bake Character Sprites** 重新烘焙。

## 2. Python 管线（`pipeline/`）

```bash
cd pipeline
python3 -m venv .venv && source .venv/bin/activate
pip install -r requirements.txt
```

- Python 3.11 或更新版本都可以。
- `edge-tts` 需要联网（微软在线 TTS），不需要 key。
- ffmpeg：管线本身不依赖它，录屏后压缩视频要用。`brew install ffmpeg`，或者用 `imageio-ffmpeg` 自带的二进制。

### API key

- 环境变量：**`AI_GATEWAY_API_KEY`**（Vercel AI Gateway）。包里没有 key，需要你自己在 Mac 上设置：
  ```bash
  echo 'export AI_GATEWAY_API_KEY="你的key"' >> ~/.zshrc && source ~/.zshrc
  ```
- `gateway.py` 在 Windows 上会额外去注册表读 key（`winreg`）。这段只在 Windows 上执行，Mac 上直接读环境变量。
- 从 Unity 每日转盘启动管线时，Unity 进程要能读到这个环境变量。如果是从 Unity Hub 启动的，可能读不到 `.zshrc` 里的变量。可以用 `launchctl setenv AI_GATEWAY_API_KEY "..."`，或者从终端启动 Unity Hub。

### 常用命令

```bash
python3 run_episode.py                     # 随机词对：跑局 + 配音 + 导入 Unity StreamingAssets
python3 run_episode.py --pair 火锅 麻辣烫
python3 game.py --pick-models              # 按网关上的最新模型重新选阵容（会覆盖 config.json）
python3 probe.py                           # 探测当前 key 能调用哪些模型
python3 tts.py ../episodes/<id>            # 只重新配音
```

- `config.json` 里现在是**临时阵容**（免费档能调用的模型），原阵容记在 `original_models` 里。
- 配音音色在 `voices.json`。

## 3. 需要从 Windows 改成 Mac 的地方

| 位置 | Windows 上的值 | Mac 上怎么改 |
| --- | --- | --- |
| `unity/Assets/StreamingAssets/agentparty.json` | `D:\Development\agent-party\pipeline`、`python` | 运行 Setup 自动改路径，`python` 改成 `python3` |
| `pipeline/run_episode.py` 的 `BUILD_EPISODES` | `unity/Builds/Windows/AgentParty_Data/...` | 只在有 Windows 构建时才会用到，Mac 上不存在这个路径就自动跳过 |
| 每日转盘启动 python | `python` | 同上，改成 `python3` |
| key 读取 | 用户环境变量 / 注册表 | `~/.zshrc` 的 `export`，加上 `launchctl setenv` |
| 字体 | 不依赖 msyh | 无需改 |

## 4. 录屏

- **推荐用 Unity Recorder**：脚本在 `Assets/Scripts/Editor/EpisodeRecorder.cs`，会录 1080x1920、30fps、带声音的 MP4，录完自动退出。
  ```bash
  /Applications/Unity/Hub/Editor/6000.0.38f1/Unity.app/Contents/MacOS/Unity \
    -projectPath unity -executeMethod AgentParty.EditorTools.EpisodeRecorder.Run \
    -record "$PWD/recordings/hotpot_full" -episode 20261203-003923
  ```
  或者在 Editor 里打开 Window → General → Recorder 手动录：选 Game View，分辨率 1080x1920，勾上 Audio。
- 压一个手机版：
  ```bash
  ffmpeg -i recordings/hotpot_full.mp4 -vf scale=720:1280 -c:v libx264 -crf 26 -preset slow -c:a aac -b:a 128k recordings/hotpot_phone.mp4
  ```

## 5. 已有内容

- `episodes/`：6 局对局，都有配音。混战新规则的是 `20261203-002645`、`20261203-003612`、`20261203-003923`（火锅 vs 麻辣烫，推荐）。
- `unity/Assets/StreamingAssets/episodes/`：导入给播放器用的副本。git 不跟踪这个文件夹，需要时可以重新运行 `run_episode.py` 发布，或者直接把 `episodes/<id>` 拷进去。
