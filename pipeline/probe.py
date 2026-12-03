"""Probe which chat models this gateway key can call (tiny requests)."""
import re
import sys
from concurrent.futures import ThreadPoolExecutor

import requests

import gateway

sys.stdout.reconfigure(encoding="utf-8")
VENDORS = ["anthropic", "openai", "meta", "alibaba", "deepseek", "moonshotai", "zai", "google", "xai", "mistral"]
SKIP = ("batch", "embedding", "transcribe", "realtime", "image", "tts", "whisper", "codex", "contributor", "-vl", "vision", "legal", "safeguard", "live")


def ver(i):
    nums = re.findall(r"\d+", i.split("/", 1)[1])
    return [int(x) for x in nums if len(x) < 4]


models = [m for m in gateway.list_models() if m.get("type", "language") == "language"]
cands = []
for v in VENDORS:
    ids = [m["id"] for m in models if m["id"].startswith(v + "/") and not any(s in m["id"] for s in SKIP)]
    ids.sort(key=ver, reverse=True)
    cands += ids[:4]
# a few known small / older ones that free tiers often include
for extra in ["openai/gpt-5-mini", "openai/gpt-5-nano", "openai/gpt-4.1-mini", "openai/gpt-4o-mini", "google/gemini-2.5-flash",
              "anthropic/claude-haiku-4.5", "deepseek/deepseek-v3.2", "alibaba/qwen3.5-flash", "meta/llama-4-maverick",
              "zai/glm-4.7-flash", "moonshotai/kimi-k2.5", "mistral/mistral-small", "xai/grok-4-fast"]:
    if extra not in cands and any(m["id"] == extra for m in models):
        cands.append(extra)


def probe(mid):
    r = requests.post(f"{gateway.BASE}/chat/completions", headers=gateway._headers(),
                      json={"model": mid, "messages": [{"role": "user", "content": "hi"}], "max_tokens": 5}, timeout=60)
    return mid, r.status_code, (r.text[:120] if r.status_code != 200 else "")


with ThreadPoolExecutor(8) as ex:
    for mid, code, txt in ex.map(probe, cands):
        print(("OK " if code == 200 else f"{code} ") + mid + ("" if code == 200 else "  " + txt.replace("\n", " ")[:90]))
