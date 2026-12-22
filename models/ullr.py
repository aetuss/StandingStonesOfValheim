# Ullr's stone: the archer on his skis. (blender --background --factory-startup --python ullr.py -- <folder> [nolook | views])
import math
import os
import sys

here = os.path.dirname(os.path.abspath(__file__))
sys.path.insert(0, here)
import _stone

_stone.Stone.frame = 14
stone = _stone.Stone(
    "ullr", os.path.join(here, "art", "ullr.png"), face=(46, 112, 818, 1040),
    side_picture=os.path.join(here, "art", "freyr.png"), side=(907, 74, 1072, 684),
    height=3.3, thick=(0.86, 0.58), strips=1, side_w=150, speck=2.4, seed=13, corner=7.0,
    # (its upper edge follows the ring around the rune's place)
    panel=[(431.5 + 179 * math.cos(a), 398 + 179 * math.sin(a)) for a in [math.radians(148.5 - i * 117 / 24) for i in range(25)]] + [
           (668, 607), (685, 921), (174, 921), (196, 607)],
    ground=[(330, 590), (300, 560), (520, 610), (640, 760), (640, 600), (215, 620), (340, 690), (200, 740), (570, 640), (520, 730), (560, 720), (620, 900), (200, 900), (420, 830), (500, 640), (400, 600)])
_stone.main(stone)