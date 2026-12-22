# Small picture tools on numpy alone (Blender's Python has no Pillow or scipy). Pictures are float arrays,
# rows from the top, 0..1, as the picture's own (sRGB) numbers.
import bpy
import numpy as np


def load(path):
    img = bpy.data.images.load(path, check_existing=False)
    img.colorspace_settings.name = "Non-Color"  # (the numbers as they are in the file)
    w, h = img.size
    px = np.empty(w * h * 4, dtype=np.float32)
    img.pixels.foreach_get(px)
    bpy.data.images.remove(img)
    return px.reshape(h, w, 4)[::-1, :, :3].copy()


def save(path, a):
    if a.ndim == 2:
        a = np.repeat(a[:, :, None], 3, axis=2)
    h, w = a.shape[:2]
    img = bpy.data.images.new("out", w, h, alpha=False)
    img.colorspace_settings.name = "Non-Color"
    px = np.ones((h, w, 4), dtype=np.float32)
    px[:, :, :3] = np.clip(a, 0, 1)
    img.pixels.foreach_set(px[::-1].ravel())
    img.filepath_raw = path
    img.file_format = "PNG"
    img.save()
    bpy.data.images.remove(img)


def grey(a):
    return a @ np.array([0.299, 0.587, 0.114], dtype=np.float32) if a.ndim == 3 else a


def blur(a, r):
    """Three box blurs, nearly a Gaussian of about r pixels; the edge repeated."""
    if r < 1:
        return a.copy()
    r = int(r)
    out = a.astype(np.float64)
    for _ in range(3):
        for axis in (0, 1):
            pad = [(0, 0)] * out.ndim
            pad[axis] = (r + 1, r)
            c = np.cumsum(np.pad(out, pad, mode="edge"), axis=axis)
            n = 2 * r + 1
            hi = np.take(c, range(n, c.shape[axis]), axis=axis)
            lo = np.take(c, range(0, c.shape[axis] - n), axis=axis)
            out = (hi - lo) / n
    return out.astype(np.float32)


def sample(a, y, x):
    """Bilinear, at float pixel positions."""
    h, w = a.shape[:2]
    y, x = np.clip(y, 0, h - 1.001), np.clip(x, 0, w - 1.001)
    y0, x0 = y.astype(int), x.astype(int)
    fy, fx = y - y0, x - x0
    if a.ndim == 3:
        fy, fx = fy[..., None], fx[..., None]
    return (a[y0, x0] * (1 - fy) + a[y0 + 1, x0] * fy) * (1 - fx) + (a[y0, x0 + 1] * (1 - fy) + a[y0 + 1, x0 + 1] * fy) * fx


def resize(a, h, w):
    """Sharp (cubic) up, averaged down."""
    H, W = a.shape[:2]
    if H > 2 * h:
        a = blur(a, max(1, H / h / 4))
    def cubic(a, n, axis):
        N = a.shape[axis]
        t = (np.arange(n) + 0.5) * N / n - 0.5
        i = np.floor(t).astype(int)
        f = (t - i).astype(np.float32)
        s = [1] * a.ndim
        s[axis] = n
        out = 0
        for k in range(-1, 3):
            d = np.abs(f - k)
            wgt = np.where(d <= 1, 1.5 * d**3 - 2.5 * d**2 + 1, np.where(d < 2, -0.5 * d**3 + 2.5 * d**2 - 4 * d + 2, 0))
            out = out + np.take(a, np.clip(i + k, 0, N - 1), axis=axis) * wgt.reshape(s)
        return out
    return cubic(cubic(a, h, 0), w, 1).astype(np.float32)


def flood(open_, seeds):
    """The part of open_ (True) reached from the seeds (a mask), 4 ways."""
    got = seeds & open_
    while True:
        n = got.copy()
        # whole runs at a time along each axis: a few passes instead of one per pixel
        for flip in (1, -1):
            for axis in (0, 1):
                a, o = (n, open_) if axis == 0 else (n.T, open_.T)
                a, o = a[::flip], o[::flip]
                b = a.copy()
                for i in range(1, b.shape[0]):
                    b[i] |= b[i - 1] & o[i]
                b = b[::flip]
                n = b if axis == 0 else b.T
        if (n == got).all():
            return got
        got = n.copy()


def grow(m, r):
    """The mask r pixels fatter (a round brush, near enough)."""
    return distance(~m) <= r


def shrink(m, r):
    return distance(m) > r


def distance(m):
    """How far each True pixel is from the nearest False one (chamfer, good to a few percent)."""
    big = 1e6
    d = np.where(m, big, 0.0)
    h, w = d.shape
    idx = np.arange(w)
    for _ in range(2):
        for rows in (range(1, h), range(h - 2, -1, -1)):
            step = -1 if rows.step == 1 else 1
            for y in rows:
                p = d[y + step]
                row = np.minimum(d[y], p + 1)
                row[1:] = np.minimum(row[1:], p[:-1] + 1.4142)
                row[:-1] = np.minimum(row[:-1], p[1:] + 1.4142)
                row = np.minimum.accumulate(row - idx) + idx
                row = (np.minimum.accumulate((row + idx)[::-1])[::-1]) - idx
                d[y] = row
    return d
