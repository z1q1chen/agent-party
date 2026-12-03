"""AI 谁是卧底 — offline game runner.

Usage:
  python game.py                      # random word pair
  python game.py --pair 饺子 包子      # civilian word, undercover word
  python game.py --pick-models        # refresh config.json model ids from the gateway
  python game.py --seed 42
"""
import argparse
import json
import random
import re
import sys
import time
from concurrent.futures import ThreadPoolExecutor
from datetime import datetime
from pathlib import Path

import gateway

HERE = Path(__file__).resolve().parent
ROOT = HERE.parent
EPISODES = ROOT / "episodes"

RULES = """游戏：谁是卧底（5人局）。
- 5名玩家中有1名卧底。平民拿到同一个词，卧底拿到一个相近但不同的词。每个人只知道自己的词，不知道自己是平民还是卧底，也不知道别人的词。
- 每轮按顺序每人用一句话（15字以内）描述自己的词，只描述词本身（外形、用途、场景、感受等），不许分析别人、点评发言、表态站队；不能直接说出词本身，要说得既让同伴认出、又不让卧底猜到。
- 描述完后所有人同时投票，得票最多的出局；平票则平票者进行PK辩护，其余人在平票者中重投，仍平票则本轮无人出局。
- 主持人只公布出局者是不是卧底。卧底被投出平民胜；只剩3人时卧底仍在则卧底胜。
- 这是综艺节目：描述时别人可以插一句短吐槽（8字以内）；描述结束后有一段“混战”，每人只抢一句短话（8字以内），不准长篇讨论。
- 每次行动你都要先在心里推测“平民词可能是什么”（guess_civ_word）。
- 如果你判断自己很可能是卧底：贴着你推测的平民词去描述，模仿别人的说法和语气，伪装成平民；主动带节奏、把怀疑甩到别人身上；绝不能暴露你的词和大家的差异。
- 平民第一轮描述别太直白，留一手，别让卧底一下猜出你们的词，但要让同伴能认出你。
"""

STYLE = """说话风格（最重要）：你就是在朋友聚会上玩游戏的普通人，张嘴就是大白话。
- 像微信语音/饭桌上随口说的：短、碎、口语，可以带语气词和网络用语，比如“啊”“哎”“诶”“嗯…”“卧槽”“笑死”“绝了”“离谱”“我真服了”“不是吧”“家人们”“蚌埠住了”。
- 叫别人直接叫名字（就是模型名，比如“GPT-5.2”），可以随口简称。
- 严禁AI腔：不准比喻、排比、成语堆砌、诗意描写、文绉绉的形容；不准说“根据我的推理”“作为…”“综上所述”“总的来说”“尊敬的各位”“让我们”；不准总结、不准客套、不准讲道理分一二三。
- 口语正例：
  描述：“冬天必吃，一群人围着吃”“这玩意儿辣起来要命”“我妈老不让我吃这个”
  插嘴：“笑死，太明显了吧”“哎不是，你认真的？”
  投票：“就你，说得太虚了”
  遗言：“卧槽我真是平民啊”
- AI腔反例（绝对不要）：
  “那是一场在红汤中翻滚的味觉盛宴”“根据我的推理，你的描述缺乏实证”“尊敬的各位，第一…第二…”“它承载着团圆与温暖的记忆”
上面的例子只是示意语气，别照抄原句，用你自己的话说。
所有说出口的话都极短：一句话，严格遵守字数上限（英文名字算1个字）。内心独白（inner）也只写1-2个短句，同样用大白话。"""

PUNCT = re.compile(r"[\s，。！？、；：,.!?;:…~～—\-“”‘’\"'（）()《》【】]")


LATIN = re.compile(r"[A-Za-z0-9][A-Za-z0-9.]*")


def _units(text):
    """Split into counted units: a Latin/number run (a model name like 'Qwen3.6' or 'GPT-5.2') counts as one
    character, so English names don't eat the Chinese length budget; punctuation/space counts as zero."""
    out, i = [], 0
    while i < len(text):
        m = LATIN.match(text, i)
        if m:
            out.append((m.group(), 1))
            i = m.end()
        else:
            out.append((text[i], 0 if PUNCT.match(text[i]) else 1))
            i += 1
    return out


def clen(text):
    """Character count ignoring punctuation and whitespace; a Latin word counts as one."""
    return sum(n for _, n in _units(text))


def clip(text, n):
    """Keep at most n counted units (never cutting a name in half), then drop trailing punctuation."""
    out, k = [], 0
    for u, c in _units(text):
        if c:
            if k >= n:
                break
            k += 1
        out.append(u)
    return "".join(out).rstrip("，、；：,;:—-…~～ ").strip()


def short_inner(text, n_sent=2):
    parts = re.findall(r"[^。！？!?]+[。！？!?]*", text.strip())
    return "".join(parts[:n_sent]).strip() or text.strip()


# words that mean a description is analysing/judging instead of describing
ANALYSIS = ("卧底", "平民", "怀疑", "可疑", "我觉得", "我猜", "投票", "投给", "投他", "投她", "投你", "刚才", "前面",
            "你们", "大家", "谁", "暴露", "跟风", "同意", "有问题")

EMOTIONS = ["calm", "smug", "angry", "surprised", "nervous", "excited"]


def now_ts():
    return datetime.now().strftime("%Y%m%d-%H%M%S")


def load_json(p):
    return json.loads(Path(p).read_text(encoding="utf-8"))


def parse_json(text):
    text = text.strip()
    m = re.search(r"```(?:json)?\s*(\{.*?\})\s*```", text, re.S)
    if m:
        text = m.group(1)
    else:
        a, b = text.find("{"), text.rfind("}")
        if a >= 0 and b > a:
            text = text[a:b + 1]
    return json.loads(text)


# ---------------------------------------------------------------- names
_CASE = {"glm": "GLM", "gpt": "GPT", "muse": "Muse", "spark": "Spark", "deepseek": "DeepSeek", "qwen": "Qwen",
         "claude": "Claude", "opus": "Opus", "sonnet": "Sonnet", "haiku": "Haiku", "plus": "Plus", "max": "Max",
         "flash": "Flash", "pro": "Pro", "turbo": "Turbo", "astra": "Astra", "gemini": "Gemini", "llama": "Llama",
         "kimi": "Kimi", "grok": "Grok"}
_DROP = {"open", "instruct", "chat", "preview", "latest"}


def display_name(model):
    """'zai/glm-4.7' -> 'GLM-4.7', 'meta/muse-spark-open' -> 'Muse Spark', 'deepseek/deepseek-v3.1' -> 'DeepSeek V3.1'."""
    slug = model.split("/", 1)[-1]
    toks = [t for t in slug.split("-") if t and t not in _DROP and not re.fullmatch(r"\d{4,}", t)]
    out = []
    for t in toks:
        m = re.fullmatch(r"([a-z]+)(\d[\d.]*)", t)
        if m and m.group(1) in _CASE:          # qwen3.6 -> Qwen3.6
            out.append(_CASE[m.group(1)] + m.group(2))
        elif re.fullmatch(r"v\d[\d.]*", t):    # v3.1 -> V3.1
            out.append(t.upper())
        else:
            out.append(_CASE.get(t, t.capitalize() if t.isalpha() else t))
    # brand-version pairs read as "GLM-4.7" / "GPT-5.2"; everything else is space separated
    if len(out) >= 2 and out[0] in ("GLM", "GPT") and re.fullmatch(r"\d[\d.]*", out[1]):
        out = [out[0] + "-" + out[1]] + out[2:]
    return " ".join(out)


def assign_names(players):
    for p in players:
        p["display_name"] = p.get("display_name") or display_name(p["model"])
        p["character"] = p.get("character") or p.get("id") or p["display_name"]
        p["id"] = p["display_name"]
    return players


# ---------------------------------------------------------------- model pick
def _ver(s):
    # version numbers only; 4-digit date suffixes (e.g. -0813) are a tie-breaker, not a version
    nums = re.findall(r"\d+", s.split("/", 1)[-1])
    return ([int(x) for x in nums if len(x) < 4], [int(x) for x in nums if len(x) >= 4])


def pick_models(cfg):
    ids = [m["id"] for m in gateway.list_models() if m.get("type", "language") == "language"]
    bad = ("batch", "fast", "embedding", "codex", "mini", "nano", "transcribe", "realtime", "image", "contributor", "oss", "vl", "coder")

    def best(prefix, must=None, prefer=None):
        c = [i for i in ids if i.startswith(prefix) and not any(b in i for b in bad)]
        if must:
            c = [i for i in c if re.search(must, i)]
        prefer = prefer or []
        c.sort(key=lambda i: (_ver(i)[0], any(p in i for p in prefer), _ver(i)[1]))
        return c[-1] if c else None

    picks = {
        "Claude": best("anthropic/", r"claude-(opus|sonnet)-\d", prefer=["opus"]),
        "GPT": best("openai/", r"gpt-\d", prefer=["astra"]),
        "Muse": best("meta/", r"muse-spark-\d"),
        "DeepSeek": best("deepseek/", r"deepseek-v\d"),
        "Qwen": best("alibaba/", r"qwen\d.*max$"),
    }
    for p in cfg["players"]:
        if picks.get(p["brand"]):
            p["model"] = picks[p["brand"]]
            p.pop("display_name", None)
    cfg["commentary_model"] = picks["Claude"] or cfg["commentary_model"]
    return picks


# ---------------------------------------------------------------- game
class Game:
    def __init__(self, cfg, civ, uc, rng, log=print):
        self.cfg = cfg
        self.rng = rng
        self.log = log
        self.players = assign_names([dict(p) for p in cfg["players"]])
        self.names = [p["id"] for p in self.players]
        self.undercover = rng.choice(self.names)
        self.civ, self.uc = civ, uc
        for p in self.players:
            p["word"] = uc if p["id"] == self.undercover else civ
        self.by = {p["id"]: p for p in self.players}
        self.alive = list(self.names)
        self.events = []
        self.public = []            # public transcript lines
        self.notes = {n: [] for n in self.names}  # each player's own inner monologue history
        self.round = 0

    # -- helpers
    def ev(self, **e):
        self.events.append(e)
        return e

    def system_prompt(self, p):
        others = "、".join(n for n in self.names if n != p["id"])
        return (f"{RULES}\n你是「{p['id']}」（模型 {p['model']}），大家就叫你{p['id']}。\n"
                f"其他玩家：{others}（都是AI模型，直接用这些名字称呼他们）。\n你的词是：「{p['word']}」。绝对不能在发言中说出「{p['word']}」。\n{STYLE}\n"
                "你只能输出一个JSON对象，不要输出任何其他文字。")

    def context(self, p):
        lines = "\n".join(self.public) or "（还没有人发言）"
        mine = "\n".join(self.notes[p["id"]][-6:]) or "（无）"
        alive = "、".join(self.alive)
        return (f"当前第{self.round}轮。存活玩家：{alive}。\n\n公开记录：\n{lines}\n\n"
                f"你之前的内心想法（只有你知道）：\n{mine}\n")

    def ask(self, p, task, schema, validate, limit=None):
        """limit = (field, max_chars, analysis_check). Too long / analysing -> one re-ask, then clip."""
        base = self.context(p) + "\n" + task + "\n输出JSON格式：\n" + schema
        err = None
        soft_used = False
        for attempt in range(5):
            user = base + (f"\n\n注意：你上次的输出不合格（{err}），请改正后重新输出。" if err else "")
            msgs = [{"role": "system", "content": self.system_prompt(p)}, {"role": "user", "content": user}]
            try:
                raw = gateway.chat(p["model"], msgs, temperature=self.cfg.get("temperature", 0.9))
                data = parse_json(raw)
            except (ValueError, json.JSONDecodeError) as e:
                err = f"JSON解析失败 {e}"
                self.log(f"  [{p['id']}] retry: {err}")
                continue
            err = validate(data)
            if not err:
                data["inner"] = short_inner(data["inner"])
                if limit:
                    field, n, check_analysis = limit
                    text = data[field].strip()
                    bad = []
                    if clen(text) > n:
                        bad.append(f"{field}有{clen(text)}个字，超过{n}字上限，必须一句话{n}字以内")
                    hit = [w for w in ANALYSIS if w in text] + [x for x in self.names if x in text]
                    if check_analysis and hit:
                        bad.append(f"{field}里有分析/点评/表态（{'、'.join(hit[:3])}），只许描述词本身")
                    if bad and not soft_used:
                        soft_used = True
                        err = "；".join(bad)
                        self.log(f"  [{p['id']}] re-ask: {err}  <- {text}")
                        continue
                    if clen(text) > n:
                        self.log(f"  [{p['id']}] clipped: {text}")
                        text = clip(text, n)
                    data[field] = text
                return data
            self.log(f"  [{p['id']}] retry: {err}")
        raise RuntimeError(f"{p['id']} failed after retries: {err}")

    def _common_check(self, d, me):
        if not isinstance(d.get("inner"), str) or not d["inner"].strip():
            return "缺少inner"
        try:
            d["self_undercover_prob"] = max(0, min(100, int(d.get("self_undercover_prob", 0))))
        except (TypeError, ValueError):
            return "self_undercover_prob必须是0-100的整数"
        s = d.get("suspicion")
        if not isinstance(s, dict):
            return "suspicion必须是对象"
        clean = {}
        for n in self.alive:
            if n == me:
                continue
            try:
                clean[n] = max(0, min(10, int(s.get(n, 0))))
            except (TypeError, ValueError):
                clean[n] = 0
        d["suspicion"] = clean
        g = d.get("guess_civ_word")
        d["guess_civ_word"] = g.strip() if isinstance(g, str) else ""
        if d.get("emotion") not in EMOTIONS:
            d["emotion"] = "calm"
        return None

    def _word_check(self, text, p):
        if p["word"] in text:
            return f"发言里出现了你的词「{p['word']}」，这是违规的"
        return None

    def schema_base(self, me, inner="第一人称内心独白1-2个短句"):
        sus = ", ".join(f'"{n}": 0-10' for n in self.alive if n != me)
        return (f'"guess_civ_word": "你推测的平民词", "inner": "{inner}（先想平民词可能是什么，再想对策）", '
                '"self_undercover_prob": 0-100的整数(你觉得自己是卧底的概率), '
                f'"suspicion": {{{sus}}}, "emotion": "{"/".join(EMOTIONS)} 之一"')

    TASKS = {
        "speak": ("轮到你发言：用一句话描述你的词，15字以内。只描述词本身，不许分析别人、点评发言、表态，不许提任何玩家名字。", "发言"),
        "pk": ("你进入了平票PK！用一句话为自己辩护，20字以内。", "PK辩护"),
        "last_words": ("你被投票出局了（还不知道自己是不是卧底）。说一句遗言，15字以内。", "遗言"),
        "interject": ("你忍不住插嘴！抢一句短吐槽/抢话，8字以内。", "插嘴"),
        "debate": ("描述环节结束，进入混战！抢一句短话点名怼人或洗白，8字以内，不准长篇讨论。", "混战"),
        "comeback": ("大家在混战里都在针对你！抢一句短话反击，8字以内。", "反击"),
    }
    LIMITS = {"speak": 15, "pk": 20, "last_words": 15, "interject": 8, "debate": 8, "comeback": 8}

    # -- actions
    def speak(self, name, kind="speak", extra="", **meta):
        p = self.by[name]
        task, tag = self.TASKS[kind]
        task += extra
        short = kind in ("interject", "debate", "comeback")
        n = self.LIMITS[kind]
        schema = "{" + self.schema_base(name, "第一人称内心独白1-2个短句") + \
                 f', "speech": "你说出口的话（{n}字以内）"' + (', "target": "你针对的玩家名字（可为空）"' if short else "") + "}"

        def v(d):
            return self._common_check(d, name) or (None if isinstance(d.get("speech"), str) and d["speech"].strip() else "缺少speech") or self._word_check(d["speech"], p)
        d = self.ask(p, task, schema, v, limit=("speech", n, kind == "speak"))
        self.notes[name].append(f"第{self.round}轮{tag}时（猜平民词：{d['guess_civ_word'] or '?'}）：{d['inner']}")
        self.public.append(f"[第{self.round}轮{tag}] {name}：{d['speech']}")
        self.log(f"  {name}({tag}): {d['speech']}")
        target = d.get("target") if d.get("target") in self.alive and d.get("target") != name else None
        e = dict(type=kind, round=self.round, player=name, speech=d["speech"].strip(), inner=d["inner"].strip(),
                 guess_civ_word=d["guess_civ_word"], emotion=d["emotion"],
                 self_undercover_prob=d["self_undercover_prob"], suspicion=d["suspicion"], **meta)
        if target:
            e["target"] = target
        return e

    def say(self, name, kind="speak", extra="", **meta):
        e = self.speak(name, kind, extra, **meta)
        self.events.append(e)
        return e

    def interject_after(self, speaker, speech):
        """Maybe one other player cuts in right after a description (cost: 0-1 call)."""
        if self.rng.random() > self.cfg.get("interject_chance", 0.55):
            return
        others = [n for n in self.alive if n != speaker]
        who = self.rng.choice(others)
        self.say(who, "interject", extra=f"\n（{speaker}刚说：「{speech}」）",
                 reply_to=speaker, overlap=round(self.rng.uniform(0.35, 0.9), 2), interrupt=True)

    def brawl(self):
        """Free-for-all after the descriptions: everyone talks at once, then the most-targeted fires back."""
        alive = list(self.alive)
        with ThreadPoolExecutor(max_workers=len(alive)) as ex:
            lines = list(ex.map(lambda n: self.speak(n, "debate"), alive))
        self.rng.shuffle(lines)
        self.ev(type="brawl_start", round=self.round)
        for i, e in enumerate(lines):
            e["overlap"] = 0.0 if i == 0 else round(self.rng.uniform(0.3, 1.0), 2)
            e["interrupt"] = i > 0
            self.events.append(e)
        # one line per player in the brawl: no comeback round

    def vote_one(self, name, candidates, stage):
        p = self.by[name]
        cands = [c for c in candidates if c != name]
        task = (f"现在投票{'（PK后重投，只能在平票者中选）' if stage == 'revote' else ''}。候选：{'、'.join(cands)}。"
                "选出你认为最可能是卧底的人，并用一句话说理由，12字以内。")
        schema = "{" + self.schema_base(name, "第一人称内心独白1-2个短句") + f', "vote": "候选人名字之一", "vote_speech": "一句投票理由（12字以内）"}}'

        def v(d):
            e = self._common_check(d, name)
            if e:
                return e
            if d.get("vote") not in cands:
                return f"vote必须是以下之一：{'、'.join(cands)}"
            if not isinstance(d.get("vote_speech"), str) or not d["vote_speech"].strip():
                return "缺少vote_speech"
            return self._word_check(d["vote_speech"], p)
        d = self.ask(p, task, schema, v, limit=("vote_speech", 12, False))
        self.notes[name].append(f"第{self.round}轮投票时：{d['inner']}（投了{d['vote']}）")
        return dict(type="vote", round=self.round, stage=stage, player=name, target=d["vote"],
                    vote_speech=d["vote_speech"].strip(), inner=d["inner"].strip(),
                    guess_civ_word=d["guess_civ_word"], emotion=d["emotion"],
                    self_undercover_prob=d["self_undercover_prob"], suspicion=d["suspicion"])

    def vote_all(self, voters, candidates, stage):
        with ThreadPoolExecutor(max_workers=len(voters)) as ex:
            res = list(ex.map(lambda n: self.vote_one(n, candidates, stage), voters))
        counts = {c: 0 for c in candidates}
        for r in res:
            self.events.append(r)
            counts[r["target"]] += 1
            self.public.append(f"[第{self.round}轮{'重投' if stage=='revote' else '投票'}] {r['player']} 投给 {r['target']}：{r['vote_speech']}")
            self.log(f"  {r['player']} -> {r['target']}: {r['vote_speech']}")
        top = max(counts.values())
        leaders = [c for c, n in counts.items() if n == top]
        self.ev(type="tally", round=self.round, stage=stage, counts=counts, top=leaders)
        self.log(f"  票数: {counts}")
        return leaders

    def eliminate(self, name):
        self.say(name, "last_words")
        is_uc = name == self.undercover
        self.alive.remove(name)
        self.ev(type="eliminated", round=self.round, player=name, is_undercover=is_uc)
        self.public.append(f"[主持人] {name} 出局，{'是' if is_uc else '不是'}卧底。")
        self.log(f"  >>> {name} 出局，{'是' if is_uc else '不是'}卧底")

    def run(self):
        self.log(f"平民词={self.civ} 卧底词={self.uc} 卧底={self.undercover}")
        start = self.rng.randrange(len(self.names))
        winner = None
        while self.round < self.cfg.get("max_rounds", 6):
            self.round += 1
            order = [self.names[(start + self.round - 1 + i) % len(self.names)] for i in range(len(self.names))]
            order = [n for n in order if n in self.alive]
            self.ev(type="round_start", round=self.round, order=order, alive=list(self.alive))
            self.public.append(f"[主持人] 第{self.round}轮开始，发言顺序：{'、'.join(order)}")
            self.log(f"== 第{self.round}轮 ==")
            for n in order:
                e = self.say(n)
                if n != order[-1]:
                    self.interject_after(n, e["speech"])
            self.brawl()
            leaders = self.vote_all(list(self.alive), list(self.alive), "main")
            out = None
            if len(leaders) == 1:
                out = leaders[0]
            else:
                for n in leaders:
                    self.say(n, "pk", extra=f"（和你平票的是：{'、'.join(x for x in leaders if x != n)}）")
                voters = [n for n in self.alive if n not in leaders]
                if voters:
                    l2 = self.vote_all(voters, leaders, "revote")
                    if len(l2) == 1:
                        out = l2[0]
            if out:
                self.eliminate(out)
                if out == self.undercover:
                    winner = "civilians"
                    break
                if len(self.alive) <= 3:
                    winner = "undercover"
                    break
            else:
                self.ev(type="no_elim", round=self.round)
                self.public.append("[主持人] 本轮平票，无人出局。")
                self.log("  本轮无人出局")
        if not winner:
            winner = "undercover" if self.undercover in self.alive else "civilians"
        self.ev(type="end", round=self.round, winner=winner, undercover=self.undercover,
                civ_word=self.civ, uc_word=self.uc, alive=list(self.alive))
        self.log(f"结局: {'平民' if winner == 'civilians' else '卧底'}胜，卧底是{self.undercover}")
        return winner

    def to_json(self, winner):
        return {
            "version": 2,
            "created": datetime.now().isoformat(timespec="seconds"),
            "players": [{k: p[k] for k in ("id", "display_name", "seat", "brand", "model", "character", "word")} for p in self.players],
            "civ_word": self.civ, "uc_word": self.uc, "undercover": self.undercover, "winner": winner,
            "events": self.events,
        }


def make_commentary(cfg, game):
    lines = []
    for e in game["events"]:
        t = e["type"]
        if t == "round_start":
            lines.append(f"--- 第{e['round']}轮 ---")
        elif t in ("speak", "pk", "last_words", "interject", "debate", "comeback"):
            lines.append(f"R{e['round']} {e['player']}[{t}] 说：{e['speech']}  (心声：{e['inner']})")
        elif t == "vote":
            lines.append(f"R{e['round']} {e['player']} 投 {e['target']}：{e['vote_speech']}  (心声：{e['inner']})")
        elif t == "eliminated":
            lines.append(f"R{e['round']} {e['player']} 出局，{'是' if e['is_undercover'] else '不是'}卧底")
        elif t == "no_elim":
            lines.append(f"R{e['round']} 无人出局")
    who = "、".join(p["id"] for p in game["players"])
    prompt = (f"这是一局AI玩「谁是卧底」的完整记录。玩家：{who}。平民词「{game['civ_word']}」，卧底词「{game['uc_word']}」，"
              f"卧底是{game['undercover']}，{'平民' if game['winner']=='civilians' else '卧底'}获胜。\n\n" + "\n".join(lines) +
              "\n\n请作为短视频解说，输出JSON："
              '{"title": "抖音爆款风格标题(20字内)", "summary": "2-3句话的整局总结，有梗", '
              '"highlights": [{"round": 轮次, "player": "玩家名", "title": "高光小标题(10字内)", "text": "一句话点评"}]}，highlights 3-5条。只输出JSON。')
    raw = gateway.chat(cfg["commentary_model"], [{"role": "user", "content": prompt}], temperature=0.8)
    return parse_json(raw)


def main():
    ap = argparse.ArgumentParser()
    ap.add_argument("--pair", nargs=2, metavar=("CIV", "UC"))
    ap.add_argument("--pair-index", type=int, help="index into words.json (used by the Unity daily wheel)")
    ap.add_argument("--seed", type=int)
    ap.add_argument("--pick-models", action="store_true")
    ap.add_argument("--config", default=str(HERE / "config.json"))
    ap.add_argument("--out")
    a = ap.parse_args()
    sys.stdout.reconfigure(encoding="utf-8")

    cfg = load_json(a.config)
    if a.pick_models:
        picks = pick_models(cfg)
        Path(a.config).write_text(json.dumps(cfg, ensure_ascii=False, indent=2), encoding="utf-8")
        print("picked:", json.dumps(picks, ensure_ascii=False))
        return
    rng = random.Random(a.seed)
    if a.pair:
        civ, uc = a.pair
    elif a.pair_index is not None:
        civ, uc = load_json(HERE / "words.json")[a.pair_index]
        if rng.random() < 0.5:
            civ, uc = uc, civ
    else:
        civ, uc = rng.choice(load_json(HERE / "words.json"))
        if rng.random() < 0.5:
            civ, uc = uc, civ

    t0 = time.time()
    used0 = gateway.credits_used()
    g = Game(cfg, civ, uc, rng)
    winner = g.run()
    game = g.to_json(winner)
    try:
        game["commentary"] = make_commentary(cfg, game)
    except Exception as e:  # commentary is optional
        print("commentary failed:", e)
        game["commentary"] = None
    used1 = gateway.credits_used()
    if used0 is not None and used1 is not None:
        game["cost_usd"] = round(used1 - used0, 4)
        print(f"cost ≈ ${game['cost_usd']}")
    print(gateway.usage_report())
    out = Path(a.out) if a.out else EPISODES / now_ts()
    out.mkdir(parents=True, exist_ok=True)
    (out / "game.json").write_text(json.dumps(game, ensure_ascii=False, indent=2), encoding="utf-8")
    print(f"saved {out / 'game.json'}  ({time.time() - t0:.0f}s)")
    print(out.name)


if __name__ == "__main__":
    main()
