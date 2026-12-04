"""Generates Assets/Resources/Big5Map.bytes: for each SANGO.IDX cell ((lead-0x81)*157 + t), the Unicode
character the 1.05+ font shows there (u16 LE, 0 = none). The patched font draws simplified glyphs at Big5
codes, so the cp950 (traditional) character is converted with OpenCC's TSCharacters table
(opencc-python-reimplemented, Apache-2.0).
Usage: python -I gen_big5map.py <TSCharacters.txt> <out.bytes>"""
import struct, sys
ts = {}
for line in open(sys.argv[1], encoding='utf-8'):
    k, v = line.rstrip('\n').split('\t'); ts[k] = v.split(' ')[0]
out = bytearray()
n = 0
for lead in range(0x81, 0xFF):
    for t in range(157):
        trail = t + 0x40 if t < 0x3F else t + 0x62
        try: ch = bytes([lead, trail]).decode('cp950')
        except UnicodeDecodeError: ch = ''
        if len(ch) == 1: ch = ts.get(ch, ch); n += 1
        out += struct.pack('<H', ord(ch) if len(ch) == 1 and ord(ch) < 0x10000 else 0)
open(sys.argv[2], 'wb').write(out)
print(n, 'cells mapped,', len(out), 'bytes')
