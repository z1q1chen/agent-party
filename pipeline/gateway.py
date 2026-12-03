"""Vercel AI Gateway client (OpenAI-compatible). Never prints or stores the key."""
import os
import time

import requests

BASE = "https://ai-gateway.vercel.sh/v1"


def _key():
    k = os.environ.get("AI_GATEWAY_API_KEY")
    if not k and os.name == "nt":
        import winreg
        try:
            with winreg.OpenKey(winreg.HKEY_CURRENT_USER, "Environment") as h:
                k, _ = winreg.QueryValueEx(h, "AI_GATEWAY_API_KEY")
        except OSError:
            k = None
    if not k:
        raise SystemExit("AI_GATEWAY_API_KEY not found (process env or HKCU\\Environment)")
    return k


def _headers():
    return {"Authorization": f"Bearer {_key()}", "Content-Type": "application/json"}


def list_models():
    r = requests.get(f"{BASE}/models", headers=_headers(), timeout=60)
    r.raise_for_status()
    return r.json().get("data", [])


USAGE = {}   # model -> [calls, prompt_tokens, completion_tokens]


def usage_report():
    try:
        price = {m["id"]: m.get("pricing", {}) for m in list_models()}
    except Exception:
        price = {}
    lines = []
    for m, (n, pi, po) in sorted(USAGE.items()):
        p = price.get(m, {})
        c = pi * float(p.get("input", 0) or 0) + po * float(p.get("output", 0) or 0)
        lines.append(f"  {m}: {n} calls, in {pi}, out {po}, ≈ ${c:.4f}")
    return "\n".join(lines)


def credits_used():
    """Total USD used on this gateway account (None if unavailable)."""
    try:
        r = requests.get(f"{BASE}/credits", headers=_headers(), timeout=30)
        return float(r.json()["total_used"])
    except Exception:
        return None


def chat(model, messages, temperature=0.9, max_tokens=6000, json_mode=True, retries=4):
    body = {"model": model, "messages": messages, "temperature": temperature,
            "max_tokens": max_tokens}
    # banter doesn't need deep reasoning: thinking tokens were most of the bill
    if model.startswith("openai/gpt-5"):
        body["reasoning_effort"] = "minimal" if "mini" in model or "nano" in model else "low"
    else:
        body["reasoning"] = {"enabled": False}
    if json_mode:
        body["response_format"] = {"type": "json_object"}
    last = None
    for attempt in range(retries):
        try:
            r = requests.post(f"{BASE}/chat/completions", headers=_headers(), json=body, timeout=180)
            if r.status_code == 400:
                txt = r.text.lower()
                dropped = False
                for p in ("response_format", "temperature", "max_tokens", "reasoning_effort", "reasoning"):
                    if p in body and p in txt:
                        body.pop(p)
                        dropped = True
                if dropped:
                    continue
                raise RuntimeError(f"chat 400 for {model}: {r.text[:300]}")
            if r.status_code >= 500 or r.status_code == 429:
                last = f"HTTP {r.status_code}: {r.text[:300]}"
                time.sleep(2 * (attempt + 1))
                continue
            if r.status_code >= 400:
                raise RuntimeError(f"chat HTTP {r.status_code} for {model}: {r.text[:300]}")
            js = r.json()
            u = js.get("usage") or {}
            s = USAGE.setdefault(model, [0, 0, 0])
            s[0] += 1
            s[1] += u.get("prompt_tokens", 0)
            s[2] += u.get("completion_tokens", 0)
            return js["choices"][0]["message"].get("content") or ""
        except requests.RequestException as e:
            last = str(e)[:300]
            time.sleep(2 * (attempt + 1))
    raise RuntimeError(f"chat failed for {model}: {last}")
