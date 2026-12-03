"""Voice an episode with edge-tts.

Usage: python tts.py <episode dir or game.json> [--force]
Writes audio/NNN_<who>.mp3 and adds "audio", "duration" (seconds), "host_text" to events in game.json.
"""
import argparse
import asyncio
import json
import sys
from pathlib import Path

import edge_tts

HERE = Path(__file__).resolve().parent
# edge-tts streams audio-24khz-48kbitrate-mono-mp3 → 6000 bytes per second
BYTES_PER_SEC = 48000 / 8


def host_text(e, game, first_round):
    t = e["type"]
    if t == "round_start":
        intro = "欢迎来到AI谁是卧底！五位AI选手已就位，" if e["round"] == first_round else ""
        return f"{intro}第{e['round']}轮，开始！"
    if t == "eliminated":
        return f"{e['player']}出局！{e['player']}……{'是卧底！' if e['is_undercover'] else '不是卧底！'}"
    if t == "brawl_start":
        return "描述结束！进入混战环节，开怼！"
    if t == "no_elim":
        return "平票！本轮无人出局！"
    if t == "tally" and e.get("stage") == "main" and len(e.get("top", [])) > 1:
        return f"出现平票！{'、'.join(e['top'])}进入PK！"
    if t == "end":
        side = "平民" if game["winner"] == "civilians" else "卧底"
        return (f"游戏结束！卧底就是{game['undercover']}！{side}获胜！"
                f"平民词是{game['civ_word']}，卧底词是{game['uc_word']}！")
    return None


def line_for(e, game, first_round):
    """Return (speaker, text) or None."""
    t = e["type"]
    if t in ("speak", "pk", "last_words", "interject", "debate", "comeback"):
        return e["player"], e["speech"]
    if t == "vote":
        return e["player"], e["vote_speech"]
    h = host_text(e, game, first_round)
    if h:
        e["host_text"] = h
        return "host", h
    return None


async def synth(text, v, path, sem):
    err = "empty output"
    async with sem:
        for attempt in range(4):
            try:
                c = edge_tts.Communicate(text, v["voice"], rate=v.get("rate", "+0%"), pitch=v.get("pitch", "+0Hz"))
                await c.save(str(path))
                if path.stat().st_size > 0:
                    return
            except Exception as ex:  # network hiccups
                err = ex
            await asyncio.sleep(1.5 * (attempt + 1))
        raise RuntimeError(f"tts failed for {path.name}: {err}")


async def run(game_path, force):
    game = json.loads(game_path.read_text(encoding="utf-8"))
    voices = json.loads((HERE / "voices.json").read_text(encoding="utf-8"))
    audio_dir = game_path.parent / "audio"
    audio_dir.mkdir(exist_ok=True)
    first_round = min((e["round"] for e in game["events"] if e["type"] == "round_start"), default=1)
    seat = {p["id"]: p["seat"] for p in game["players"]}
    # voices.json is keyed by the seat's character (stage art), so a model-named player keeps its old voice
    vkey = {p["id"]: p.get("character") or p["id"] for p in game["players"]}
    vkey["host"] = "host"
    sem = asyncio.Semaphore(4)
    jobs = []
    for i, e in enumerate(game["events"]):
        ln = line_for(e, game, first_round)
        if not ln:
            continue
        who, text = ln
        name = f"{i:03d}_{'host' if who == 'host' else 'p' + str(seat[who])}_{e['type']}.mp3"
        path = audio_dir / name
        e["audio"] = f"audio/{name}"
        e["speaker"] = who
        if force or not path.exists() or path.stat().st_size == 0:
            jobs.append(synth(text, voices[vkey[who]], path, sem))
    await asyncio.gather(*jobs)
    for e in game["events"]:
        if "audio" in e:
            size = (game_path.parent / e["audio"]).stat().st_size
            e["duration"] = round(size / BYTES_PER_SEC, 3)
    game_path.write_text(json.dumps(game, ensure_ascii=False, indent=2), encoding="utf-8")
    total = sum(e.get("duration", 0) for e in game["events"])
    print(f"voiced {sum(1 for e in game['events'] if 'audio' in e)} lines, {total:.0f}s of audio -> {audio_dir}")


def main():
    ap = argparse.ArgumentParser()
    ap.add_argument("episode")
    ap.add_argument("--force", action="store_true")
    a = ap.parse_args()
    sys.stdout.reconfigure(encoding="utf-8")
    p = Path(a.episode)
    if p.is_dir():
        p = p / "game.json"
    asyncio.run(run(p, a.force))


if __name__ == "__main__":
    main()
