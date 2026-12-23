# Makes a stone block (the rune altar) from a concept picture that shows it from the front, the side and above: the
# front's outline gives its width at every height, the side's its depth, so its cornice and foot stand out on all
# four sides; the front's carving becomes a relief (Stone._relief), on the back too; the bowls on top are real hollows.
# Its space: x across, y up from the ground, z out of the front; metres.
import math
import os

import mathutils
import numpy as np
from mathutils.geometry import delaunay_2d_cdt

import _img as im
from _stone import ATLAS, MARGIN, Mesh, Stone

WORN = 0.012   # the edges' wear: where two faces meet, both stand back by this
FOOT = 0.1     # how far it goes on under the ground (no more: on an upper floor it showed through the ceiling below)


class Face(Stone):
    """One view of the block: its paint, its outline, its relief."""
    rim = 0.0
    edge = 0

    def __init__(self, pic, box, rows, ppm, panel=None, ground=(), lowered=0.03, raised=0.035, speck=1.6):
        x0, y0, x1, y1 = box
        self.rows, self.ppm, self.speck = rows, ppm, speck
        k = rows / (y1 - y0)
        self.W = int(round((x1 - x0) * k))
        self.paint = im.resize(pic[y0:y1, x0:x1], rows, self.W)
        self._outline(pic, box)
        to = lambda p: ((p[0] - x0) * k, (p[1] - y0) * k)
        panel = [to(p) for p in panel] if panel else [(-9, -9), (-8, -9), (-8, -8)]
        self._relief(panel, [to(p) for p in ground], lowered, raised)


class Block:
    def __init__(self, name, picture, front, side, top, panel, ground, bowl, bowls, height=1.1, ppm=400):
        """front, side, top: the three views' boxes in the picture; bowl: the drawn one, its middle and its rim's outer
        and inner radius (x, y, outer, inner), in the picture; bowls: where it's wanted, (x, y, outer) each (one for
        each stone that can be chosen at the altar)."""
        self.name, self.height, self.ppm = name, height, ppm
        pic = self._bowls(im.load(picture), bowl, bowls)
        rows = int(round(height * ppm))
        self.front = Face(pic, front, rows, ppm, panel, ground)
        self.side = Face(pic, side, rows, ppm)
        k = (front[3] - front[1]) / rows                      # picture pixels per atlas pixel, the same in all views
        self.top = Face(pic, top, int(round((top[3] - top[1]) / k)), ppm)
        self.bowls = [((x - top[0]) / k, (y - top[1]) / k, r / k, r * bowl[3] / bowl[2] / k) for x, y, r in bowls]
        self._shape()
        L, R = self.at(self.L, self.levels[0]), self.at(self.R, self.levels[0])
        print("BOWLS at x", [round(L + (b[0] - 3) / (self.top.W - 6) * (R - L), 3) for b in self.bowls], "inner radius", round(self.bowls[0][3] / ppm, 3))

    @staticmethod
    def _bowls(pic, bowl, bowls):
        """The top view with its one drawn bowl taken out and set down again where the bowls are wanted."""
        bx, by, ro, ri = bowl
        pic = pic.copy()
        yy, xx = np.mgrid[0:pic.shape[0], 0:pic.shape[1]].astype(np.float32)
        gone = np.hypot(xx - bx, yy - by) < ro + 9
        x0, x1, y0, y1 = int(bx - ro - 60), int(bx + ro + 60), int(by - ro - 1), int(by + ro + 2)
        was = pic.copy()
        area, hole = pic[y0:y1, x0:x1].copy(), gone[y0:y1, x0:x1]
        known = (~hole).astype(np.float32)
        out, have = np.zeros_like(area), np.zeros_like(known)
        for r in (3, 8, 20, 50, 90):
            w = im.blur(known, r)
            c = im.blur(area * known[:, :, None], r) / np.maximum(w, 1e-6)[:, :, None]
            take = (have == 0) & (w > 0.03)
            out[take], have[take] = c[take], 1
        pic[y0:y1, x0:x1] = np.where(hole[:, :, None], out, area)
        for x, y, r in bowls:
            q = np.hypot(xx - x, yy - y)
            k = ro / r
            put = im.sample(was, by + (yy - y) * k, bx + (xx - x) * k)
            edge = np.clip((r + 2.5 - q) / 1.5, 0, 1)[:, :, None]
            pic = pic * (1 - edge) + put * edge
        return pic.astype(np.float32)

    # ---- its width and depth at each height ----

    def _shape(self):
        F, S, P = self.front, self.side, self.ppm
        self.L = (F.left - F.W / 2) / P
        self.R = (F.right - F.W / 2) / P
        self.D = (S.right - S.left) / 2 / P
        full = (self.R - self.L) > 0.97 * np.median(self.R[F.top + 8:F.top + 40] - self.L[F.top + 8:F.top + 40])
        self.t0 = int(np.argmax(full))                        # the row where the flat top is
        n = F.rows
        keep = {self.t0, n - 1}
        def split(v, a, b):
            if b - a < 3:
                return
            line = v[a] + (v[b] - v[a]) * np.arange(b - a + 1) / (b - a)
            d = np.abs(v[a:b + 1] - line)
            i = int(np.argmax(d))
            if d[i] > 0.005:
                keep.add(a + i)
                split(v, a, a + i)
                split(v, a + i, b)
        for v in (self.L, self.R, self.D):
            split(v, self.t0, n - 1)
        rows = sorted(keep)
        out = [rows[0]]
        for r in rows[1:]:
            if r - out[-1] < 3 and r != n - 1:
                continue
            steps = max(1, int(round((r - out[-1]) / 60)))
            out += [out[-1] + (r - out[-1]) * i / steps for i in range(1, steps + 1)]
        self.levels = out
        self.xs = [i / 10 for i in range(1, 10)]              # where the top's long and short edges have points
        self.zs = [i / 5 for i in range(1, 5)]

    def at(self, v, row):
        return float(np.interp(row, np.arange(len(v)), v))

    def Y(self, row):
        return (self.front.rows - row) / self.ppm

    def lean(self, v, row):
        """The way a wall looks up or down at a height: from how its outline moves there."""
        a, b = max(self.t0, row - 4), min(self.front.rows - 1, row + 4)
        return max(-1.4, min(1.4, (self.at(v, b) - self.at(v, a)) * self.ppm / max(b - a, 1)))

    # ---- the walls ----

    def _wall(self, mesh, face, lo, hi, out, place, uv0):
        """One wall. lo, hi: its edges at a row; out: how far it stands out at a row; place(a, y, o): the point in
        the block's space; a is across the wall."""
        soft = im.blur(face.h, 1)
        P, W = self.ppm, face.W
        col = lambda a: a * P + W / 2
        pts, ring = [], []
        def add(c, r):
            pts.append(mathutils.Vector((c, r)))
            return len(pts) - 1
        rows = self.levels
        left = [add(col(lo(r) + WORN), r) for r in rows]
        right = [add(col(hi(r) - WORN), r) for r in rows]
        t, b = rows[0], rows[-1]
        cuts = self.xs if face is self.front else self.zs
        across = lambda r, k: col(lo(r) + WORN + (hi(r) - lo(r) - 2 * WORN) * k)
        up = [add(across(t, k), t) for k in cuts]
        down = [add(across(b, k), b) for k in cuts]
        ring = left + down + right[::-1] + up[::-1]
        edge = set(ring)
        taken = {}
        def put(c, r, room):
            kx, ky = int(c // 8), int(r // 8)
            for i in range(kx - 1, kx + 2):
                for j in range(ky - 1, ky + 2):
                    for (cc, rr) in taken.get((i, j), ()):
                        if abs(cc - c) < room and abs(rr - r) < room:
                            return
            taken.setdefault((kx, ky), []).append((c, r))
            add(c, r)
        for i in ring:
            taken.setdefault((int(pts[i].x // 8), int(pts[i].y // 8)), []).append((pts[i].x, pts[i].y))
        # each level a line of its own from edge to edge, so a cornice's step is one clean fold
        # (not across the carving, whose own steps they would cut into)
        lines = []
        carved = np.nonzero((face.h < -0.02).sum(1) > face.W * 0.2)[0] if face is self.front else []
        carved = (carved[0] - 6, carved[-1] + 6) if len(carved) else (0, 0)
        for k, r in enumerate(rows[1:-1], 1):
            if carved[0] < r < carved[1]:
                continue
            a, z = col(lo(r)), col(hi(r))
            n = max(2, int((z - a) / 34))
            run = [left[k]]
            for i in range(1, n):
                run.append(add(a + (z - a) * i / n, r))
                taken.setdefault((int(pts[-1].x // 8), int(r // 8)), []).append((pts[-1].x, r))
            lines += zip(run, run[1:] + [right[k]])
        if face is self.front:
            inner = im.shrink(face.mask, 8)
            for level, room in ((-1.0, 4), (2.5, 4), (7.0, 7)):
                for r, c in np.argwhere((np.abs(face.step - level) < 0.75) & inner):
                    if t + 4 < r < b - 4 and (face.figure_near[r, c]):
                        put(float(c), float(r), room)
        cons = [(ring[i], ring[(i + 1) % len(ring)]) for i in range(len(ring))] + lines
        got = delaunay_2d_cdt(pts, cons, [], 1, 1e-4)
        base, V, orig = len(mesh.v), got[0], got[3]
        for i, v in enumerate(V):
            is_edge = any(o in edge for o in orig[i])
            r, c = v.y, v.x
            o = out(r) + (-WORN if is_edge else float(im.sample(soft, np.array([r]), np.array([c]))[0]))
            y = self.Y(r) - (WORN if r <= t + 0.01 else 0)
            s = self.lean(self.D if face is self.front else self.R, r)
            mesh.v.append(place((c - W / 2) / P, y, o))
            nrm = mathutils.Vector(place(0, s, 1)) - mathutils.Vector(place(0, 0, 0))
            mesh.n.append(tuple(nrm.normalized()))
            mesh.uv.append(((uv0[0] + c) / ATLAS, 1 - (uv0[1] + r) / ATLAS))
        for f in got[2]:
            self._tri(mesh, [base + i for i in f])
        # down into the ground: the lowest row again, its paint turned over
        low = left[-1:] + down + right[-1:]
        first = None
        for i in low:
            c = pts[i].x
            o = out(b) - WORN
            for dy, rr in ((0, b - 2), (-FOOT, b - 2 - FOOT * P)):
                mesh.v.append(place((c - W / 2) / P, self.Y(b) + dy, o))
                mesh.n.append(tuple((mathutils.Vector(place(0, 0, 1)) - mathutils.Vector(place(0, 0, 0))).normalized()))
                mesh.uv.append(((uv0[0] + c) / ATLAS, 1 - (uv0[1] + rr) / ATLAS))
            j = len(mesh.v) - 2
            if first is not None:
                self._tri(mesh, [first, first + 1, j + 1])
                self._tri(mesh, [first, j + 1, j])
            first = j

    def _tri(self, mesh, f):
        """A triangle, turned to face the way its corners' light says."""
        a, b, c = (mathutils.Vector(mesh.v[i]) for i in f)
        n = (b - a).cross(c - a)
        if n.length < 1e-10:
            return
        light = sum((mathutils.Vector(mesh.n[i]) for i in f), mathutils.Vector())
        mesh.f.append(tuple(f) if n.dot(light) > 0 else (f[0], f[2], f[1]))

    # ---- the top, with its bowl ----

    def _top(self, mesh, uv0):
        T, P, t = self.top, self.ppm, self.levels[0]
        L, R, D = self.at(self.L, t), self.at(self.R, t), self.at(self.D, t)
        H = self.Y(t)
        # paint pixels from the block's own place (the top view's width is the front's)
        def px(x, z):
            return (x - L) / (R - L) * (T.W - 6) + 3, (D - z) / (2 * D) * (T.rows - 6) + 3
        def back(c, r):
            return L + (c - 3) / (T.W - 6) * (R - L), D - (r - 3) / (T.rows - 6) * 2 * D
        def y(c, r):
            bx, by, ro, ri = min(self.bowls, key=lambda b: math.hypot(c - b[0], r - b[1]))
            q = math.hypot(c - bx, r - by)
            if q < ri:
                k = q / ri
                return H + 0.012 - 0.125 * (1 - k ** 2.6)
            if q < ro + 1:
                return H + 0.014
            return H + float(im.sample(self.flat, np.array([r]), np.array([c]))[0])
        self.flat = im.blur(T.h, 1) * 0.6
        pts, ring = [], []
        xs = [L + WORN + (R - L - 2 * WORN) * k for k in [0] + self.xs + [1]]
        zs = [-D + WORN + (2 * D - 2 * WORN) * k for k in self.zs]
        for x in xs: ring.append((x, D - WORN))
        for z in reversed(zs): ring.append((R - WORN, z))
        for x in reversed(xs): ring.append((x, -D + WORN))
        for z in zs: ring.append((L + WORN, z))
        V = [mathutils.Vector(p) for p in ring]
        n = len(V)
        inset = 0.022
        for x, z in ring:
            V.append(mathutils.Vector((min(max(x, L + inset + WORN), R - inset - WORN), min(max(z, -D + inset + WORN), D - inset - WORN))))
        for bx, by, ro, ri in self.bowls:
            for q, m in ((ro + 5, 36), (ro, 36), (ri, 36), (ri * 0.9, 36), (ri * 0.72, 24), (ri * 0.45, 14), (0, 1)):
                for i in range(m):
                    a = 2 * math.pi * i / m
                    V.append(mathutils.Vector(back(bx + q * math.cos(a), by + q * math.sin(a))))
        got = delaunay_2d_cdt(V, [(i, (i + 1) % n) for i in range(n)], [], 1, 1e-5)
        base = len(mesh.v)
        for i, v in enumerate(got[0]):
            c, r = px(v.x, v.y)
            e = any(o < n for o in got[3][i])
            mesh.v.append((v.x, H - WORN if e else y(c, r), v.y))
            nrm = mathutils.Vector((0, 1, 0))
            bx, by, ro, ri = min(self.bowls, key=lambda b: math.hypot(c - b[0], r - b[1]))
            if math.hypot(c - bx, r - by) < ri * 0.99:        # the hollow leans in
                k = math.hypot(c - bx, r - by) / ri
                slope = 0.125 * 2.6 * k ** 1.6 / (ri / P)
                a = math.atan2(r - by, c - bx)
                nrm = mathutils.Vector((-math.cos(a) * slope, 1, math.sin(a) * slope)).normalized()
            mesh.n.append(tuple(nrm))
            mesh.uv.append(((uv0[0] + c) / ATLAS, 1 - (uv0[1] + r) / ATLAS))
        for f in got[2]:
            self._tri(mesh, [base + i for i in f])

    def build(self):
        F, S, T = self.front, self.side, self.top
        F.figure_near = im.grow(F.figure, 4) | (np.abs(F.step) < 4)
        self.uf = (MARGIN, MARGIN)
        self.us = (MARGIN + F.W + MARGIN, MARGIN)
        self.ut = (MARGIN, MARGIN + F.rows + MARGIN)
        assert self.us[0] + S.W <= ATLAS and self.ut[1] + T.rows <= ATLAS, "the atlas is too small"
        m = Mesh()
        L, R, D = (lambda r: self.at(self.L, r)), (lambda r: self.at(self.R, r)), (lambda r: self.at(self.D, r))
        self._wall(m, F, L, R, D, lambda a, y, o: (a, y, o), self.uf)
        self._wall(m, F, L, R, D, lambda a, y, o: (a, y, -o), self.uf)
        minus = lambda r: -D(r)
        self._wall(m, S, minus, D, R, lambda a, y, o: (o, y, a), self.us)
        self._wall(m, S, minus, D, lambda r: -L(r), lambda a, y, o: (-o, y, a), self.us)
        self._top(m, self.ut)
        self.mesh = m
        b = Mesh()
        w, d, h = max(self.R.max(), -self.L.min()), self.D.max(), self.height
        b.v = [(x, y, z) for x in (-w, w) for y in (-FOOT, h) for z in (-d, d)]
        b.f = [(0, 1, 3), (0, 3, 2), (4, 6, 7), (4, 7, 5), (0, 4, 5), (0, 5, 1), (2, 3, 7), (2, 7, 6), (0, 2, 6), (0, 6, 4), (1, 5, 7), (1, 7, 3)]
        self.collider = b

    # ---- the pictures ----

    def textures(self, folder):
        F, S, T = self.front, self.side, self.top
        for i, face in enumerate((F, S, T)):
            face.name = self.name
            face.paint = face.weather(face.paint, i)
        base = np.zeros((ATLAS, ATLAS, 3), np.float32) + F.paint[-40:-10].mean((0, 1))
        full = np.zeros((ATLAS, ATLAS), np.float32)
        cut = np.zeros((ATLAS, ATLAS), bool)
        for face, (u, v) in ((F, self.uf), (S, self.us), (T, self.ut)):
            h, w = face.paint.shape[:2]
            p = np.pad(face.paint, ((MARGIN // 2,) * 2, (MARGIN // 2,) * 2, (0, 0)), mode="edge")
            y0, x0 = v - MARGIN // 2, u - MARGIN // 2
            p = p[:ATLAS - y0, :ATLAS - x0]
            base[y0:y0 + p.shape[0], x0:x0 + p.shape[1]] = p
            hh = face.h.copy()
            if face is T:
                yy, xx = np.mgrid[0:h, 0:w]
                inner = np.zeros(hh.shape, bool)
                for b in self.bowls:
                    inner |= np.hypot(xx - b[0], yy - b[1]) < b[3]
                hh = np.where(inner, 0.3 * hh, 0.6 * hh)
            full[v:v + h, u:u + w] = hh
            cut[v:v + h, [u, u + w - 1]] = True
            cut[[v, v + h - 1], u:u + w] = True
        im.save(os.path.join(folder, self.name + "_tex.png"), base)
        gx, gy = np.zeros_like(full), np.zeros_like(full)
        gx[:, 1:-1] = (full[:, 2:] - full[:, :-2]) * 0.5 * self.ppm
        gy[1:-1] = (full[2:] - full[:-2]) * 0.5 * self.ppm
        near = im.grow(cut, 1.5)
        for g in (gx, gy):
            g[:] = 0.8 * np.tanh(g / 0.8)
            g[near] = 0
        nz = 1 / np.sqrt(1 + gx * gx + gy * gy)
        im.save(os.path.join(folder, self.name + "_bump.png"), np.stack([-gx * nz, gy * nz, nz], 2) * 0.5 + 0.5)

    views = {
        "front": ((0, -2.6, 1.3), (0, 0, 0.55), 42, (50, 0, 35)),
        "side": ((2.0, -1.8, 1.7), (0, 0, 0.55), 42, (50, 0, 35)),
        "close": ((0.25, -1.25, 0.95), (0.05, 0, 0.6), 50, (50, 0, 35)),
        "low_sun": ((-1.9, -1.9, 1.2), (0, 0, 0.55), 42, (78, 0, 70)),
        "back": ((0.4, -0.9, 1.9), (0, 0, 1.0), 50, (50, 0, 35)),      # (down into the bowl)
        "edge": ((2.7, 0.1, 1.1), (0, 0, 0.55), 40, (50, 0, 60)),
    }
