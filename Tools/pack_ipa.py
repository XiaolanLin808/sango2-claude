"""Adds the player's own game data to an unsigned IPA built by CI, for personal sideloading.

The data never goes to GitHub: CI builds a code-only IPA, and this runs locally on that IPA. An unsigned IPA is
a plain zip and the sideloader signs the app after this, so adding files to the bundle is safe. The app looks for
Sango2.PAK in Payload/<app>/Data/Raw (Application.streamingAssetsPath) after its Documents folder.

Usage: python -I pack_ipa.py <code-only.ipa> <game folder> <out.ipa> [extra folder ...]
  Bundles Sango2.PAK and the MP3 folder from <game folder>; each extra folder (for example a portrait pack's
  directory containing Shape/) is merged into Data/Raw as well."""
import os, sys, zipfile

src, game, out = sys.argv[1], sys.argv[2], sys.argv[3]
extras = sys.argv[4:]

with zipfile.ZipFile(src) as zin:
    names = zin.namelist()
    apps = sorted({n.split('/')[1] for n in names if n.startswith('Payload/') and n.split('/')[1].endswith('.app')})
    if len(apps) != 1: sys.exit('expected one .app in Payload, found %r' % apps)
    raw = 'Payload/%s/Data/Raw/' % apps[0]
    with zipfile.ZipFile(out, 'w', zipfile.ZIP_DEFLATED, compresslevel=6) as zout:
        for info in zin.infolist():
            if info.filename.startswith(raw + 'Sango2.PAK') or info.filename.startswith(raw + 'MP3/'): continue
            zout.writestr(info, zin.read(info.filename))

        def add(path, arc, store=False):
            zi = zipfile.ZipInfo.from_file(path, arc)
            zi.external_attr = 0o644 << 16
            zi.compress_type = zipfile.ZIP_STORED if store else zipfile.ZIP_DEFLATED
            with open(path, 'rb') as f: zout.writestr(zi, f.read())

        pak = next((os.path.join(game, f) for f in os.listdir(game) if f.lower() == 'sango2.pak'), None)
        if not pak: sys.exit('Sango2.PAK not found in ' + game)
        add(pak, raw + 'Sango2.PAK')
        n = 1
        mp3 = next((os.path.join(game, d) for d in os.listdir(game) if d.lower() == 'mp3' and os.path.isdir(os.path.join(game, d))), None)
        if mp3:
            for f in sorted(os.listdir(mp3)):
                p = os.path.join(mp3, f)
                if os.path.isfile(p): add(p, raw + 'MP3/' + f, store=True); n += 1
        for e in extras:
            for dp, _, fs in os.walk(e):
                for f in fs:
                    if f.lower().endswith('.txt'): continue
                    p = os.path.join(dp, f)
                    add(p, raw + os.path.relpath(p, e).replace(os.sep, '/')); n += 1
print('%s: %d data files added under %s, %.1f MB' % (out, n, raw, os.path.getsize(out) / 1048576))
