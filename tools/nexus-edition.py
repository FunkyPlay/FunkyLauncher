# Makes the open source of the Nexus Mods version from this tree (Nexus rules 27.11):
#   python tools/nexus-edition.py <out folder>
# - drops Funky Help (remote help) and its texts: Services/RemoteHelp.cs, "#if !NEXUS" blocks, NEXUS-CUT blocks in XAML,
#   "remoteHelp" in the catalogs;
# - keeps "#if NEXUS" parts, so the result builds the Nexus version by default (NexusEdition=true in the project);
# - README and PRIVACY: the Nexus variants from tools/nexus/ (no links to our site, channels or the regular version);
# - no GitHub Actions (the Nexus version is built from the main branch).
import json, os, re, shutil, subprocess, sys

src = os.path.dirname(os.path.dirname(os.path.abspath(__file__)))
out = os.path.abspath(sys.argv[1])
if os.path.exists(out) and os.listdir(out):
    sys.exit("the out folder must be empty")
os.makedirs(out, exist_ok=True)

files = subprocess.run(["git", "-C", src, "ls-files"], capture_output=True, text=True, check=True).stdout.splitlines()
skip = (".github/", "tools/nexus-edition.py", "tools/nexus/", "src/FunkySetup/")  # FunkySetup: the small installer of the regular version
drop = {"src/FunkyLauncher/Services/RemoteHelp.cs"}
# voice-overs that are not on Nexus Mods (Legal 27.11): their lists are not part of the Nexus version
def dropped(f): return f in drop or (f.startswith("addons/") and f.endswith("-voice.json"))

def strip_cs(text):
    res, mode = [], None  # None | "cut" (inside #if !NEXUS) | "keep-else" | "nexus" | "drop-else"
    for line in text.splitlines(keepends=True):
        t = line.strip()
        if t == "#if !NEXUS": mode = "cut"; continue
        if t == "#if NEXUS": mode = "nexus"; continue
        if t == "#else" and mode in ("cut", "nexus"): mode = "keep-else" if mode == "cut" else "drop-else"; continue
        if t == "#endif" and mode: mode = None; continue
        if mode in ("cut", "drop-else"): continue
        res.append(line)
    if mode: raise SystemExit("unclosed #if")
    return "".join(res)

for f in files:
    if f.startswith(skip) or dropped(f): continue
    s, d = os.path.join(src, f), os.path.join(out, f)
    os.makedirs(os.path.dirname(d), exist_ok=True)
    if f.endswith(".cs"):
        raw = open(s, "rb").read(); bom = raw.startswith(b"\xef\xbb\xbf")
        text = strip_cs(raw.decode("utf-8-sig"))
        open(d, "wb").write((b"\xef\xbb\xbf" if bom else b"") + text.encode("utf-8"))
    elif f.endswith(".xaml"):
        raw = open(s, "rb").read(); bom = raw.startswith(b"\xef\xbb\xbf")
        text = re.sub(r"[ \t]*<!-- NEXUS-CUT-START.*?NEXUS-CUT-END -->\r?\n", "", raw.decode("utf-8-sig"), flags=re.S)
        open(d, "wb").write((b"\xef\xbb\xbf" if bom else b"") + text.encode("utf-8"))
    elif f == "licenses/THIRD-PARTY-NOTICES.txt":
        text = open(s, encoding="utf-8-sig").read()
        text = "".join(l for l in text.splitlines(keepends=True) if not l.startswith("RustDesk "))
        open(d, "w", encoding="utf-8", newline="").write(text)
    elif f.endswith(".json") and os.path.basename(f).startswith("catalog"):
        raw = open(s, "rb").read(); bom = raw.startswith(b"\xef\xbb\xbf")
        o = json.loads(raw.decode("utf-8-sig")); o.pop("remoteHelp", None)
        for m in (o.get("modlists", []) if isinstance(o, dict) else []): m.pop("voiceLink", None)
        # the Nexus version has no Russian pack: no "Russian or English" in the modlist texts
        def clean(x):
            if isinstance(x, dict): return {k: clean(v) for k, v in x.items()}
            if isinstance(x, list): return [clean(v) for v in x]
            if isinstance(x, str):
                x = re.sub(r" ?The modlist version is Russian or English\.", "", x)
                x = re.sub(r"\n- Modlist version: Russian or English[^\n]*", "", x)
                x = re.sub(r" ?Версия сборки — русская или английская\.", "", x)
                x = re.sub(r"\n- Версия сборки: русская или английская[^\n]*", "", x)
                # Legal 27.11 (check 5): no Russian voice-overs, no playground.ru links, no Russian-translation counts
                x = x.replace("400+ in the base (more with the Russian translations)", "400+")
                x = x.replace("400+ в основе (с русскими переводами ещё больше)", "400+")
                x = x.replace(", Russian voice-over: ~10 GB", "").replace(", русская озвучка — ~10 ГБ", "")
                x = x.replace(" (the Russian version); the English version has not been launched yet",
                              " (with the Russian add-on); the English-only setup has not been launched yet")
                x = x.replace(" (русская версия); английская версия в игре ещё не запускалась",
                              " (с русским дополнением); вариант только с английским в игре ещё не запускался")
                # a whole "Russian voice-over" section: its heading and its paragraph
                x = re.sub(r"(^|\n)(Russian voice-over|Русская озвучка)\n[^\n]+", "", x)
                drop = (r"The DreamVoice Russian voice-over", r"Русская озвучка Phantom Liberty DreamVoice",
                        r"- Версия сборки: «Русская» или «Английская»", r"- Russian voice-over for the whole game",
                        r"- Русская нейроозвучка всей игры", r"Russian voice-over for the game — install it separately",
                        r"Русская озвучка игры")
                x = "\n".join(l for l in x.split("\n") if not l.startswith(drop))
                x = re.sub(r"\n{3,}", "\n\n", x).strip("\n") if "\n" in x else x
            return x
        o = clean(o)
        open(d, "wb").write((b"\xef\xbb\xbf" if bom else b"") + (json.dumps(o, ensure_ascii=False, indent=2) + "\n").encode("utf-8"))
    else:
        shutil.copy2(s, d)

# the project builds the Nexus version by default
proj = os.path.join(out, "src", "FunkyLauncher", "FunkyLauncher.csproj")
raw = open(proj, "rb").read(); bom = raw.startswith(b"\xef\xbb\xbf"); p = raw.decode("utf-8-sig")
p = p.replace("<PropertyGroup>", "<PropertyGroup>\n    <NexusEdition Condition=\"'$(NexusEdition)' == ''\">true</NexusEdition>", 1)
open(proj, "wb").write((b"\xef\xbb\xbf" if bom else b"") + p.encode("utf-8"))

for name in ("README.md", "PRIVACY.md"):
    v = os.path.join(src, "tools", "nexus", name)
    if os.path.exists(v): shutil.copy2(v, os.path.join(out, name))

left = [f for f in files if not dropped(f) and not f.startswith(skip)]
# words that must not stay in the Nexus version: a local file, not in git (tools/nexus/words.local.txt, one per line)
wf = os.path.join(src, "tools", "nexus", "words.local.txt")
words = [w.strip() for w in open(wf, encoding="utf-8-sig")] if os.path.exists(wf) else []
words = ["RustDesk", "funky help", "voiceLink"] + [w for w in words if w]
if not os.path.exists(wf): print("note: tools/nexus/words.local.txt is missing, only the built-in words are checked")
bad = []
for root, _, fs in os.walk(out):
    for n in fs:
        if n.endswith((".cs", ".xaml", ".md", ".json", ".txt")):
            t = open(os.path.join(root, n), encoding="utf-8-sig", errors="replace").read()
            if re.search("|".join(re.escape(w) for w in words), t, re.I): bad.append(os.path.relpath(os.path.join(root, n), out))
print(f"{len(left)} files written to {out}")
if bad: print("still mentions a word from the list:", *bad, sep="\n  ")
