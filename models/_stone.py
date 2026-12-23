# Makes a standing stone from its concept picture: the picture's outline becomes the slab's outline, the carving
# drawn on it becomes a real low relief (raised figures on a lowered ground), and the picture itself is its paint.
# Both faces carry the carving (the back one mirrored), so the god is known from either side.
#
# The stone's space here: x across the face, y up (0 = the ground, FOOT below it), z out of the front face; metres.
import math
import os
import random

import bpy
import mathutils
import numpy as np
from mathutils.geometry import delaunay_2d_cdt

import _img as im

ATLAS = 1024
ROWS = 1000            # the face's height in the atlas
MARGIN = 12
SIDE_W = 200           # each side strip's width in the atlas
FOOT = 0.5             # how far it goes on under the ground


def to_(p, box, rows):
    k = rows / (box[3] - box[1])
    return (p[0] - box[0]) * k, (p[1] - box[1]) * k


class Stone:
    """name, picture; face / side: (left, top, right, bottom) of the front and the side view in the picture, right
    at the stone's outline; panel: the lowered field's corners; ground: points on the lowered ground (one in each
    piece of it); rune: the box of the rune drawn in the picture, taken out of the paint (the mod draws its own)."""

    rows = ROWS
    rim = 0.05       # how much the outer edge is worn down
    middle = ()
    clear = ()
    edge = 26        # what stands wholly within this of the lowered field's edge is a piece of the frame's drawn line
    horns = False
    tone = 0.46      # its paint is made at least this light: in the game's shade a dark stone is a black shape
    frame = 7        # how near the lowered field's edge a thin mark is the frame's own drawn line (pixels)

    def __init__(self, name, picture, face, side, panel, ground, rune=None, side_picture=None, height=3.8,
                 lowered=0.05, raised=0.055, thick=(0.70, 0.46), seed=1, speck=5.0, strips=2, side_w=SIDE_W, corner=2.6, middle=(), pale_side=False, horns=False, gain=1.0, clear=()):
        # speck: marks thinner than twice this (pixels) aren't figures. strips, side_w: the side's paint, once for
        # each side or one for both, and its width in the atlas (a broad face leaves less room).
        self.name, self.height, self.thick = name, height, thick
        # corner: how far the outline may stray from the drawn one (pixels; more for one that's ragged with moss).
        # middle: points on what stands half way, behind the figures (mountains). pale_side: the side view is another
        # stone's: only its light and dark is taken, in this stone's own colour.
        self.speck, self.strips, self.side_w, self.corner = speck, strips, side_w, corner
        self.middle = [to_(p, face, self.rows) for p in middle]
        # horns: its top has two points with a dip between them. gain: its paint made lighter (a stone drawn nearly
        # black is a black shape in the game's shade).
        self.horns = horns
        # clear: (x, y, r) where something small was left standing on the lowered ground that isn't a figure.
        self.clear = [to_(p, face, self.rows) + (p[2] * self.rows / (face[3] - face[1]),) for p in clear]
        self.rand = random.Random(seed)
        pic = im.load(picture)
        x0, y0, x1, y1 = face
        self.W = int(round(self.rows * (x1 - x0) / (y1 - y0)))
        self.ppm = self.rows / height
        self.width = self.W / self.ppm
        k = self.rows / (y1 - y0)
        to = lambda p: ((p[0] - x0) * k, (p[1] - y0) * k)
        self.paint = im.resize(pic[y0:y1, x0:x1], self.rows, self.W)
        self._outline(pic, face)
        if gain != 1.0:
            self.paint = np.clip(self.paint * gain, 0, 0.92)
        if rune is not None:
            (a, b), (c, d) = to(rune[:2]), to(rune[2:])
            self._unpaint(int(a), int(b), int(c), int(d))
        self._relief([to(p) for p in panel], [to(p) for p in ground], lowered, raised)
        sp = pic if side_picture is None else im.load(side_picture)
        x0, y0, x1, y1 = side
        # The side view's broad lights are left out (they turned into pale blotches on the real side): this stone's own
        # plain colour, with only the drawing's cracks and chips, and its moss where the picture is this stone's.
        s = self._side_paint(sp, side)
        g = im.grey(s)
        own = self.paint[int(0.88 * self.rows):int(0.97 * self.rows), int(0.3 * self.W):int(0.7 * self.W)].mean((0, 1))
        fine = np.clip(g - im.blur(g, 14), -0.16, 0.05)
        out = own[None, None] * (1 + 1.1 * fine / max(float(g.mean()), 0.2))[:, :, None]
        if not pale_side:
            moss = im.blur(np.clip((s[:, :, 1] - np.maximum(s[:, :, 0], s[:, :, 2])) / 0.05, 0, 1), 2)[:, :, None]
            out = out * (1 - 0.8 * moss) + s * 0.8 * moss
        self.side = np.clip(out, 0, 1).astype(np.float32)

    def _side_paint(self, pic, box):
        """The side view's broad middle, each row stretched to the strip's width: without its drawn outline and the
        dark turned edges, which the model has for real."""
        x0, y0, x1, y1 = box
        area = pic[y0:y1, x0:x1]
        back = np.median(pic[2:12, 2:12].reshape(-1, 3), axis=0)
        solid = np.abs(area - back).max(2) > 0.055
        n = len(area)
        left, right = np.zeros(n), np.zeros(n)
        for y in range(n):
            xs = np.nonzero(solid[y])[0]
            left[y], right[y] = (xs[0], xs[-1]) if len(xs) > 20 else (left[y - 1], right[y - 1])
        w = right - left
        a, b = left + 0.13 * w, right - 0.27 * w
        a, b = im.blur(a[:, None], 6)[:, 0], im.blur(b[:, None], 6)[:, 0]
        t = (np.arange(self.rows) + 0.5) * n / self.rows - 0.5
        a, b = np.interp(t, np.arange(n), a), np.interp(t, np.arange(n), b)
        k = (np.arange(self.side_w) + 0.5) / self.side_w
        xx = a[:, None] + (b - a)[:, None] * k[None, :]
        return im.sample(area, np.repeat(t[:, None], self.side_w, 1), xx).astype(np.float32)

    # ---- the outline: each row's left and right edge ----

    def _outline(self, pic, face):
        x0, y0, x1, y1 = face
        back = np.median(pic[2:12, 2:12].reshape(-1, 3), axis=0)
        # the background reached from the picture's border; the stone is the rest
        m = 14
        area = pic[y0 - m:y1, x0 - m:x1 + m]
        plain = np.abs(area - back).max(2) < 0.055
        seeds = np.zeros_like(plain)
        seeds[0], seeds[:, 0], seeds[:, -1] = True, True, True
        out = im.flood(plain, seeds)
        solid = ~out[m:, m:-m]
        n = solid.shape[0]
        left, right = np.zeros(n), np.zeros(n)
        mid = solid.shape[1] // 2
        for y in range(n):
            xs = np.nonzero(solid[y])[0]
            if len(xs) == 0:
                left[y], right[y] = mid - 1, mid + 1
                continue
            if solid[y, mid] and not self.horns:          # the run through the middle: an icicle hanging clear of the edge isn't the stone
                gaps = np.nonzero(~solid[y])[0]
                left[y] = gaps[gaps < mid].max(initial=-1) + 1
                right[y] = gaps[gaps > mid].min(initial=solid.shape[1])
            else:
                left[y], right[y] = xs[0], xs[-1] + 1
        # (inside the drawn dark line around it; a stray pixel smoothed over)
        def calm(v):
            p = np.pad(v, 2, mode="edge")
            return np.median(np.stack([p[i:i + n] for i in range(5)]), axis=0)
        left, right = calm(left) + 2.4, calm(right) - 2.4
        t = (np.arange(self.rows) + 0.5) * n / self.rows - 0.5
        k = self.W / solid.shape[1]
        self.left = np.interp(t, np.arange(n), left) * k
        self.right = np.interp(t, np.arange(n), right) * k
        xx = np.arange(self.W)[None, :]
        self.mask = (xx >= self.left[:, None]) & (xx <= self.right[:, None])
        if self.horns:
            w = solid.shape[1]
            high = np.where(solid.any(0), solid.argmax(0), n).astype(np.float32)   # each column's first stone
            p = np.pad(high, 3, mode="edge")
            high = np.median(np.stack([p[i:i + w] for i in range(7)]), axis=0) + 2.4
            c = (np.arange(self.W) + 0.5) * w / self.W - 0.5
            self.high = np.interp(c, np.arange(w), high) * self.rows / n
            a = int(np.argmin(self.high[:self.W // 2]))
            b = self.W // 2 + int(np.argmin(self.high[self.W // 2:]))
            self.peaks = (a, a + int(np.argmax(self.high[a:b])), b)
            self.mask &= np.arange(self.rows)[:, None] >= self.high[None, :]
        top = int(np.argmax(self.right - self.left > 0.05 * self.W))
        self.top = top
        self.mask[:top] = False
        # the paint carried a little past the outline, so no background shows at the edges
        self._fill(~im.shrink(self.mask, 1.0))

    def _fill(self, hole):
        """Paints hole from what's around it: wide blurs first, finer ones over them."""
        known = (~hole).astype(np.float32)
        a = self.paint * known[:, :, None]
        out, have = np.zeros_like(a), np.zeros_like(known)
        for r in (2, 5, 12, 30, 80, 200):
            w = im.blur(known, r)
            c = im.blur(a, r) / np.maximum(w, 1e-6)[:, :, None]
            take = (have == 0) & (w > 0.02)
            out[take], have[take] = c[take], 1
        self.paint = np.where(hole[:, :, None], out, self.paint)

    def _unpaint(self, x0, y0, x1, y1):
        """The drawn rune out of the paint: its bluish glow and dark rim, filled from the stone around it, with the
        stone's own fine grain laid over so it isn't a smooth patch."""
        p = self.paint[y0:y1, x0:x1]
        blue = (p[:, :, 2] - p[:, :, 0]) > 0.02
        hole = np.zeros(self.mask.shape, bool)
        hole[y0:y1, x0:x1] = blue
        hole = im.grow(hole, 7)
        grain = self.paint - im.blur(self.paint, 6)
        self._fill(hole)
        # (from the plain foot of the stone, turned over and over to cover the head)
        rows = grain[int(0.90 * self.rows):int(0.97 * self.rows), int(0.2 * self.W):int(0.8 * self.W)]
        tile = np.concatenate([rows, rows[::-1]], 0)
        tile = np.concatenate([tile, tile[:, ::-1]], 1)
        reps = (self.rows // tile.shape[0] + 1, self.W // tile.shape[1] + 1, 1)
        tile = np.tile(tile, reps)[:self.rows, :self.W]
        self.paint = np.where(hole[:, :, None], self.paint + np.clip(tile, -0.05, 0.05), self.paint)

    # ---- the relief: how far each point of the face stands out ----

    def _relief(self, panel, ground, lowered, raised):
        H, W = self.rows, self.W
        g = im.grey(self.paint)
        yy, xx = np.mgrid[0:H, 0:W].astype(np.float32)
        inside = np.zeros((H, W), bool)                   # within the panel's corners, whatever its shape
        for (ax, ay), (bx, by) in zip(panel, panel[1:] + panel[:1]):
            if ay != by:
                inside ^= ((ay > yy) != (by > yy)) & (xx < (bx - ax) * (yy - ay) / (by - ay) + ax)
        dark = np.clip(im.blur(g, 10) - g, 0, None)       # drawn lines: darker than around them
        line = dark > 0.035
        seeds = np.zeros((H, W), bool)
        for x, y in ground:
            seeds[int(y) - 4:int(y) + 5, int(x) - 4:int(x) + 5] = True
        low = im.flood(inside & ~line, seeds)
        half = np.zeros((H, W), bool)
        if len(self.middle):
            seeds[:] = False
            for x, y in self.middle:
                seeds[int(y) - 4:int(y) + 5, int(x) - 4:int(x) + 5] = True
            half = im.flood(inside & ~line & ~low, seeds)
            near = im.grow(half, 3) & inside & ~low           # (its own thin lines with it)
            half |= near & ~im.grow(im.shrink(inside & ~low & ~half, self.speck), self.speck + 1)
        fall = low.copy()
        low = low | half
        # small things left standing in the lowered ground (a crack's line, a speck) aren't figures
        figure = im.grow(im.shrink(inside & ~low, self.speck), self.speck) & inside & ~low
        # the panel's own frame: what touches its edge and is only its line
        near_edge = im.distance(inside) < self.frame
        figure &= ~(near_edge & ~im.grow(im.shrink(figure, 9.0), 9.0))
        low = im.blur((inside & ~figure).astype(np.float32), 2) > 0.5   # (its edge without teeth)
        figure = inside & ~low & im.grow(figure, 3)
        if self.edge:
            whole = im.flood(figure, figure & (im.distance(inside) > self.edge))
            low, figure = low | (figure & ~whole), whole
        for x, y, r in self.clear:
            spot = (xx - x) ** 2 + (yy - y) ** 2 < r * r
            low, figure = low | (spot & inside), figure & ~spot
        self.figure = figure
        px = 1.0 / self.ppm
        h = np.zeros((H, W), np.float32)
        h[low] = -lowered
        if len(self.middle):
            half = im.blur((half & ~fall).astype(np.float32), 2)
            h = np.where(low, -lowered * (1 - 0.5 * np.clip(half * 1.6 - 0.3, 0, 1)), h).astype(np.float32)
        d = im.distance(figure) * px
        h = np.where(figure, -lowered + raised * (1 - np.exp(-d / 0.022)) + 0.012 * (1 - np.exp(-d / 0.09)), h)
        h = im.blur(h, 1)
        # the drawn lines cut in: folds, fur, the braid, cracks
        cut = np.clip(im.blur(dark, 1) / 0.12, 0, 1)
        h -= 0.007 * cut
        # soft light and dark of the paint, a hint of form
        form = im.blur(g, 5) - im.blur(g, 18)
        h += 0.012 * np.sign(form) * np.clip(np.abs(form) - 0.015, 0, 0.2)   # (not the paint's own mottling)
        # the outer edge worn round
        e = im.blur(im.distance(self.mask).astype(np.float32), 5) * px
        w = 0.055
        h -= self.rim * np.clip(1 - e / w, 0, 1) ** 2
        self.h = h
        # how far each point is from a step in the relief: under 0 on the lowered ground, over 0 on what stands up
        up = self.mask & ~low
        self.step = np.where(up, im.distance(up | ~self.mask), -im.distance(low))
        self.steps = [self.step]
        if len(self.middle):
            back = low & (half < 0.5)
            self.steps.append(np.where(back, -im.distance(back), np.where(low, im.distance(~back), 1e3)))

    # ---- the slab ----

    def half(self, y):
        """Half its thickness at height y (metres)."""
        t = min(max(y / self.height, 0), 1)
        return 0.5 * (self.thick[0] + (self.thick[1] - self.thick[0]) * t)

    def xy(self, col, row):
        return (col - self.W / 2) / self.ppm, (self.rows - row) / self.ppm

    def face_uv(self, col, row):
        return (MARGIN + col) / ATLAS, 1 - (MARGIN + row) / ATLAS

    def contour(self):
        """The outline as points (col, row), from the ground on the left, over the top, to the ground on the right:
        its real corners only."""
        if self.horns:
            a, dip, b = self.peaks
            pts = [(self.left[r], r) for r in range(self.rows - 1, int(self.high[a]) + 2, -1) if self.left[r] < a]
            first = len(pts)
            pts += [(c, self.high[c]) for c in range(a, b + 1)]
            pts += [(self.right[r], r) for r in range(int(self.high[b]) + 3, self.rows) if self.right[r] > b]
            corners = [0, first, first + dip - a, first + b - a, len(pts) - 1]
        else:
            pts = [(self.left[r], r) for r in range(self.rows - 1, self.top, -1)]
            pts += [(self.right[r], r) for r in range(self.top, self.rows)]
            corners = [0, len(pts) // 2, len(pts) - 1]
        pts = np.array(pts, dtype=np.float64)
        keep = set(corners)
        def split(a, b):
            if b - a < 2:
                return
            p, q = pts[a], pts[b]
            n = np.array([-(q - p)[1], (q - p)[0]])
            n = n / max(np.hypot(*n), 1e-6)
            d = np.abs((pts[a + 1:b] - p) @ n)
            i = int(np.argmax(d))
            if d[i] > self.corner:
                i += a + 1
                keep.add(i)
                split(a, i)
                split(i, b)
        for a, b in zip(corners, corners[1:]):
            split(a, b)
        # long straight runs get points between, for the chips
        idx, out = sorted(keep), []
        for a, b in zip(idx, idx[1:]):
            n = max(1, int(round(np.hypot(*(pts[b] - pts[a])) / 60)))
            out += [tuple(pts[a] + (pts[b] - pts[a]) * i / n) for i in range(n)]
        out.append(tuple(pts[-1]))
        return out

    def build(self, fine=6, coarse=34):
        edge = self.contour()
        # (folds and lines are the bump picture's work; the shape itself is the figures and the edges)
        soft = im.blur(self.h, 1)
        inner = im.shrink(self.mask, 7)
        pts = [mathutils.Vector(p) for p in edge]
        n = len(pts)
        # rows of points along each step in the relief: at its foot, on its shoulder and further in, so its edge
        # runs as it was drawn instead of in teeth
        taken = np.zeros(self.mask.shape, bool)
        def put(r, c, room):
            r0, c0 = int(round(r)), int(round(c))
            if taken[max(0, r0 - room):r0 + room + 1, max(0, c0 - room):c0 + room + 1].any():
                return
            taken[r0, c0] = True
            pts.append(mathutils.Vector((c, r)))
        for step in self.steps:
            for level, room in ((-1.0, 4), (3.0, 4), (9.0, 7)):
                for r, c in np.argwhere((np.abs(step - level) < 0.75) & inner):
                    put(r, c, room)
        for r in range(fine, self.rows - 2, fine):
            for c in range(fine // 2 if (r // fine) % 2 else fine, self.W, fine):
                if inner[r, c] and (r // fine) % (coarse // fine) == 0 and (c // fine) % (coarse // fine) == 0:
                    put(r, c, 8)
        got = delaunay_2d_cdt(pts, [(i, (i + 1) % n) for i in range(n)], [], 1, 1e-4)
        verts, tris = got[0], [t for t in got[2] if len(t) == 3]
        cols = np.array([v.x for v in verts])
        rows = np.array([v.y for v in verts])
        hs = im.sample(soft, rows, cols)
        X, Y = (cols - self.W / 2) / self.ppm, (self.rows - rows) / self.ppm
        Z = np.array([self.half(y) for y in Y]) + hs
        mesh = Mesh()
        slope = 0.5 * (self.thick[0] - self.thick[1]) / self.height
        nf = np.array([0, slope, 1.0]) / math.hypot(slope, 1)
        for side in (1, -1):
            base = len(mesh.v)
            for i in range(len(verts)):
                mesh.v.append((X[i], Y[i], side * Z[i]))
                mesh.n.append((0, nf[1], side * nf[2]))
                mesh.uv.append(self.face_uv(cols[i], rows[i]))
            for t in tris:
                a, b, c = t
                area = (X[b] - X[a]) * (Y[c] - Y[a]) - (X[c] - X[a]) * (Y[b] - Y[a])
                if (area > 0) != (side > 0):
                    b, c = c, b
                mesh.f.append((base + a, base + b, base + c))
        self._sides(mesh, edge)
        self._foot(mesh, edge)
        self.mesh = mesh
        self.collider = self._collider(edge)
        return mesh

    def _sides(self, mesh, edge):
        """The slab's thickness, hand cut: each stretch of the outline in facets between the two faces."""
        E = [self.xy(c, r) for c, r in edge]
        soft = im.blur(self.h, 1)                          # (as the faces have it, so they meet)
        e_h = [float(im.sample(soft, np.array([r]), np.array([c]))[0]) for c, r in edge]
        rows = []
        cuts = (-1.0, -0.42, 0.30, 1.0)
        n = len(E)
        lengths = [0.0]
        for a, b in zip(E, E[1:]):
            lengths.append(lengths[-1] + math.dist(a, b))
        apex = max(range(n), key=lambda i: E[i][1])
        # (how far it's cut in or out changes slowly along the stone: each point its own way made a crumple of triangles)
        knots = [[self.rand.uniform(-0.01, 0.035) for _ in range(int(lengths[-1] / 0.9) + 3)] for _ in cuts]
        def worn(j, at):
            k = at / 0.9
            i, f = int(k), k - int(k)
            f = f * f * (3 - 2 * f)
            return knots[j][i] * (1 - f) + knots[j][i + 1] * f
        for i, (x, y) in enumerate(E):
            a, b = E[max(0, i - 1)], E[min(n - 1, i + 1)]
            tx, ty = b[0] - a[0], b[1] - a[1]
            l = math.hypot(tx, ty) or 1
            nx, ny = -ty / l, tx / l                       # out of the stone (the outline runs left, up, over, down)
            z = self.half(y) + e_h[i]
            row = []
            for j, c in enumerate(cuts):
                push = 0.0 if j in (0, 3) else worn(j, lengths[i])
                slide = 0.0
                row.append((x + nx * push, y + ny * push, z * (c + slide)))
            rows.append(row)
        # each point's light: the mean of the planes around it, so a plane turns into the next softly; where the outline
        # itself turns sharply (a shoulder, a chip) the edge stays an edge
        flat = {}
        for i in range(n - 1):
            for j in range(3):
                a, b, c, d = (mathutils.Vector(p) for p in (rows[i][j], rows[i][j + 1], rows[i + 1][j + 1], rows[i + 1][j]))
                nrm = (c - a).cross(d - b)
                out = mathutils.Vector((-(E[i + 1][1] - E[i][1]), E[i + 1][0] - E[i][0], 0))
                flat[i, j] = (nrm if nrm.dot(out) > 0 else -nrm).normalized()
        def soft_n(i, j, me):
            near = [flat[a, b] for a in (i - 1, i) for b in (j - 1, j) if (a, b) in flat and flat[a, b].dot(me) > 0.86]
            return tuple(sum(near, mathutils.Vector()).normalized()) if near else tuple(me)
        for i in range(n - 1):
            left = i < apex
            for j in range(3):
                q = [rows[i][j], rows[i][j + 1], rows[i + 1][j + 1], rows[i + 1][j]]
                def uv(ii, jj):
                    along = lengths[ii] / lengths[apex] if left else (lengths[-1] - lengths[ii]) / (lengths[-1] - lengths[apex])
                    u0 = MARGIN + self.W + MARGIN + (0 if left or self.strips == 1 else self.side_w + MARGIN)
                    across = (rows[ii][jj][2] / self.half(0) + 1) / 2
                    return ((u0 + 3 + across * (self.side_w - 6)) / ATLAS, 1 - (MARGIN + 3 + (1 - along) * (self.rows - 6)) / ATLAS)
                uvs = [uv(i, j), uv(i, j + 1), uv(i + 1, j + 1), uv(i + 1, j)]
                at = [(i, j), (i, j + 1), (i + 1, j + 1), (i + 1, j)]
                for tri in ((0, 1, 2), (0, 2, 3)):
                    p = [mathutils.Vector(q[k]) for k in tri]
                    nrm = (p[1] - p[0]).cross(p[2] - p[0])
                    if nrm.length < 1e-9:
                        continue
                    nrm.normalize()
                    mx = sum(v.x for v in p) / 3
                    out = mathutils.Vector((-(E[i + 1][1] - E[i][1]), E[i + 1][0] - E[i][0], 0))
                    order = tri
                    if nrm.dot(out) < 0:
                        nrm, order = -nrm, (tri[0], tri[2], tri[1])
                    b0 = len(mesh.v)
                    for k in order:
                        mesh.v.append(q[k])
                        mesh.n.append(soft_n(at[k][0], at[k][1], flat[i, j]))
                        mesh.uv.append(uvs[k])
                    mesh.f.append((b0, b0 + 1, b0 + 2))

    def _foot(self, mesh, edge):
        """It goes on into the ground, a little wider, so a slope never shows its end."""
        (xl, _), (xr, _) = self.xy(*edge[0]), self.xy(*edge[-1])
        z = self.half(0) + 0.0
        y0 = self.xy(*edge[0])[1]
        top = [(xl, y0, z), (xr, y0, z), (xr, y0, -z), (xl, y0, -z)]
        low = [(xl - 0.04, -FOOT, z + 0.03), (xr + 0.04, -FOOT, z + 0.03), (xr + 0.04, -FOOT, -z - 0.03), (xl - 0.04, -FOOT, -z - 0.03)]
        rise = int(FOOT * self.ppm)
        cl, cr = edge[0][0], edge[-1][0]
        su = MARGIN + self.W + MARGIN
        for i in range(4):
            j = (i + 1) % 4
            q = [top[i], low[i], low[j], top[j]]
            if i % 2 == 0:   # under a face: its lowest strip, turned over
                a, b = (cl, cr) if i == 0 else (cr, cl)
                uvs = [self.face_uv(a, self.rows - 2), self.face_uv(a, self.rows - 2 - rise), self.face_uv(b, self.rows - 2 - rise), self.face_uv(b, self.rows - 2)]
            else:
                f = lambda k, r: ((su + 3 + k * (self.side_w - 6)) / ATLAS, 1 - (MARGIN + r) / ATLAS)
                uvs = [f(0, self.rows - 4), f(0, self.rows - 4 - rise), f(1, self.rows - 4 - rise), f(1, self.rows - 4)]
            p = [mathutils.Vector(v) for v in q]
            nrm = (p[1] - p[0]).cross(p[2] - p[0]).normalized()
            b0 = len(mesh.v)
            for v, u in zip(q, uvs):
                mesh.v.append(v)
                mesh.n.append(tuple(nrm))
                mesh.uv.append(u)
            mesh.f += [(b0, b0 + 1, b0 + 2), (b0, b0 + 2, b0 + 3)]

    def _collider(self, edge):
        """The slab without its relief: the faces at the plain stone's height, so the rune sits on them."""
        E = [self.xy(c, r) for c, r in edge]
        simple = [E[0]]
        for p in E[1:-1]:
            if math.dist(p, simple[-1]) > 0.16:
                simple.append(p)
        simple.append(E[-1])
        simple = [(simple[0][0], -FOOT)] + simple + [(simple[-1][0], -FOOT)]
        m = Mesh()
        for x, y in simple:
            m.v += [(x, y, self.half(y)), (x, y, -self.half(y))]
        n = len(simple)
        flat = mathutils.geometry.tessellate_polygon([[mathutils.Vector((x, y, 0)) for x, y in simple]])
        for a, b, c in flat:
            ax, ay = simple[a]; bx, by = simple[b]; cx, cy = simple[c]
            if (bx - ax) * (cy - ay) - (cx - ax) * (by - ay) < 0:
                b, c = c, b
            m.f += [(2 * a, 2 * b, 2 * c), (2 * a + 1, 2 * c + 1, 2 * b + 1)]
        for i in range(n):
            j = (i + 1) % n
            # (the outline runs clockwise seen from the front)
            m.f += [(2 * i, 2 * j, 2 * j + 1), (2 * i, 2 * j + 1, 2 * i + 1)]
        return m

    # ---- the pictures ----

    def weather(self, paint, seed=0):
        """The drawing turned into stone. Drawn, its figures have dark lines around them and light painted on their
        edges, and it looked like a picture stuck on the slab: the game's own things have neither, their light is the
        game's. So the lines and the painted light are taken back (the relief and the bumps show the shape), colours
        that aren't stone or moss fade, and a coarse grain like the game's own rock goes over it all."""
        g = im.grey(paint)
        mean = float(np.median(g))
        wide = im.blur(g, 40)
        base = mean + (wide - mean) * 0.6
        d = g - wide
        dark, light = np.clip(-d, 0, None), np.clip(d, 0, None)
        new = base - 0.17 * np.tanh(dark * 0.55 / 0.17) + 0.07 * np.tanh(light * 0.6 / 0.07)
        new = np.clip(new * max(1.0, min(1.35, self.tone / mean)), 0.03, 0.95)
        # its colour: the stone's own, the drawn accents a third as strong; moss keeps most of its green
        own = np.median((paint / np.maximum(g, 0.05)[:, :, None]).reshape(-1, 3), axis=0)
        tint = (paint / np.maximum(g, 0.05)[:, :, None] - own) * np.clip(g / mean, 0, 1)[:, :, None] ** 2   # (a dark line has no colour to speak of)
        moss = np.clip((tint[:, :, 1] - np.maximum(tint[:, :, 0], tint[:, :, 2])) / 0.08, 0, 1)
        out = new[:, :, None] * (own + tint * (0.35 + 0.45 * moss)[:, :, None])
        # the grain: square specks like the game's own low pictures have, and broader mottling
        rs = np.random.RandomState(100 + seed + sum(map(ord, self.name)))
        h, w = g.shape
        def cells(size, soft):
            n = rs.uniform(-1, 1, (h // size + 2, w // size + 2)).astype(np.float32)
            n = np.repeat(np.repeat(n, size, 0), size, 1)[:h, :w]
            return im.blur(n, soft) if soft else n
        grain = 0.045 * cells(3, 0) + 0.045 * cells(6, 1) + 0.10 * cells(26, 9) + 0.10 * cells(70, 24)
        return np.clip(out * (1 + grain)[:, :, None], 0, 1).astype(np.float32)

    def textures(self, folder):
        self.paint, self.side = self.weather(self.paint), self.weather(self.side, 1)
        base = np.zeros((ATLAS, ATLAS, 3), np.float32) + self.paint[-60:-20, self.W // 3:self.W * 2 // 3].mean((0, 1))
        W = self.W
        face = self.paint
        # the face past its own frame, so the smaller copies the game draws far away don't bleed
        base[MARGIN:MARGIN + self.rows, MARGIN:MARGIN + W] = face
        base[MARGIN:MARGIN + self.rows, :MARGIN] = face[:, :1]
        base[MARGIN:MARGIN + self.rows, MARGIN + W:MARGIN + W + MARGIN // 2] = face[:, -1:]
        for i, s in enumerate((self.side, self.side[:, ::-1])[:self.strips]):
            u = MARGIN + W + MARGIN + i * (self.side_w + MARGIN)
            base[MARGIN:MARGIN + self.rows, u:u + self.side_w] = s
        base[:MARGIN], base[MARGIN + self.rows:] = base[MARGIN], base[MARGIN + self.rows - 1]
        im.save(os.path.join(folder, self.name + "_tex.png"), base)
        # the relief's slopes, for the game's light
        full = np.zeros((ATLAS, ATLAS), np.float32)
        full[MARGIN:MARGIN + self.rows, MARGIN:MARGIN + W] = self.h
        side_h = 0.05 * (im.blur(im.grey(self.side), 1) - im.blur(im.grey(self.side), 20))
        for i, s in enumerate((side_h, side_h[:, ::-1])[:self.strips]):
            u = MARGIN + W + MARGIN + i * (self.side_w + MARGIN)
            full[MARGIN:MARGIN + self.rows, u:u + self.side_w] = s
        gx = np.zeros_like(full); gy = np.zeros_like(full)
        gx[:, 1:-1] = (full[:, 2:] - full[:, :-2]) * 0.5 * self.ppm
        gy[1:-1] = (full[2:] - full[:-2]) * 0.5 * self.ppm
        for g in (gx, gy):
            g[:] = 0.8 * np.tanh(g / 0.8)      # (steeper, a carved edge caught the sun even on the shaded side, and ran in ink-blue in it)
            g[:, [MARGIN - 1, MARGIN, MARGIN + W - 1, MARGIN + W]] = 0
        nz = 1 / np.sqrt(1 + gx * gx + gy * gy)
        im.save(os.path.join(folder, self.name + "_bump.png"), np.stack([-gx * nz, gy * nz, nz], 2) * 0.5 + 0.5)


class Mesh:
    def __init__(self):
        self.v, self.n, self.uv, self.f = [], [], [], []


def to_blender(mesh, name):
    """Into Blender's space (z up, the front face looking along -y)."""
    me = bpy.data.meshes.new(name)
    me.from_pydata([(x, -z, y) for x, y, z in mesh.v], [], mesh.f)
    if mesh.uv:
        layer = me.uv_layers.new(name="UVMap")
        for loop in me.loops:
            layer.data[loop.index].uv = mesh.uv[loop.vertex_index]
    if mesh.n:
        me.shade_smooth()
        me.normals_split_custom_set_from_vertices([(x, -z, y) for x, y, z in mesh.n])
    me.update()
    ob = bpy.data.objects.new(name, me)
    bpy.context.scene.collection.objects.link(ob)
    return ob


def check(stone):
    """What went wrong before the game shows it: holes, turned faces, thin or flung-out parts."""
    said = []
    m = stone.mesh
    v = np.array(m.v)
    f = np.array(m.f)
    a, b, c = v[f[:, 0]], v[f[:, 1]], v[f[:, 2]]
    volume = np.einsum("ij,ij->i", a, np.cross(b, c)).sum() / 6
    if volume <= 0:
        said.append("inside out")
    n = np.cross(b - a, c - a)
    turned = (np.einsum("ij,ij->i", n, np.array(m.n)[f[:, 0]]) < 0) & (np.linalg.norm(n, axis=1) > 1e-7)
    if turned.any():
        said.append("%d faces turned away from their light" % turned.sum())
    # open edges: every edge, by place, must have two faces (the foot's underside is left open, below ground)
    key = np.round(v * 2000).astype(int)
    edges = {}
    for t in f:
        for i in range(3):
            p, q = tuple(key[t[i]]), tuple(key[t[(i + 1) % 3]])
            if p == q:
                continue
            e = (min(p, q), max(p, q))
            edges[e] = edges.get(e, 0) + 1
    low = 2000 * 0.02
    open_ = [e for e, k in edges.items() if k == 1 and max(e[0][1], e[1][1]) > low]
    if open_:
        said.append("%d open edges above the ground, first at %s" % (len(open_), [round(x / 2000, 2) for x in open_[0][0]]))
    size = v.max(0) - v.min(0)
    print("STONE %s: %d verts, %d tris, size %s, volume %.2f, collider %d tris; %s" % (
        stone.name, len(v), len(f), np.round(size, 2), volume, len(stone.collider.f), "; ".join(said) if said else "OK"))
    return said


def preview(stone, folder, only=None, size=(620, 820), samples=16):
    """Pictures from a player's places, in plain daylight and at a low sun."""
    scene = bpy.context.scene
    ob = bpy.data.objects[stone.name]
    mat = bpy.data.materials.new("paint")
    mat.use_nodes = True
    t = mat.node_tree
    shader = next(n for n in t.nodes if n.type == "BSDF_PRINCIPLED")
    shader.inputs["Roughness"].default_value = 0.9
    pic = t.nodes.new("ShaderNodeTexImage")
    pic.image = bpy.data.images.load(os.path.join(folder, stone.name + "_tex.png"))
    bump = t.nodes.new("ShaderNodeTexImage")
    bump.image = bpy.data.images.load(os.path.join(folder, stone.name + "_bump.png"))
    bump.image.colorspace_settings.name = "Non-Color"
    nm = t.nodes.new("ShaderNodeNormalMap")
    t.links.new(pic.outputs[0], shader.inputs["Base Color"])
    nm.inputs["Strength"].default_value = 1.4   # (as the mod sets it)
    t.links.new(bump.outputs[0], nm.inputs["Color"])
    t.links.new(nm.outputs[0], shader.inputs["Normal"])
    ob.data.materials.clear()
    ob.data.materials.append(mat)
    bpy.ops.mesh.primitive_plane_add(size=60)
    ground = bpy.context.object
    gm = bpy.data.materials.new("ground")
    gm.use_nodes = True
    next(n for n in gm.node_tree.nodes if n.type == "BSDF_PRINCIPLED").inputs["Base Color"].default_value = (0.09, 0.12, 0.04, 1)
    ground.data.materials.append(gm)
    world = scene.world or bpy.data.worlds.new("w")
    scene.world = world
    world.use_nodes = True
    world.node_tree.nodes["Background"].inputs[0].default_value = (0.55, 0.68, 0.85, 1)
    world.node_tree.nodes["Background"].inputs[1].default_value = 0.7
    sun = bpy.data.objects.new("sun", bpy.data.lights.new("sun", "SUN"))
    sun.data.energy = 3.0
    sun.data.angle = 0.02
    scene.collection.objects.link(sun)
    cam = bpy.data.objects.new("cam", bpy.data.cameras.new("cam"))
    scene.collection.objects.link(cam)
    scene.camera = cam
    cam.data.lens_unit = "FOV"
    scene.render.engine = "CYCLES"
    scene.cycles.samples = samples
    scene.cycles.use_denoising = True
    scene.cycles.max_bounces = 3
    scene.view_settings.view_transform = "Standard"
    scene.render.resolution_x, scene.render.resolution_y = size
    views = getattr(stone, "views", None) or {
        "front": ((0, -6.2, 1.8), (0, 0, 1.85), 40, (50, 0, 35)),
        "side": ((5.6, -3.0, 1.9), (0, 0, 1.85), 40, (50, 0, 35)),
        "close": ((0.5, -1.9, 1.7), (0.0, 0, 1.5), 55, (50, 0, 35)),
        "low_sun": ((-3.0, -5.0, 1.7), (0, 0, 1.85), 42, (78, 0, 70)),
        "back": ((1.5, 6.0, 1.8), (0, 0, 1.85), 40, (50, 0, 35)),
        "edge": ((6.0, 0.2, 1.8), (0, 0, 1.85), 40, (50, 0, 60)),
    }
    for name, (at, to, fov, turn) in views.items():
        if only and name not in only:
            continue
        cam.location = at
        cam.rotation_euler = (mathutils.Vector(to) - mathutils.Vector(at)).to_track_quat("-Z", "Y").to_euler()
        cam.data.angle = math.radians(fov)
        sun.rotation_euler = [math.radians(a) for a in turn]
        scene.render.filepath = os.path.join(folder, "%s_view_%s.png" % (stone.name, name))
        bpy.ops.render.render(write_still=True)
    for o in (ground, sun, cam):
        bpy.data.objects.remove(o)


def sheet(stone, folder, names=("front", "side", "low_sun", "close", "back", "edge")):
    pics = [im.load(os.path.join(folder, "%s_view_%s.png" % (stone.name, n))) for n in names]
    im.save(os.path.join(folder, stone.name + "_sheet.png"), np.concatenate([np.concatenate(pics[:3], 1), np.concatenate(pics[3:], 1)], 0))


def make(stone, folder, look=True):
    os.makedirs(folder, exist_ok=True)
    for o in list(bpy.data.objects):
        bpy.data.objects.remove(o)
    stone.build()
    stone.textures(folder)
    said = check(stone)
    ob = to_blender(stone.mesh, stone.name)
    hull = to_blender(stone.collider, stone.name + "_hull")
    bpy.ops.object.select_all(action="DESELECT")
    for o in (ob, hull):
        o.select_set(True)
    bpy.ops.export_scene.fbx(filepath=os.path.join(folder, stone.name + ".fbx"), use_selection=True, object_types={"MESH"},
                             apply_unit_scale=True, apply_scale_options="FBX_SCALE_UNITS", bake_space_transform=True,
                             axis_forward="-Z", axis_up="Y", mesh_smooth_type="OFF", use_tspace=False, add_leaf_bones=False)
    if look:   # True, or the names of the views to draw (several Blenders can share the work)
        bpy.data.objects.remove(hull)
        preview(stone, folder, None if look is True else look)
        if look is True:
            sheet(stone, folder)
    return said


def main(stone):
    """<script>.py -- <folder> [nolook | view view ...]"""
    import sys
    args = sys.argv[sys.argv.index("--") + 1:]
    make(stone, args[0], look=False if "nolook" in args else (args[1:] or True))
