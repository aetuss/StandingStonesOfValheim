# Frigg's stone: she spins the clouds. (blender --background --factory-startup --python frigg.py -- <folder> [nolook | views])
import os
import sys

here = os.path.dirname(os.path.abspath(__file__))
sys.path.insert(0, here)
import _stone

stone = _stone.Stone(
    "frigg", os.path.join(here, "art", "frigg.png"), face=(128, 118, 695, 1131),
    side_picture=os.path.join(here, "art", "tyr.png"), side=(777, 90, 905, 772),
    panel=[(298, 478), (527, 478), (571, 560), (601, 989), (219, 989), (250, 556)],
    ground=[(400, 620), (262, 650), (480, 800), (430, 920), (235, 900), (560, 900), (320, 510), (370, 560), (350, 860), (560, 720)], seed=7)
_stone.main(stone)