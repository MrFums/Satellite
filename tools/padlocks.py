# The containers each map has a padlock on (Tarkov 1.3's, shot or blown off to open the crate), read from the game's
# own level files, written to web/padlocks.js for the page.
#   python tools/padlocks.py <game's EscapeFromTarkov_Data folder> <Satellite's maps folder>
# Needs UnityPy (pip install UnityPy). A crate's padlock is a HandlerInteractable MonoBehaviour whose raw data holds
# just two strings: its trigger's id ("Shoot_<number>") and the container's id. The MonoBehaviour has no typetree,
# so the strings are read straight out of its bytes. Each id is given to the map whose places.json lists it (the
# location's own map, not its versions or seasons); an id that more than one place has ("Lootable_00003") is left out.
import glob, json, os, re, sys
from collections import defaultdict

import UnityPy

data, maps = sys.argv[1], sys.argv[2]

owner = defaultdict(set)
for f in glob.glob(os.path.join(maps, '*', 'places.json')):
    loc = os.path.basename(os.path.dirname(f))
    if '~' in loc or '@' in loc:
        continue
    for b in json.load(open(f, encoding='utf-8')).get('boxes', []):
        owner[b['id']].add(loc)

# (only the level files with a padlock in them are read: they're found by their bytes first, as UnityPy is slow)
found = defaultdict(set)
for level in sorted(glob.glob(os.path.join(data, 'level*'))):
    with open(level, 'rb') as fh:
        if b'Shoot_' not in fh.read():
            continue
    for o in UnityPy.load(level).objects:
        if o.type.name != 'MonoBehaviour':
            continue
        raw = o.get_raw_data()
        if b'Shoot_' not in raw:
            continue
        words = [w.decode() for w in re.findall(rb'[ -~]{5,}', raw) if w.strip()]
        if len(words) != 2 or not words[0].startswith('Shoot_'):
            continue
        locs = owner.get(words[1], set())
        # (the same place in two maps counts once: Factory by day and by night, Ground Zero and its high-level one)
        if len({re.sub(r'_(day|night|high)$', '', l) for l in locs}) == 1:
            for l in locs:
                found[l].add(words[1])

out = os.path.join(os.path.dirname(os.path.abspath(__file__)), '..', 'web', 'padlocks.js')
with open(out, 'w', encoding='utf-8', newline='\n') as fh:
    fh.write('// The containers with a padlock on, by map: made by tools/padlocks.py from the game\'s level files.\n')
    fh.write('window.SATELLITE_PADLOCKS = ' + json.dumps({k: sorted(v) for k, v in sorted(found.items())}, indent=0) + ';\n')
print({k: len(v) for k, v in sorted(found.items())})
