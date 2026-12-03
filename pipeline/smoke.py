"""Quick check that every configured model answers in JSON."""
import json
import sys
from pathlib import Path

import gateway

sys.stdout.reconfigure(encoding="utf-8")
cfg = json.loads((Path(__file__).parent / "config.json").read_text(encoding="utf-8"))
for p in cfg["players"]:
    try:
        out = gateway.chat(p["model"], [{"role": "user", "content": '只输出JSON：{"hi": "用你的风格说一句中文问候"}'}])
        print(p["id"], p["model"], "->", out.strip().replace("\n", " ")[:120])
    except Exception as e:
        print(p["id"], p["model"], "FAILED", e)
