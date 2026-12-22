# Idun's stone: she picks the apples of youth. (blender --background --factory-startup --python idun.py -- <folder> [nolook | views])
import math
import os
import sys

here = os.path.dirname(os.path.abspath(__file__))
sys.path.insert(0, here)
import _stone

_stone.Stone.frame = 14
stone = _stone.Stone(
    "idun", os.path.join(here, "art", "idun.png"), face=(46, 112, 818, 1040),
    side_picture=os.path.join(here, "art", "freyr.png"), side=(907, 74, 1072, 684),
    height=3.3, thick=(0.86, 0.58), strips=1, side_w=150, speck=2.4, seed=15, corner=7.0,
    # (its upper edge follows the ring around the rune's place)
    panel=[(431.5 + 179 * math.cos(a), 398 + 179 * math.sin(a)) for a in [math.radians(148.5 - i * 117 / 24) for i in range(25)]] + [
           (668, 607), (685, 921), (174, 921), (196, 607)],
    ground=[(290, 540), (570, 540), (230, 800), (360, 850), (650, 850), (460, 700), (210, 650), (655, 620), (420, 590), (500, 810), (390, 820), (330, 800), (540, 800), (430, 690), (560, 870), (300, 780)])
_stone.main(stone)