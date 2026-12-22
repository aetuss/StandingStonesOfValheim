# Freyr's stone: Gullinbursti, the golden boar, and ears of grain. The first of the Black Forest's stones, broad and
# round-shouldered. (blender --background --factory-startup --python freyr.py -- <folder> [nolook | views])
import math
import os
import sys

here = os.path.dirname(os.path.abspath(__file__))
sys.path.insert(0, here)
import _stone

# (from the 3x enlargement of the carving, whose corner is (230, 310) in the picture)
p = lambda x, y: (230 + x / 3, 310 + y / 3)
_stone.Stone.frame = 14
stone = _stone.Stone(
    "freyr", os.path.join(here, "art", "freyr.png"), face=(206, 73, 714, 684), side=(907, 74, 1072, 684),
    height=3.3, thick=(0.86, 0.58), strips=1, side_w=150, speck=2.4, seed=11,
    corner=7.0,
    # (its upper edge follows the ring around the rune's place)
    panel=[(460 + 120.5 * math.cos(a), 258 + 120.5 * math.sin(a)) for a in [math.radians(146.5 - i * 113 / 24) for i in range(25)]] + [
           p(1160, 238), p(1188, 868), p(1172, 884), p(188, 884), p(222, 240)],
    ground=[p(400, 120), p(700, 250), p(260, 260), p(1090, 330), p(1000, 180), p(210, 600), p(620, 800), p(400, 800), p(820, 820),
            p(1050, 780), p(500, 380), p(340, 400), p(1130, 560), p(720, 800), p(240, 820), p(470, 800), p(285, 540), p(250, 480)])
_stone.main(stone)