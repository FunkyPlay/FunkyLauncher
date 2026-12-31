# !/usr/bin/env python3
"""28.12: data/addons/<list>-levels.json from the game chats' tables ("Match to my PC").

  python tools/pc-levels.py <folder with the tables>

A mod is on when its steps fit both the graphics card (g) and the processor (p). Only the numbers and marks go into
the data, never the tables' texts. A mod with nothing special (steps 1/1, not removable, no needs) is left out."""
import csv, json, os, re, sys

HERE = os.path.join(os.path.dirname(os.path.abspath(__file__)), "..", "data", "addons")
# "снижает": the mod itself makes the game lighter, never a reason to switch it off
WORD = {"нет": 0, "снижает": 0, "слабо": 1, "заметно": 2, "сильно": 3, "": 0}
G, P = "Графика 1/2/3", "Процессор 1/2/3"

# the mods that change how the world looks: with one of them off the window says "the picture may get simpler"
LOOK = {
    "fallout4": r"^(Vivid Fallout|Real HD Face|Wasteland Creatures Redone|Savrenx Dogmeat|A Little Bit of Green|Enhanced Blood|The Eyes of Beauty|ZP's Interior)",
    "starfield": r"^(High-Resolution Planet Textures|SavrenX Hair|Rabbit's Real Lights|Vanilla Biomes Enhanced)",
    "neon-nights": r"^(ReLUX|ReImagined|E3 Smart Windows|Better Building Windows|Preem Hair|Ad System Overhaul|Improved Env|Not So Good Draw|Improved Distant Shadows|Rainmap_DistantShadows|Hair Overhaul|Cyberpunk 2077 HD|ETO 2K|Named NPCs|Cyberpunk Render Tweaks|Ultra Plus|Egghanced Blood)",
    "neon-nights-251": r"^(ReLUX|ReImagined|E3 Smart Windows|Better Building Windows|Preem Hair|Ad System Overhaul)",
    "gta5": r"^(ReShade|Clarity|prod80|qUINT|SweetFX|RL ENHANCED|NaturalVision Enhanced|Real California Architecture|Real Petrol)",
}
CROWD = (r"^(FunkyCrowdLooks|Crowd Variety Restored|gambling-system-blackjack|Gambling System - Roulette|Go on a Date|Missing Persons|"
         r"Crowd Walks Restored|Crowd Props Restored|Immersive Air Traffic|"
         r"Better Building Windows|E3 Smart Windows|Enable Finisher Ragdolls|Lizzie's Braindances \d)")
# the reason shown to the player where the load says it wrong, by the chats' own notes: id -> [(regex, "disk" / "group" / "vram" / ...)]
WHY = {
    # effect files of the RL ENHANCED preset, which goes off at the same step
    "gta5": [(r"^(ReShade (Legacy|Standard) effects|SweetFX|prod80 effects)$", "needs")],
    # small one by one, heavy together: the reason is the group
    "neon-nights": [(CROWD, "group"), (r"^Lizzie's Braindances Language Pack", "needs")],
    "neon-nights-251": [(CROWD, "group")],
}
GAMES = [
    dict(id="fallout4", out="fallout4-levels.json", table="Fallout 4 - таблица для Техника.csv", loads="Fallout 4 - нагрузка модов.json",
         packs=["fallout4-main", "fallout4-high", "fallout4-heavy", "fallout4-adult", "fallout4-upscaling"], needs="Что нужно этому моду", sep=r"\s*,\s*",
         gpu=dict(vramGb=[6, 8], gameMinVramGb=2, minVramGb=8), cpu=[dict(threads=8, ramGb=16, intelGen=8, ryzen=3000)]),
    # lists before 0.2.0: ten translations did not follow their mods
    dict(id="starfield", minList="0.2.0", out="starfield-levels.json", table="Starfield.csv", packs=["starfield-main"], needs="Нужны ему", sep=r"\s*\|\s*",
         cols=("Видеопамять", "Видеокарта", "Процессор", "Оперативная память"),
         gpu=dict(vramGb=[8, 12], gameMinVramGb=8, minVramGb=8, byTier=True, laptopKeep=["RTX 4080", "RTX 4090", "RTX 5080", "RTX 5090"]), cpu=[dict(threads=12, ramGb=16), dict(threads=16, ramGb=32)]),
    # Neon Nights 2.50: only with the lists of tools/neon-followers.py: before them a mod off could break the scripts of the whole game
    dict(id="neon-nights", minList="0.1.15", out="neon-nights-levels.json", table="Cyberpunk Neon Nights 2.50.csv", packs=["neon-nights-main", "neon-nights-high", "neon-nights-heavy", "neon-nights-adult"], source=True,
         needs="Что нужно этому моду (откуда знаем)", sep=r"\s*\|\s*", cols=("Видеопамять", "Видеокарта", "Процессор", "Оперативная память"),
         gpu=dict(vramGb=[8, 12], gameMinVramGb=6, minVramGb=8), cpu=[dict(threads=8, ramGb=16, intelGen=8, ryzen=3000), dict(threads=12, ramGb=24)]),
    # lists before 0.1.14 (and the first 0.1.13): over forty translations did not follow their mods
    dict(id="neon-nights-251", minList="0.1.14", out="neon-nights-251-levels.json", table="Cyberpunk Runner Nights 2.51.csv", packs=["neon-nights-251-main", "neon-nights-251-high", "neon-nights-251-heavy", "neon-nights-251-adult"], source=True,
         needs="Что нужно этому моду (откуда знаем)", sep=r"\s*\|\s*", cols=("Видеопамять", "Видеокарта", "Процессор", "Оперативная память"),
         gpu=dict(vramGb=[8, 12], gameMinVramGb=6, minVramGb=8), cpu=[dict(threads=8, ramGb=16, intelGen=8, ryzen=3000), dict(threads=12, ramGb=24)]),
    dict(id="gta5", out="gta5-levels.json", table="GTA 5 — таблица ступеней.csv", packs=["gta5v3-main", "gta5v3-high", "gta5v3-heavy"], needs="Что нужно моду", sep=r"\s*,\s*",
         cols=("Нагрузка: видеопамять", "видеокарта", "процессор", "оперативная память"),
         gpu=dict(vramGb=[6, 12], gameMinVramGb=4, minVramGb=8, laptopDrop=True,
             high=["RTX 2070", "RTX 2080", "RTX 30", "RTX 40", "RTX 50", "RX 5700 XT", "RX 6600 XT", "RX 6650", "RX 67", "RX 68", "RX 69", "RX 7", "RX 9", "Arc A750", "Arc A770", "Arc B5"],
             mid=["GTX 1060", "GTX 1070", "GTX 1080", "GTX 16", "RTX 2050", "RTX 2060", "RTX 3050", "RX 570", "RX 580", "RX 590", "RX 5500", "RX 5600", "RX 5700", "RX 6400", "RX 6500", "RX 6600", "Arc A380", "Arc A5"],
             low=["GT 1030", "GTX 7", "GTX 9", "GTX 1050", "RX 460", "RX 550", "RX 560", "Arc A310", "Radeon Graphics", "UHD Graphics", "Iris"],
             laptopKeep=["GTX 16", "RTX 2050", "RTX 2060", "RTX 3050", "RTX 3070", "RTX 3080", "RTX 40", "RTX 50"]),
         cpu=[dict(threads=6, ramGb=16, intelGen=9, ryzen=3000), dict(threads=12, ramGb=32, intelGen=12, ryzen=5000)]),
]


def make(folder, g):
    rows = list(csv.DictReader(open(os.path.join(folder, g["table"]), encoding="utf-8-sig"), delimiter=";"))
    key = list(rows[0])[0]
    known, by_nexus = {}, {}
    for p in g["packs"]:
        f = os.path.join(HERE, p + ".json")
        if not os.path.exists(f):
            continue
        for m in json.load(open(f, encoding="utf-8-sig"))["mods"]:
            name = m["id"] if g["id"] == "gta5" else m.get("modFolder", "")
            if name and not m.get("forMod"):
                known.setdefault(name.lower(), name)
                by_nexus[str(m.get("nexus", {}).get("modId", ""))] = name
    loads = {}
    if g.get("loads"):
        for m in json.load(open(os.path.join(folder, g["loads"]), encoding="utf-8-sig"))["mods"]:
            loads[m["modFolder"]] = [m["load"][k] for k in ("vram", "gpu", "cpu", "ram")]

    def real(name):
        if g.get("source"): name = re.sub(r"\s*\([^()]*\)$", "", name.strip())  # "… 1.11.0 2026 (код)": where the chat knows it from
        hidden = re.search(r"nexus:(\d+)", name)
        return by_nexus.get(hidden.group(1)) if hidden else known.get(name.lower())

    mods, unknown = {}, []
    for r in rows:
        name = known.get(r[key].lower()) if g.get("source") else real(r[key])
        if name is None:
            if r[G] != "1" or r[P] != "1": unknown.append((r[key], r[G], r[P]))
            continue
        words = [r.get(c) or "" for c in g["cols"]] if g.get("cols") else loads.get(r[key], ["", "", "", ""])
        vram, gpu, cpu, ram = (WORD[re.split(r"[,(]", w)[0].strip()] for w in words)
        x = {}
        if int(r[G]) > 1: x["g"] = int(r[G])
        if int(r[P]) > 1: x["p"] = int(r[P])
        if r["Можно выключить посреди прохождения"].strip() == "да": x["safe"] = True
        if re.search(LOOK[g["id"]], name, re.I): x["look"] = True
        x["load"] = [vram, gpu, cpu, ram]  # every row: the load columns of both windows are these
        for rx, w in WHY.get(g["id"], []):
            if ("g" in x or "p" in x) and re.search(rx, name): x["why"] = w
        needs = [real(n) for n in re.split(g["sep"], r.get(g["needs"]) or "") if n.strip()]
        lost = [n for n in re.split(g["sep"], r.get(g["needs"]) or "") if n.strip() and real(n) is None]
        if lost: print("   need not in our lists:", name, "<-", lost)
        needs = [n for n in needs if n and n != name]
        if needs: x["needs"] = needs
        if x: mods[name] = x
    # the cards the launcher knows by name (the catalog's "Can my PC run it?" lists, unless the table has its own)
    whole = json.load(open(os.path.join(HERE, "..", "catalog2.json"), encoding="utf-8-sig"))
    cat = next(m for m in whole["modlists"] + whole["variants"] if m["id"] == g["id"])["pcCheck"]
    for k, c in (("high", "gpuHigh"), ("mid", "gpuMid"), ("low", "gpuLow"), ("laptopKeep", "laptopKeep")):
        g["gpu"].setdefault(k, cat[c])
    minlist = ' "minList": %s,\n' % json.dumps(g["minList"]) if g.get("minList") else ""
    out = dict(modlistId=g["id"], schema=1, gpu=g["gpu"], cpu=g["cpu"], mods=dict(sorted(mods.items(), key=lambda k: k[0].lower())))
    with open(os.path.join(HERE, g["out"]), "w", encoding="utf-8", newline="\n") as f:
        f.write('{\n "modlistId": %s,\n "schema": 1,\n%s "gpu": %s,\n "cpu": %s,\n "steps": {\n' % (json.dumps(out["modlistId"]), minlist, json.dumps(out["gpu"]), json.dumps(out["cpu"])))
        f.write(",\n".join("  %s: %s" % (json.dumps(k, ensure_ascii=False), json.dumps(v, ensure_ascii=False)) for k, v in out["mods"].items()))
        f.write("\n }\n}\n")
    left = [v for k, v in known.items() if k not in {r[key].lower() for r in rows} and v not in {None if g.get('source') else real(r[key]) for r in rows}]
    print(g["out"], "mods", len(mods), "of", len(rows), "| rows with steps that are not in our lists:", len(unknown), unknown[:4], "| our mods not in the table:", left[:6])


if __name__ == "__main__":
    for game in GAMES:
        make(sys.argv[1], game)
