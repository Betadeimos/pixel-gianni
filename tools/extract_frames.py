"""Build assets/atlas.png from Gianni's sprite sheets.

Each sheet is a 4-column x 8-row grid with a transparent background. The atlas
stacks them: rows 0-7 sheet 1, rows 8-15 sheet 2, rows 16-23 sheet 3. Each frame
goes into a CELL x CELL slot, with the paws on BASELINE.

- Sheet 1 sizes were measured and then hand-tuned in the app's debug mode; both
  are baked in here.
- Every row in sheets 2 and 3 that continues a sheet-1 pose (sit idle from sit,
  kneading from loaf, ...) is matched to that pose automatically: the scale and
  horizontal shift with the best silhouette overlap win. That way switching
  between the two animations doesn't make him jump or change size. Rows with
  no partner pose use the typical scale of their sheet.

Usage:  python tools/extract_frames.py
"""
import os
import numpy as np
from PIL import Image
from scipy import ndimage

ROOT = os.path.dirname(os.path.dirname(os.path.abspath(__file__)))
OUT_DIR = os.path.join(ROOT, "assets")
SHEETS = [
    os.path.join(ROOT, "Pixel Art Tabby Cat Sprite Sheet.png"),
    os.path.join(ROOT, "Gianni Sheet 2.png"),
    os.path.join(ROOT, "Gianni Sheet 3.png"),
]
COLS, ROWS_PER_SHEET = 4, 8
CELL = 256        # output frame size (room so scaled poses never clip)
BASELINE = 248    # paws (lowest solid pixel row) end here

# Sheet 1: measured scale x the size you tuned in debug mode (rows 0-7).
SHEET1_SCALE = {
    0: 0.815 * 1.10,                                   # loaf
    1: 1.0,                                            # walk (reference size)
    2: 1.06 * 1.07,                                    # run
    3: [0.95, 0.92 * 1.04, 0.89 * 1.08, 0.885 * 1.08],  # stand -> sit
    4: 0.82 * 1.12,                                    # lie down -> sleep
    5: 1.02 * 1.04,                                    # jump
    6: 0.835 * 1.12,                                   # groom
    7: 1.02 * 0.98,                                    # stretch
}

# Sheets 2/3: atlas row -> (partner atlas row, partner frame) to match against.
PARTNER = {
    8: (0, 0),     # turn around (lying)        ~ loaf
    9: (3, 3),     # sitting idle                ~ sit
    10: (0, 0),    # kneading (loaf)             ~ loaf
    11: (5, 0),    # paw swat (crouch)           ~ jump crouch
    12: (3, 3),    # yawn (sitting)              ~ sit
    16: (1, 0),    # walk 8 frames, part 1       ~ walk
    21: (1, 0),    # eating (standing)           ~ walk
    22: (3, 3),    # looking up (sitting)        ~ sit
    23: (3, 3),    # meowing (sitting)           ~ sit
}
SAME_AS = {17: 16}                 # walk part 2 uses exactly the same fit as part 1
KEEP_LAYOUT = {15, 19, 20}         # held, ledge pull-up, falling: keep in-cell motion


def clean_alpha(cell_rgba):
    """Drop faint alpha noise and make the body fully opaque."""
    a = np.asarray(cell_rgba).copy()
    al = a[..., 3].astype(np.float32)
    al = np.clip((al - 12) / (235 - 12), 0, 1) * 255
    a[..., 3] = al.astype(np.uint8)
    a[al == 0] = 0
    return Image.fromarray(a, "RGBA")


MARGIN = 48   # sprites may stick out of their nominal grid cell (tall ears, tails)


def load_cells(path):
    """Cut each sprite out as its own blobs (assigned to a grid cell by centre), so parts
    of a neighbour that poke into the cell (e.g. ears from the row below) are left out.
    Each cell image keeps the nominal grid cell at offset MARGIN."""
    sheet = clean_alpha(Image.open(path).convert("RGBA"))
    px = np.asarray(sheet)
    w, h = sheet.size
    cw, ch = w / COLS, h / ROWS_PER_SHEET
    m = ndimage.binary_dilation(px[..., 3] > 20, iterations=3)
    labels, n = ndimage.label(m)
    centers = ndimage.center_of_mass(m, labels, range(1, n + 1))
    owner = np.zeros(n + 1, dtype=np.int32) - 1
    for i, (cy, cx) in enumerate(centers):
        r = min(ROWS_PER_SHEET - 1, int(cy // ch)); c = min(COLS - 1, int(cx // cw))
        owner[i + 1] = r * COLS + c
    cell_of = owner[labels]                     # per pixel: which cell owns it (-1 = none)
    cells = []
    for r in range(ROWS_PER_SHEET):
        row = []
        for c in range(COLS):
            x0, y0 = round(c * cw) - MARGIN, round(r * ch) - MARGIN
            cwi, chi = round(cw) + 2 * MARGIN, round(ch) + 2 * MARGIN
            out = np.zeros((chi, cwi, 4), np.uint8)
            sx0, sy0 = max(0, x0), max(0, y0)
            sx1, sy1 = min(w, x0 + cwi), min(h, y0 + chi)
            src = px[sy0:sy1, sx0:sx1].copy()
            src[cell_of[sy0:sy1, sx0:sx1] != r * COLS + c] = 0
            out[sy0 - y0:sy1 - y0, sx0 - x0:sx1 - x0] = src
            row.append(Image.fromarray(out, "RGBA"))
        cells.append(row)
    return cells


def foot_of(cell):
    al = np.asarray(cell.getchannel("A"))
    rows = np.where((al > 200).any(1))[0]
    return rows.max() + 1 if len(rows) else cell.height


def place(cell, f, dx=0, keep_layout=False):
    """Scale about the paws and put them at (CELL/2 + dx, BASELINE)."""
    anchor_y = (cell.height - MARGIN) if keep_layout else foot_of(cell)
    scaled = cell.resize((max(1, round(cell.width * f)), max(1, round(cell.height * f))), Image.LANCZOS)
    ox = round(CELL / 2 + dx - (cell.width / 2) * f)
    oy = round(BASELINE - anchor_y * f)
    out = Image.new("RGBA", (CELL, CELL), (0, 0, 0, 0))
    out.paste(scaled, (ox, oy))
    return out


def mask(img):
    return np.asarray(img.getchannel("A")) > 128


def best_fit(cell, ref_img):
    """Scale and x shift that best overlap the reference silhouette."""
    ref = mask(ref_img)
    best = (-1, 1.0, 0)
    for f in np.arange(0.75, 1.35, 0.01):
        m = mask(place(cell, f))
        for dx in range(-40, 41):
            sh = np.zeros_like(m)
            if dx >= 0:
                sh[:, dx:] = m[:, :CELL - dx]
            else:
                sh[:, :dx] = m[:, -dx:]
            inter = np.logical_and(sh, ref).sum()
            union = np.logical_or(sh, ref).sum()
            iou = inter / union if union else 0
            if iou > best[0]:
                best = (iou, float(f), dx)
    return best


def lean_angle(img):
    """Degrees the body leans right from vertical (principal axis, ignoring the tail/haunches)."""
    ys, xs = np.nonzero(mask(img))
    sel = ys < np.percentile(ys, 75)
    pts = np.stack([xs[sel] - xs[sel].mean(), ys[sel] - ys[sel].mean()])
    _, vecs = np.linalg.eigh(np.cov(pts))
    ax = vecs[:, 1]
    if ax[1] > 0:
        ax = -ax
    return float(np.degrees(np.arctan2(ax[0], -ax[1])))


def rebase(img):
    """Move the lowest solid row back onto BASELINE."""
    al = np.asarray(img.getchannel("A"))
    rows_ = np.where((al > 200).any(1))[0]
    out = Image.new("RGBA", img.size, (0, 0, 0, 0))
    out.paste(img, (0, BASELINE - (rows_.max() + 1)))
    return out


def main():
    sheets = [load_cells(p) for p in SHEETS if os.path.exists(p)]
    rows = len(sheets) * ROWS_PER_SHEET
    atlas = Image.new("RGBA", (CELL * COLS, CELL * rows), (0, 0, 0, 0))
    frames = {}

    # sheet 1
    for r in range(ROWS_PER_SHEET):
        for c in range(COLS):
            v = SHEET1_SCALE[r]
            frames[(r, c)] = place(sheets[0][r][c], v[c] if isinstance(v, list) else v)

    # sheets 2 and 3: fit to partner poses, then fill the rest with the sheet's typical scale
    fits = {}
    for s in range(1, len(sheets)):
        matched = []
        for lr in range(ROWS_PER_SHEET):
            ar = s * ROWS_PER_SHEET + lr
            if ar in PARTNER:
                iou, f, dx = best_fit(sheets[s][lr][0], frames[PARTNER[ar]])
                fits[ar] = (f, dx, iou)
                matched.append(f)
        typical = float(np.median(matched)) if matched else 1.0
        for lr in range(ROWS_PER_SHEET):
            ar = s * ROWS_PER_SHEET + lr
            if ar in SAME_AS:
                fits[ar] = fits[SAME_AS[ar]]
            elif ar not in fits:
                fits[ar] = (typical, 0, None)
            f, dx, _ = fits[ar]
            for c in range(COLS):
                frames[(ar, c)] = place(sheets[s][lr][c], f, dx, ar in KEEP_LAYOUT)

    # Row 24, climbing: the sheet's "climb" frames (row 18, frames 2-3) are drawn leaning back
    # on the haunches. Rotate them upright so the whole body hugs the wall on the right.
    if rows > 18:
        rows += 1
        climb = []
        for c in (2, 3):
            img = frames[(18, c)]
            ang = lean_angle(img)
            up = img.rotate(ang, resample=Image.BICUBIC, center=(CELL / 2, BASELINE - 90))
            climb.append(rebase(up))
        for c in range(COLS):
            frames[(24, c)] = climb[c % 2]
        print("climb frames rotated upright by %.1f / %.1f deg" % (lean_angle(frames[(18, 2)]), lean_angle(frames[(18, 3)])))
        atlas = Image.new("RGBA", (CELL * COLS, CELL * rows), (0, 0, 0, 0))

    for (r, c), img in frames.items():
        atlas.paste(img, (c * CELL, r * CELL))

    os.makedirs(OUT_DIR, exist_ok=True)
    atlas.save(os.path.join(OUT_DIR, "atlas.png"), optimize=True)
    prev = Image.new("RGBA", atlas.size, (40, 44, 52, 255))
    prev.alpha_composite(atlas)
    prev.convert("RGB").save(os.path.join(OUT_DIR, "atlas_preview.png"))

    # app icon from the sitting frame
    sit = frames[(3, 3)].crop(frames[(3, 3)].getbbox())
    side = max(sit.size) + 8
    icon = Image.new("RGBA", (side, side), (0, 0, 0, 0))
    icon.alpha_composite(sit, ((side - sit.width) // 2, (side - sit.height) // 2))
    icon.save(os.path.join(OUT_DIR, "gianni.ico"),
              sizes=[(16, 16), (24, 24), (32, 32), (48, 48), (64, 64), (128, 128), (256, 256)])

    for ar in sorted(fits):
        f, dx, iou = fits[ar]
        print("row %2d  scale %.2f  dx %+3d  %s" % (ar, f, dx, "match %.2f" % iou if iou is not None else "sheet typical"))
    print("wrote", os.path.join(OUT_DIR, "atlas.png"), atlas.size)


if __name__ == "__main__":
    main()
