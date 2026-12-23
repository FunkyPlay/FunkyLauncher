"""Check modlist data against Nexus Mods before it is published.

For every entry that has "nexus" {game, modId, fileId} next to "archive" {size}
it asks the public Nexus API (no key) for the mod's files and checks:
  ОШИБКА  - the file is gone (deleted or REMOVED by the author), or its size is not
            archive.size (fileId points at another archive: the hash check fails and
            the mod is skipped for new players). Publishing must stop.
  заметка - the file is there and the size matches, but the author moved it to
            OLD_VERSION / ARCHIVED. Works today, may disappear later. Warning only.

Usage:
  python -I tools/check-nexus-data.py                      all data/addons/*.json
  python -I tools/check-nexus-data.py --changed            only data/addons files changed vs origin/data2
  python -I tools/check-nexus-data.py --changed origin/main
  python -I tools/check-nexus-data.py data/addons/gta5v2-main.json [more files or folders] [--out report.txt]

  python -I tools/check-nexus-data.py --offline [files]    only the check without Nexus (below), seconds

Without Nexus, before anything else (12.12, Neon 2.51 beta: 15 mods went to the manual window for Premium):
  ОШИБКА  - the archive name says "<name>-<modId>-<fileId>.zip" and that fileId is not nexus.fileId: the entry
            points at another (usually older) file of the mod than the archive whose size and sha256 it carries.

Exit code: 0 = no errors (notes are only printed), 1 = errors, stop publishing,
           2 = Nexus did not answer for some mods, run again.
Read only: it never changes the data files.
"""
import json, os, re, subprocess, sys, time, urllib.error, urllib.request

API = 'https://api.nexusmods.com/v2/graphql'
ROOT = os.path.dirname(os.path.dirname(os.path.abspath(__file__)))
PAUSE = 0.35  # seconds between API calls, keeps us under the rate limit


def gql(query):
    delay = 5
    for attempt in range(6):
        try:
            req = urllib.request.Request(API, json.dumps({'query': query}).encode(),
                                         {'Content-Type': 'application/json', 'User-Agent': 'funkylauncher-data-check'})
            d = json.load(urllib.request.urlopen(req, timeout=60))
            if 'errors' in d:
                raise RuntimeError(str(d['errors'])[:300])
            time.sleep(PAUSE)
            return d['data']
        except Exception as e:
            if attempt == 5:
                raise
            if isinstance(e, urllib.error.HTTPError) and e.code == 429:
                print(f'Nexus просит подождать, пауза {delay} с', file=sys.stderr)
            time.sleep(delay)
            delay = min(delay * 2, 60)


game_ids, files_cache = {}, {}


def game_id(domain):
    if domain not in game_ids:
        game_ids[domain] = gql('query { game(domainName:"%s"){ id } }' % domain)['game']['id']
    return game_ids[domain]


def mod_files(domain, mod_id):
    key = (domain, mod_id)
    if key not in files_cache:
        d = gql('query { modFiles(modId:%d, gameId:"%s") { fileId name version sizeInBytes size category } }'
                % (mod_id, game_id(domain)))
        files_cache[key] = {f['fileId']: f for f in d['modFiles']}
    return files_cache[key]


def walk(node, found, where):
    if isinstance(node, dict):
        n, a = node.get('nexus'), node.get('archive')
        if isinstance(n, dict) and n.get('modId') and n.get('fileId') and isinstance(a, dict) and a.get('size'):
            found.append((where, node.get('id') or node.get('displayName') or node.get('name') or '?', n, a))
        for v in node.values():
            walk(v, found, where)
    elif isinstance(node, list):
        for v in node:
            walk(v, found, where)


def git(*args):
    out = subprocess.run(['git', '-C', ROOT, *args], capture_output=True, text=True, encoding='utf-8')
    if out.returncode != 0:
        sys.exit(f'git {" ".join(args)} не получился: {out.stderr.strip()}')
    return out.stdout


def changed_files(spec):
    """spec 'base' compares the working folder with base; 'base..rev' compares commit rev
    (what is being pushed) and reads the files from that commit."""
    base, _, rev = spec.partition('..')
    names = [l.strip() for l in git('diff', '--name-only', '--diff-filter=AM', base, *([rev] if rev else []), '--', 'data/addons').splitlines()
             if l.strip().endswith('.json')]
    if not rev:
        return [os.path.join(ROOT, n) for n in names]
    return [('git', rev, n) for n in names]


def load(p):
    if isinstance(p, tuple):
        return json.loads(git('show', f'{p[1]}:{p[2]}').lstrip('﻿')), os.path.basename(p[2])
    return json.load(open(p, encoding='utf-8-sig')), os.path.basename(p)


NAME_IDS = re.compile(r'-(\d+)-(\d{5,})\.(?:zip|7z|rar)$', re.I)


def check_name(n, a):
    """Offline: the Nexus file number in the archive name must be the entry's fileId."""
    m = NAME_IDS.search(a.get('localFileName') or '')
    if m and int(m.group(1)) == int(n['modId']) and int(m.group(2)) != int(n['fileId']):
        return f'архив {a["localFileName"]} от файла {m.group(2)}, а в данных fileId {n["fileId"]}: исправь fileId и filePage'
    return None


def check_one(n, a, offline=False):
    """Returns (kind, text): kind is 'ok', 'note', 'error' or 'unchecked'."""
    bad = check_name(n, a)
    if bad:
        return 'error', bad
    if offline:
        return 'ok', ''
    domain = n.get('game') or n.get('gameDomain') or n.get('domain')
    try:
        f = mod_files(domain, int(n['modId'])).get(int(n['fileId']))
    except Exception as e:
        return 'unchecked', str(e)
    if f is None:
        return 'error', 'файла с таким номером на Nexus нет (удалён)'
    if f['category'] in ('REMOVED', 'DELETED'):
        return 'error', f'v{f["version"]}: файл удалён автором ({f["category"]}), у игрока не скачается'
    size_b, size_kb = int(f.get('sizeInBytes') or 0), f.get('size')
    if size_b:
        ok, shown = size_b == int(a['size']), size_b
    elif size_kb:  # old files: Nexus knows only kilobytes
        ok, shown = abs(int(size_kb) * 1024 - int(a['size'])) <= 1024, f'{size_kb} КБ'
    else:  # Nexus does not know the size, cannot compare
        ok, shown = True, None
    if not ok:
        return 'error', f'v{f["version"]}: размер на Nexus {shown}, в данных {a["size"]} (номер файла не от этого архива?)'
    if f['category'] in ('OLD_VERSION', 'ARCHIVED'):
        return 'note', f'v{f["version"]}: файл в {f["category"]}, сейчас качается, но может пропасть'
    return 'ok', ''


def main(argv):
    for stream in (sys.stdout, sys.stderr):
        stream.reconfigure(encoding='utf-8')
    out = None
    if '--out' in argv:
        i = argv.index('--out'); out = argv[i + 1]; argv = argv[:i] + argv[i + 2:]
    offline = '--offline' in argv
    argv = [x for x in argv if x != '--offline']
    paths = []
    if '--changed' in argv:
        i = argv.index('--changed')
        base = argv[i + 1] if i + 1 < len(argv) and not argv[i + 1].startswith('-') and not os.path.exists(argv[i + 1]) else 'origin/data2'
        argv = [x for x in argv if x not in ('--changed', base)]
        paths += changed_files(base)
        if not paths and not argv:
            print(f'Файлы addons не менялись ({base}), проверять нечего.')
            return 0
    if not argv and not paths:
        argv = [os.path.join(ROOT, 'data', 'addons')]
    for p in argv:
        if os.path.isdir(p):
            paths += sorted(os.path.join(p, f) for f in os.listdir(p) if f.endswith('.json'))
        else:
            paths.append(p)
    found = []
    for p in paths:
        try:
            data, where = load(p)
            walk(data, found, where)
        except Exception as e:
            print(f'ОШИБКА  не прочитал {p}: {e}')
            return 1
    lines, count = [], {'ok': 0, 'note': 0, 'error': 0, 'unchecked': 0}
    for i, (where, name, n, a) in enumerate(found, 1):
        kind, text = check_one(n, a, offline)
        count[kind] += 1
        label = {'error': 'ОШИБКА ', 'note': 'заметка', 'unchecked': 'НЕ ПРОВЕРЕН'}.get(kind)
        if label:
            lines.append(f'{label}  {where} | {name} | {n.get("game")} {n["modId"]}/{n["fileId"]} | {text}')
        if i % 50 == 0:
            print(f'... проверено {i} из {len(found)}', file=sys.stderr)
    lines.sort(key=lambda l: (not l.startswith('ОШИБКА'), not l.startswith('НЕ ПРОВЕРЕН'), l))
    lines.append(f'Итого: модов {len(found)}, ошибок {count["error"]}, не проверено {count["unchecked"]}, заметок {count["note"]}.')
    if count['error']:
        lines.append('СТОП: данные с ошибками не публикуем. Исправь fileId и filePage (или архив) и запусти снова.')
    elif count['unchecked']:
        lines.append('СТОП: Nexus ответил не на все запросы. Запусти ещё раз через пару минут.')
    else:
        lines.append('Можно публиковать.' + (' Заметки выше: кандидаты на обновление, не срочно.' if count['note'] else ''))
    text = '\n'.join(lines)
    if out:
        open(out, 'w', encoding='utf-8').write(text + '\n')
    sys.stdout.buffer.write((text + '\n').encode('utf-8'))
    sys.stdout.flush()
    return 1 if count['error'] else 2 if count['unchecked'] else 0


if __name__ == '__main__':
    sys.exit(main(sys.argv[1:]))
