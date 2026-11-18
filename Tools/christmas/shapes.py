"""Shapes the Christmas decorations are made of, added to an object's blender_build.Builder: spheres, bulbs, stars,
tubes along a line (wires, garlands, the canes' hooks), fir tiers with ragged rims, roof slabs, and the points of a
string that sags between its ends. Sizes in metres, positions in the village file's frame (x east, y north, z up).
Each function returns the faces it made, so the caller can point their UVs at a palette colour (mats.paint).
"""
import math

from mathutils import Vector

from blender_build import UP


def flat(a):
    """The direction `a` degrees anticlockwise from east, and the one 90 degrees to its left."""
    r = math.radians(a)
    return Vector((math.cos(r), math.sin(r), 0.0)), Vector((-math.sin(r), math.cos(r), 0.0))


def planar_uv(scale):
    return lambda face, co: ((co.x + 0.7 * co.y) / scale, (co.z + 0.7 * co.y) / scale)


def sphere(b, centre, radius, segments=10, rings=6, squash=(1.0, 1.0, 1.0), uv_scale=1.0):
    """A sphere (squash stretches it along x, y, z)."""
    sx, sy, sz = squash
    pts = [centre + Vector((0, 0, -radius * sz))]
    for r in range(1, rings):
        phi = math.pi * r / rings - math.pi / 2
        for s in range(segments):
            th = 2 * math.pi * s / segments
            pts.append(centre + Vector((math.cos(phi) * math.cos(th) * radius * sx,
                                        math.cos(phi) * math.sin(th) * radius * sy, math.sin(phi) * radius * sz)))
    pts.append(centre + Vector((0, 0, radius * sz)))
    top = len(pts) - 1
    faces = [(0, 1 + (s + 1) % segments, 1 + s) for s in range(segments)]
    for r in range(rings - 2):
        for s in range(segments):
            a, c = 1 + r * segments + s, 1 + r * segments + (s + 1) % segments
            faces.append((a, c, c + segments, a + segments))
    last = 1 + (rings - 2) * segments
    faces += [(last + s, last + (s + 1) % segments, top) for s in range(segments)]
    return b.piece(pts, faces, planar_uv(uv_scale))


def bulb(b, centre, radius):
    """A light bulb: a small three-sided double pyramid, longer than wide, hanging under `centre`."""
    c = centre + Vector((0, 0, -radius * 0.4))
    pts = [c + Vector((math.cos(a) * radius, math.sin(a) * radius, 0)) for a in (0.0, 2.094, 4.189)]
    pts += [c + Vector((0, 0, radius * 1.1)), c + Vector((0, 0, -radius * 1.6))]
    faces = [(0, 1, 3), (1, 2, 3), (2, 0, 3), (1, 0, 4), (2, 1, 4), (0, 2, 4)]
    return b.piece(pts, faces, lambda face, co: (0.5, 0.5))


def star(b, centre, facing, radius, inner=0.45, thickness=0.1, turn=90.0):
    """A five-pointed star standing upright, facing `facing` (a flat direction), its points `radius` from the middle
    and its middle `thickness` thick (a faceted star, raised front and back)."""
    side = Vector((-facing.y, facing.x, 0.0)).normalized()
    pts = []
    for k in range(10):
        a = math.radians(turn) + math.pi * k / 5
        r = radius if k % 2 == 0 else radius * inner
        pts.append(centre + side * (math.cos(a) * r) + UP * (math.sin(a) * r))
    pts.append(centre + facing * (thickness / 2))
    pts.append(centre - facing * (thickness / 2))
    faces = [(k, (k + 1) % 10, 10) for k in range(10)] + [((k + 1) % 10, k, 11) for k in range(10)]
    return b.piece(pts, faces, lambda face, co: (0.5, 0.5))


def frames(points):
    """A turned frame (tangent, normal, binormal) at each point of a line, carried along so it does not twist."""
    n = len(points)
    tangents = []
    for i in range(n):
        a, c = points[max(0, i - 1)], points[min(n - 1, i + 1)]
        t = c - a
        tangents.append(t.normalized() if t.length > 1e-9 else Vector((1, 0, 0)))
    ref = UP if abs(tangents[0].dot(UP)) < 0.9 else Vector((1, 0, 0))
    normal = tangents[0].cross(ref).normalized()
    out = []
    for t in tangents:
        normal = (normal - t * normal.dot(t))
        normal = normal.normalized() if normal.length > 1e-6 else t.cross(UP).normalized()
        out.append((t, normal, t.cross(normal)))
    return out


def tube(b, points, radius, sides=4, uv_scale=1.0, twist=0.0, radii=None):
    """A closed tube along a line (a wire, a garland's rope, a cane's hook): u goes once round, v along it every
    uv_scale metres. twist turns the cross-section along the way (degrees a metre: a twisted rope). radii: a radius
    for each point instead of one for all."""
    pts, uvs = [], []
    length = 0.0
    for i, (p, (t, n, bn)) in enumerate(zip(points, frames(points))):
        if i:
            length += (p - points[i - 1]).length
        r = radii[i] if radii else radius
        for k in range(sides):
            a = 2 * math.pi * k / sides + math.radians(twist * length)
            pts.append(p + (n * math.cos(a) + bn * math.sin(a)) * r)
            uvs.append((k / sides, length / uv_scale))
    faces, face_uvs = [], []
    for i in range(len(points) - 1):
        for k in range(sides):
            a, c = i * sides + k, i * sides + (k + 1) % sides
            faces.append((a, c, c + sides, a + sides))
            u1 = (k + 1) / sides
            face_uvs.append({a: uvs[a], c: (u1, uvs[c][1]), c + sides: (u1, uvs[c + sides][1]), a + sides: uvs[a + sides]})
    for ring in (0, len(points) - 1):
        ids = tuple(ring * sides + k for k in range(sides))
        faces.append(ids)
        face_uvs.append({k: (0.5, 0.5) for k in ids})
    return b.piece(pts, faces, face_uvs=face_uvs)


def tier(b, base, radius, height, points=12, ragged=0.18, droop=0.12, turn=0.0, uv_scale=1.6):
    """One tier of a fir: a cone from a ragged rim (bough tips that hang a little lower than the hollows between
    them) up to a point, closed underneath."""
    rim = []
    for k in range(2 * points):
        a = math.radians(turn) + math.pi * k / points
        r = radius if k % 2 == 0 else radius * (1.0 - ragged)
        dz = -droop if k % 2 == 0 else 0.0
        rim.append(base + Vector((math.cos(a) * r, math.sin(a) * r, dz)))
    apex = base + UP * height
    under = base + UP * min(0.25 * height, 0.4)
    pts = rim + [apex, under]
    n = len(rim)
    faces, face_uvs = [], []
    slant = math.hypot(radius, height) / uv_scale
    around = 2 * math.pi * radius / uv_scale
    for k in range(n):
        j = (k + 1) % n
        faces.append((k, j, n))
        face_uvs.append({k: (around * k / n, 0.0), j: (around * (k + 1) / n, 0.0), n: (around * (k + 0.5) / n, slant)})
        faces.append((j, k, n + 1))
        face_uvs.append({j: (around * (k + 1) / n, 0.3), k: (around * k / n, 0.3), n + 1: (around * (k + 0.5) / n, 0.0)})
    return b.piece(pts, faces, face_uvs=face_uvs)


def upright_box(b, base, across, depth_dir, size, scale=None):
    """An upright box from the middle of its base: size = (width along `across`, depth along `depth_dir`, height).
    UVs tile every `scale` metres, or show the whole picture once on each face (scale None)."""
    w, d, h = size
    return b.box(base + UP * (h / 2), across, depth_dir, UP, w / 2, d / 2, h / 2, scale)


def slab(b, eave_l, eave_r, ridge_l, ridge_r, thickness, u_scale=2.0):
    """A roof slab whose underside runs from its eave edge (eave_l..eave_r) up to the ridge (ridge_l..ridge_r),
    `thickness` thick upwards. UVs for christmas_Hut_Roof.png: the top shows the snow (v 0.25 at the eave to 1 at
    the ridge, u every u_scale metres along it), the underside and the edges the boards (v under 0.24)."""
    top = [p + UP * thickness for p in (eave_l, eave_r, ridge_r, ridge_l)]
    pts = [eave_l, eave_r, ridge_r, ridge_l] + top
    u = (eave_r - eave_l).length / u_scale
    boards = lambda ids: {i: uv for i, uv in zip(ids, ((0.0, 0.02), (u, 0.02), (u, 0.22), (0.0, 0.22)))}
    faces = [(0, 1, 2, 3), (4, 5, 6, 7), (0, 1, 5, 4), (3, 2, 6, 7), (0, 3, 7, 4), (1, 2, 6, 5)]
    face_uvs = [boards((0, 1, 2, 3)), {4: (0.0, 0.25), 5: (u, 0.25), 6: (u, 1.0), 7: (0.0, 1.0)},
                boards((0, 1, 5, 4)), boards((3, 2, 6, 7)), boards((0, 3, 7, 4)), boards((1, 2, 6, 5))]
    return b.piece(pts, faces, face_uvs=face_uvs)


def prism(b, outline, axis, thickness, uv_scale=1.5):
    """A flat piece (a gable wall) from an outline of points in one plane, `thickness` thick along `axis`
    (centred on the outline). UVs planar, every uv_scale metres."""
    half = axis.normalized() * (thickness / 2)
    n = len(outline)
    pts = [p - half for p in outline] + [p + half for p in outline]
    faces = [tuple(range(n)), tuple(range(n, 2 * n))] + [(k, (k + 1) % n, n + (k + 1) % n, n + k) for k in range(n)]
    side = axis.cross(UP).normalized()
    return b.piece(pts, faces, lambda face, co: (co.dot(side) / uv_scale, co.z / uv_scale))


def sagging(points, sag, step=0.15):
    """Points along a string hung between the given points: each span droops `sag` metres in its middle (a
    parabola). About `step` apart."""
    out = []
    for i in range(len(points) - 1):
        a, c = Vector(points[i]), Vector(points[i + 1])
        n = max(2, int(math.ceil((c - a).length / step)))
        for j in range(0 if i == 0 else 1, n + 1):
            t = j / n
            out.append(a + (c - a) * t - UP * (sag * 4 * t * (1 - t)))
    return out


def loops(a, c, sag, loop=1.0, step=0.17):
    """Points along a string hung in shallow loops (about `loop` metres each, `sag` deep) from a to c."""
    a, c = Vector(a), Vector(c)
    length = (c - a).length
    count = max(1, int(round(length / loop)))
    per = max(4, int(round(length / count / step)))
    out = []
    for k in range(count * per + 1):
        s = k / (count * per)
        f = (s * count) % 1.0
        out.append(a + (c - a) * s - UP * (sag * 4 * f * (1 - f)))
    return out


def along(points, spacing, start=None):
    """Spots every `spacing` metres along a line of points (the first `start` metres in, half a spacing by
    default): [(position, direction)]."""
    spots = []
    gone = 0.0
    want = spacing / 2 if start is None else start
    for a, c in zip(points, points[1:]):
        span = (c - a).length
        while span > 1e-9 and want <= gone + span:
            t = (want - gone) / span
            spots.append((a + (c - a) * t, (c - a).normalized()))
            want += spacing
        gone += span
    return spots
