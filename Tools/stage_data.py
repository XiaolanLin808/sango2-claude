"""Stages the game data for the iOS build, in a smaller form that plays the same.

  python3 Tools/stage_data.py GameData Assets/StreamingAssets

* Sango2.PAK is rejoined from GameData/Sango2.PAK.part*, checked against GameData/Sango2.PAK.sha256, and
  rewritten as Sango2.pkz: the same files (byte for byte), grouped by folder into blocks of up to 256 KB
  compressed with raw LZMA1 (lc=3 lp=0 pb=2), read by Assets/Scripts/Data/Lzma.cs + PakArchive.cs.
  Files under GameData/patches replace the PAK's file of the same path (the title backgrounds without the
  1.05+ credits, made by Tools/clean_title.py).
  Every entry is decompressed again and compared before the file is written.
* The MP3 music is re-encoded at 128 kbps with ffmpeg (libmp3lame) when ffmpeg is available; otherwise the
  original files are copied.
"""
import hashlib, lzma, os, shutil, struct, subprocess, sys

BLOCK = 1 << 18
FILTERS = [{'id': lzma.FILTER_LZMA1, 'preset': 9 | lzma.PRESET_EXTREME, 'lc': 3, 'lp': 0, 'pb': 2, 'dict_size': BLOCK}]


def read_pak(data):
    if data[:4] != b'PAKS': sys.exit('not a PAK')
    n, doff = struct.unpack_from('<II', data, 4)
    out = []
    for i in range(n):
        o = doff + i * 64
        size, off = struct.unpack_from('<II', data, o)
        name = data[o + 24:o + 64].split(b'\0')[0].decode('ascii')
        out.append((name, data[off:off + size]))
    return out


def main():
    src, dst = sys.argv[1], sys.argv[2]
    os.makedirs(dst, exist_ok=True)
    parts = sorted((f for f in os.listdir(src) if f.startswith('Sango2.PAK.part')), key=lambda f: int(f[15:]))
    pak = b''.join(open(os.path.join(src, f), 'rb').read() for f in parts)
    want = open(os.path.join(src, 'Sango2.PAK.sha256')).read().split()[0]
    if hashlib.sha256(pak).hexdigest() != want: sys.exit('Sango2.PAK checksum mismatch')
    entries = read_pak(pak)

    # GameData/patches/<path> replaces the PAK file of the same path (e.g. the title backgrounds without the
    # 1.05+ credits, Tools/clean_title.py). Only existing files can be replaced.
    patch_root = os.path.join(src, 'patches')
    patched = {}
    for dp, _, fs in os.walk(patch_root):
        for f in fs:
            rel = os.path.relpath(os.path.join(dp, f), patch_root).replace(os.sep, '\\').upper()
            patched[rel] = open(os.path.join(dp, f), 'rb').read()
    names = {n.upper() for n, _ in entries}
    missing = set(patched) - names
    if missing: sys.exit('patches for files not in the PAK: ' + ', '.join(sorted(missing)))
    entries = [(n, patched.get(n.upper(), d)) for n, d in entries]
    if patched: print('patched:', ', '.join(sorted(patched)))

    # blocks: whole files of one folder, in name order, up to BLOCK bytes (a bigger file gets its own block)
    entries.sort(key=lambda e: e[0].upper())
    blocks, index, cur, cur_dir = [], [], [], None
    def flush():
        if cur: blocks.append(list(cur)); cur.clear()
    for name, data in entries:
        d = name.upper().rsplit('\\', 1)[0]
        size = sum(len(x) for _, x in cur)
        if cur and (d != cur_dir or size + len(data) > BLOCK): flush()
        cur_dir = d
        cur.append((name, data))
    flush()

    packed, table = [], []
    for bi, blk in enumerate(blocks):
        raw = b''.join(x for _, x in blk)
        comp = lzma.compress(raw, format=lzma.FORMAT_RAW, filters=FILTERS)
        if lzma.decompress(comp, format=lzma.FORMAT_RAW, filters=FILTERS)[:len(raw)] != raw: sys.exit('LZMA round trip failed')
        off = 0
        for name, data in blk:
            index.append((name, bi, off, len(data))); off += len(data)
        packed.append(comp); table.append(len(raw))

    head = bytearray(b'PKZ1' + struct.pack('<II', len(index), len(blocks)))
    ent = bytearray()
    for name, bi, off, size in index:
        nb = name.encode('ascii')
        ent += struct.pack('<B', len(nb)) + nb + struct.pack('<III', bi, off, size)
    pos = len(head) + 12 * len(blocks) + len(ent)
    for comp, raw in zip(packed, table):
        head += struct.pack('<III', pos, len(comp), raw); pos += len(comp)
    out = os.path.join(dst, 'Sango2.pkz')
    with open(out, 'wb') as f:
        f.write(head); f.write(ent)
        for comp in packed: f.write(comp)
    old = os.path.join(dst, 'Sango2.PAK')
    if os.path.exists(old): os.remove(old)
    print(f'Sango2.pkz: {len(index)} files, {len(blocks)} blocks, '
          f'{len(pak) / 1048576:.1f} MB -> {os.path.getsize(out) / 1048576:.1f} MB')

    mp3_src, mp3_dst = os.path.join(src, 'MP3'), os.path.join(dst, 'MP3')
    os.makedirs(mp3_dst, exist_ok=True)
    ff = shutil.which('ffmpeg')
    total = 0
    for f in sorted(os.listdir(mp3_src)):
        if not f.lower().endswith('.mp3'): continue
        s, d = os.path.join(mp3_src, f), os.path.join(mp3_dst, f)
        if ff:
            subprocess.run([ff, '-v', 'error', '-y', '-i', s, '-map', '0:a', '-map_metadata', '-1',
                            '-codec:a', 'libmp3lame', '-b:a', '128k', d], check=True)
        else:
            shutil.copyfile(s, d)
        total += os.path.getsize(d)
    print(f'MP3: {"re-encoded at 128 kbps" if ff else "copied (no ffmpeg)"}, {total / 1048576:.1f} MB')


if __name__ == '__main__':
    main()
