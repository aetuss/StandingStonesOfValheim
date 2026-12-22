# Bragi's stone: he plays by the fire, a tired traveller listens. (blender --background --factory-startup --python bragi.py -- <folder> [nolook | views])
import os
import sys

here = os.path.dirname(os.path.abspath(__file__))
sys.path.insert(0, here)
import _stone

stone = _stone.Stone(
    "bragi", os.path.join(here, "art", "bragi.png"), face=(128, 118, 695, 1131),
    side_picture=os.path.join(here, "art", "tyr.png"), side=(777, 90, 905, 772),
    panel=[(298, 478), (527, 478), (571, 560), (601, 989), (219, 989), (250, 556)],
    ground=[(400, 540), (270, 580), (400, 650), (555, 600), (240, 700), (385, 870), (590, 720), (240, 860), (360, 960)], seed=5)
_stone.main(stone)