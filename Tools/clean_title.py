"""Removes the 1.05+ patch credits (作者/整理者/Q群/公众号, blue text at the bottom left) from the title and
palace backgrounds, which the original game does not have. Writes GameData/patches/SHAPE/MENU/TITLEBG.SHP and
TITLEBG2.SHP, which Tools/stage_data.py puts in place of the PAK's copies. Run once; the outputs are committed.

  python Tools/clean_title.py <Sango2.PAK> GameData/patches/SHAPE/MENU     (needs opencv-contrib-python-headless)

Only the text pixels (and, on TITLEBG, the block of army behind the top three lines) change: the army is copied
from 380 px to the right, the rest is filled by OpenCV's texture inpainting (xphoto FSR). The image is fully
opaque, so the new RGB565 values are written over the old ones in the original SHP bytes.
"""
import struct, sys, os
import numpy as np, cv2
pak, outdir = sys.argv[1], sys.argv[2]
BOXES = {'TITLEBG.SHP': (0, 378, 152, 462), 'TITLEBG2.SHP': (0, 398, 152, 480)}
f = open(pak, 'rb'); magic, cnt, dof, _ = struct.unpack('<4sIII', f.read(16)); f.seek(dof); D = f.read(cnt * 64); E = {}
for i in range(cnt):
    e = D[i*64:i*64+64]; sz, of = struct.unpack('<II', e[:8]); E[e[24:].split(b'\0')[0].decode('ascii').upper()] = (of, sz)
os.makedirs(outdir, exist_ok=True)
for name, (x0, y0, x1, y1) in BOXES.items():
    of, sz = E['SHAPE' + chr(92) + 'MENU' + chr(92) + name]; f.seek(of); d = bytearray(f.read(sz))
    key, w, h, hx, hy = struct.unpack_from('<5i', d, 16)
    rows = struct.unpack_from('<%dI' % h, d, 36)
    img = np.zeros((h, w, 3), np.uint8); where = -np.ones((h, w), np.int64)
    for y in range(h):
        p = rows[y]
        while True:
            x, = struct.unpack_from('<H', d, p)
            if x == 0xFFFF: break
            n, = struct.unpack_from('<H', d, p + 2)
            for i in range(n):
                v, = struct.unpack_from('<H', d, p + 4 + 2 * i)
                img[y, x + i] = (((v >> 11) & 31) * 255 // 31, ((v >> 5) & 63) * 255 // 63, (v & 31) * 255 // 31)
                where[y, x + i] = p + 4 + 2 * i
            p += 4 + 2 * n
    r, g, b = [img[..., k].astype(int) for k in range(3)]
    text = ((b >= 110) & (b - np.maximum(r, g) >= 45)) | ((r >= 180) & (g >= 180) & (b >= 180))
    mask = np.zeros((h, w), np.uint8); mask[y0:y1, x0:x1] = text[y0:y1, x0:x1] * 255
    mask = cv2.dilate(mask, np.ones((3, 3), np.uint8), iterations=2)
    mask[:y0, :] = 0; mask[y1:, :] = 0; mask[:, x1:] = 0
    src = np.ascontiguousarray(img[..., ::-1]); fixed = src.copy()
    cv2.xphoto.inpaint(src, 255 - mask, fixed, cv2.xphoto.INPAINT_FSR_BEST)
    fixed = fixed[..., ::-1].copy()
    if name == 'TITLEBG.SHP':
        # The army behind the top three lines repeats along the row: copy a block from 380 px to the right,
        # with a 6 px blend at its top and right edges.
        y0b, y1b, w0, dx = 376, 440, 154, 380
        src = img.copy(); src[y0b:y1b, 0:w0] = img[y0b:y1b, dx:dx + w0]
        for k in range(6):
            a = (k + 1) / 7
            fixed[y0b + k, 0:w0] = (a * src[y0b + k, 0:w0] + (1 - a) * fixed[y0b + k, 0:w0]).astype(np.uint8)
            fixed[y0b:y1b, w0 - 1 - k] = (a * src[y0b:y1b, w0 - 1 - k] + (1 - a) * fixed[y0b:y1b, w0 - 1 - k]).astype(np.uint8)
        fixed[y0b + 6:y1b, 0:w0 - 6] = src[y0b + 6:y1b, 0:w0 - 6]
        mask[y0b:y1b, 0:w0] = 255
    ys, xs = np.nonzero(mask)
    assert (where[ys, xs] >= 0).all()
    for y, x in zip(ys, xs):
        R, G, B = (int(c) for c in fixed[y, x])
        struct.pack_into('<H', d, int(where[y, x]), ((R * 31 + 127) // 255) << 11 | ((G * 63 + 127) // 255) << 5 | ((B * 31 + 127) // 255))
    open(os.path.join(outdir, name), 'wb').write(d)
    print(name, 'pixels replaced:', len(ys))
