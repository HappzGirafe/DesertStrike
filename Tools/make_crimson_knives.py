"""
Makes the pictures of the Crimson knives (1.22.8):
    py -3 Tools/make_crimson_knives.py <project folder>
"""
# Assets/Resources/Skins/Knife/Crimson Balisong/main.png: deep red with dark smoke curling through it, thin bright red
# rims at the smoke's edges (the balisong's blade is side-projected, uv = (z, y) * 4 + 0.5, and wraps round mid-blade,
# so the picture tiles without seams both ways; the blade shows a band about 0.13 of the picture high across its
# middle, so the smoke's curls are about that size). Assets/Resources/Skins/Knife/Crimson Karambit/grip.png: a grey
# grainy grip that tiles. Made from seeded random numbers (the same every run): nothing is copied. Pure Python (no
# PIL): about half a minute.
import math, os, random, struct, sys, zlib

ROOT = sys.argv[1] if len(sys.argv) > 1 else "."
KNIVES = os.path.join(ROOT, "Assets", "Resources", "Skins", "Knife")


def png(path, size, rows):
    raw = b"".join(b"\x00" + bytes(row) for row in rows)
    def chunk(kind, data):
        return struct.pack(">I", len(data)) + kind + data + struct.pack(">I", zlib.crc32(kind + data) & 0xFFFFFFFF)
    os.makedirs(os.path.dirname(path), exist_ok=True)
    with open(path, "wb") as f:
        f.write(b"\x89PNG\r\n\x1a\n" + chunk(b"IHDR", struct.pack(">IIBBBBB", size, size, 8, 2, 0, 0, 0))
                + chunk(b"IDAT", zlib.compress(raw, 9)) + chunk(b"IEND", b""))
    print("wrote", path)


class Tiling:
    """Smooth random values (0 to 1) that tile: value noise on a lattice `cells` across the picture, `octaves` times,
    each twice as fine and `falloff` as strong. at(u, v) takes picture widths, any value (it wraps round)."""

    def __init__(self, seed, cells, octaves, falloff=0.5):
        rng = random.Random(seed)
        self.layers, amount, total = [], 1.0, 0.0
        for octave in range(octaves):
            n = cells << octave
            self.layers.append((n, [[rng.random() for _ in range(n)] for _ in range(n)], amount))
            total += amount
            amount *= falloff
        self.total = total

    def at(self, u, v):
        sum = 0.0
        for n, lattice, amount in self.layers:
            x, y = u * n, v * n
            i, j = math.floor(x), math.floor(y)
            tx, ty = x - i, y - j
            tx, ty = tx * tx * (3.0 - 2.0 * tx), ty * ty * (3.0 - 2.0 * ty)
            i, j = i % n, j % n
            row, below = lattice[j], lattice[(j + 1) % n]
            i1 = (i + 1) % n
            a = row[i] + (row[i1] - row[i]) * tx
            b = below[i] + (below[i1] - below[i]) * tx
            sum += (a + (b - a) * ty) * amount
        return sum / self.total


def mix(a, b, t):
    return tuple(x + (y - x) * t for x, y in zip(a, b))


def bump(value, centre, width):   # 1 at centre, 0 from `width` away
    return max(0.0, 1.0 - abs(value - centre) / width)


def smooth(edge0, edge1, value):
    t = min(1.0, max(0.0, (value - edge0) / (edge1 - edge0)))
    return t * t * (3.0 - 2.0 * t)


def crimson_smoke(size=1024):
    deep, red, bright, dark = (112, 7, 17), (172, 14, 30), (232, 44, 56), (22, 3, 6)
    warp_u, warp_v = Tiling(11, 3, 3), Tiling(12, 3, 3)
    smoke, shade = Tiling(13, 6, 5, 0.5), Tiling(14, 4, 2)
    rng = random.Random(15)
    field = []
    for y in range(size):
        v = y / size
        for x in range(size):
            u = x / size
            du, dv = warp_u.at(u, v) - 0.5, warp_v.at(u, v) - 0.5   # the smoke's curls: it is read from pushed places
            field.append(smoke.at(u + 0.55 * du, v + 0.55 * dv))
    ordered = sorted(field[::7])   # spread the values out over 0 to 1
    low, high = ordered[len(ordered) // 50], ordered[-len(ordered) // 50]
    rows = []
    for y in range(size):
        row = bytearray()
        for x in range(size):
            s = min(1.0, max(0.0, (field[y * size + x] - low) / (high - low)))
            colour = mix(deep, red, shade.at(x / size, y / size))
            colour = mix(colour, bright, 0.5 * bump(s, 0.5, 0.05))                     # a bright rim round the smoke
            cloud = smooth(0.56, 0.86, s)                                               # the thick smoke
            wisp = max(0.8 * bump(s, 0.36, 0.04), 0.5 * bump(s, 0.24, 0.03))          # thin threads of it
            colour = mix(colour, dark, max(0.94 * cloud, 0.75 * wisp))
            grain = rng.uniform(-1.5, 1.5)
            row.extend(min(255, max(0, int(round(c + grain)))) for c in colour)
        rows.append(row)
    return rows


def grey_grip(size=512):
    mottle, grain = Tiling(21, 8, 3), Tiling(22, 128, 1)
    rng = random.Random(23)
    rows = []
    for y in range(size):
        row = bytearray()
        for x in range(size):
            u, v = x / size, y / size
            g = 96.0 + 26.0 * (mottle.at(u, v) - 0.5) + 34.0 * (grain.at(u, v) - 0.5) + rng.uniform(-7.0, 7.0)
            row.extend(min(255, max(0, int(round(c)))) for c in (g, g, g + 5.0))
        rows.append(row)
    return rows


if __name__ == "__main__":
    png(os.path.join(KNIVES, "Crimson Balisong", "main.png"), 1024, crimson_smoke())
    png(os.path.join(KNIVES, "Crimson Karambit", "grip.png"), 512, grey_grip())
