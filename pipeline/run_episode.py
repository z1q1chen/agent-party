"""One-shot: play a game, voice it, publish it to the Unity player.

  python run_episode.py                    # random pair
  python run_episode.py --pair 饺子 包子
  python run_episode.py --pair-index 3     # what the Unity daily wheel calls
"""
import shutil
import subprocess
import sys
from pathlib import Path

HERE = Path(__file__).resolve().parent
ROOT = HERE.parent
UNITY_EPISODES = ROOT / "unity" / "Assets" / "StreamingAssets" / "episodes"


BUILD_EPISODES = ROOT / "unity" / "Builds" / "Windows" / "AgentParty_Data" / "StreamingAssets" / "episodes"


def publish(ep_dir: Path):
    """Copy into the editor's StreamingAssets, and into the Windows build if one exists."""
    for root in (UNITY_EPISODES, BUILD_EPISODES):
        if not root.parent.exists():
            continue
        dst = root / ep_dir.name
        if dst.exists():
            shutil.rmtree(dst)
        shutil.copytree(ep_dir, dst)
        print(f"published -> {dst}")


def main():
    sys.stdout.reconfigure(encoding="utf-8")
    py = sys.executable
    env = {**__import__("os").environ, "PYTHONIOENCODING": "utf-8"}
    p = subprocess.Popen([py, "-u", str(HERE / "game.py"), *sys.argv[1:]], stdout=subprocess.PIPE,
                         text=True, encoding="utf-8", env=env)
    last = ""
    for line in p.stdout:
        sys.stdout.write(line)
        if line.strip():
            last = line.strip()
    if p.wait() != 0:
        sys.exit(p.returncode)
    ep_id = last
    ep_dir = ROOT / "episodes" / ep_id
    subprocess.run([py, str(HERE / "tts.py"), str(ep_dir)], check=True)
    publish(ep_dir)
    print(f"done: {ep_id}  (Unity 菜单里点「刷新」即可看到)")


if __name__ == "__main__":
    main()
