# Eir's stone: healing herbs in two hands. (blender --background --factory-startup --python eir.py -- <folder> [nolook | views])
import math
import os
import sys

here = os.path.dirname(os.path.abspath(__file__))
sys.path.insert(0, here)
import _stone

_stone.Stone.frame = 14
stone = _stone.Stone(
    "eir", os.path.join(here, "art", "eir.png"), face=(46, 112, 818, 1040),
    side_picture=os.path.join(here, "art", "freyr.png"), side=(907, 74, 1072, 684),
    height=3.3, thick=(0.86, 0.58), strips=1, side_w=150, speck=2.4, seed=17, corner=7.0,
    # (its upper edge follows the ring around the rune's place)
    panel=[(431.5 + 179 * math.cos(a), 398 + 179 * math.sin(a)) for a in [math.radians(148.5 - i * 117 / 24) for i in range(25)]] + [
           (668, 607), (685, 921), (174, 921), (196, 607)],
    ground=[(290, 560), (570, 560), (230, 780), (630, 850), (220, 880), (400, 760), (460, 900), (640, 720), (390, 850), (480, 830), (330, 700), (530, 700), (520, 560), (340, 560), (280, 740), (580, 730), (390, 640), (480, 660), (330, 800), (530, 800)])
_stone.main(stone)