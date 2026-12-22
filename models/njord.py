# Njord's stone: his ship under full sail, a fish below. (blender --background --factory-startup --python njord.py -- <folder> [nolook | views])
import os
import sys

here = os.path.dirname(os.path.abspath(__file__))
sys.path.insert(0, here)
import _stone

stone = _stone.Stone(
    "njord", os.path.join(here, "art", "njord.png"), face=(128, 118, 695, 1131),
    side_picture=os.path.join(here, "art", "tyr.png"), side=(777, 90, 905, 772),
    panel=[(298, 478), (527, 478), (571, 560), (601, 989), (219, 989), (250, 556)],
    ground=[(330, 560), (320, 510), (560, 580), (275, 640), (270, 900), (560, 900), (400, 980), (250, 760), (540, 610), (365, 700), (480, 520), (400, 890)], seed=9)
_stone.main(stone)