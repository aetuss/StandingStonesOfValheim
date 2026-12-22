# Hel's stone: half a fair face, half a skull. The first of the tall, pointed stones of the swamps and mountains. (blender --background --factory-startup --python hel.py -- <folder> [nolook | views])
import os
import sys

here = os.path.dirname(os.path.abspath(__file__))
sys.path.insert(0, here)
import _stone

_stone.Stone.frame = 14
stone = _stone.Stone(
    "hel", os.path.join(here, "art", "hel.png"), face=(213, 58, 562, 812),
    side_picture=os.path.join(here, "art", "hel.png"), side=(785, 59, 901, 812),
    height=4.4, thick=(0.68, 0.46), speck=2.4, seed=21, corner=4.5, clear=[(328, 356, 13)],
    # (its upper edge follows the rim around the rune's place)
    panel=[(327, 342), (350, 367), (366, 382), (388, 396), (410, 383), (428, 365), (447, 342), (478, 380), (480, 440), (488, 706), (287, 706), (296, 440), (295, 382)],
    ground=[(330, 362), (445, 362), (312, 410), (465, 425), (300, 480), (478, 490), (298, 560), (482, 560), (370, 408), (410, 408), (296, 600), (484, 610)])
_stone.main(stone)