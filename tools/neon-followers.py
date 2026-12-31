"""28.12 (the Cyberpunk chat, Main): Neon Nights 2.50, "Build it yourself": a translation or a folder of ours stayed on without its
mod and its scripts broke the scripts of the whole game. From the chat's table: "forMod" for what follows a mod, "dependsOn" for
what a mod needs. HUD Painter and Virtual Atelier become required: our own scripts for them ("Neon Nights - Defaults", "AVA_Output")
come from the launcher's own.zip and are always on; launchers up to 0.2.2 do not switch such a folder off by "forMod".
  python -X utf8 tools/neon-followers.py "<the chat's folder>"      (run twice: nothing changes the second time)"""
import csv, json, os, re, sys

DIR = os.path.join(os.path.dirname(os.path.abspath(__file__)), "..", "data", "addons")
PACKS = ["main", "high", "heavy", "adult", "ru"]
CORE = ["HUD Painter 14935 1.4.1 2026", "RedFileSystem 13378 0.16.0 2026", "RedData 14139 0.11.1 2026", "Virtual Atelier 2987 1.6.4 2026"]


def path(kind): return os.path.join(DIR, f"neon-nights-{kind}.json")
def load(kind): return json.load(open(path(kind), encoding="utf-8"))
def save(kind, d):
    with open(path(kind), "w", encoding="utf-8", newline="\n") as f: f.write(json.dumps(d, ensure_ascii=False, indent=1) + "\n")


rows = {r["modFolder"]: r for r in csv.DictReader(open(os.path.join(sys.argv[1], "Cyberpunk Neon Nights 2.50.csv"), encoding="utf-8-sig"), delimiter=";")}
packs = {k: load(k) for k in PACKS}
known = {m["modFolder"] for d in packs.values() for m in d["mods"]}
follows = needs = 0
for kind, d in packs.items():
    for m in d["mods"]:
        r = rows.get(m["modFolder"])
        if not r: print("not in the table:", m["modFolder"]); continue
        mods = [x.strip() for x in r["Идёт за модом"].split(" | ") if x.strip()]
        assert all(x in known for x in mods), (m["modFolder"], mods)
        if mods and kind != "ru": r["Что нужно этому моду (откуда знаем)"] += " | " + " | ".join(mods); mods = []  # has a switch of its own: a need, not a follower
        if mods and m.get("forMod") != mods: m["forMod"] = mods; follows += 1
        need = [re.sub(r" \((код|данные|меню настроек|как в Runner Nights)\)$", "", x.strip()) for x in r["Что нужно этому моду (откуда знаем)"].split(" | ") if x.strip()]
        assert all(x in known for x in need), (m["modFolder"], need)
        had = m.get("dependsOn", [])
        new = [x for x in need if x not in had and x != m["modFolder"]]
        if new and kind != "ru": m["dependsOn"] = had + new; needs += 1  # a translation follows its mod, and that one brings its needs
order = load("order")
assert all(x in known for x in CORE)
order["core"] += [x for x in CORE if x not in order["core"]]
for k, d in packs.items(): save(k, d)
save("order", order)
print("forMod set:", follows, "| dependsOn set:", needs, "| translations without a mod:", [m["modFolder"] for m in packs["ru"]["mods"] if not m.get("forMod")])
