# Mimir's stone: the wise head in its well, under a root of the world tree. (blender --background --factory-startup --python mimir.py -- <folder> [nolook | views])
import os
import sys

here = os.path.dirname(os.path.abspath(__file__))
sys.path.insert(0, here)
import _stone

_stone.Stone.frame = 14
stone = _stone.Stone(
    "mimir", os.path.join(here, "art", "mimir.png"), face=(117, 88, 640, 1265),
    side_picture=os.path.join(here, "art", "hel.png"), side=(785, 59, 901, 812),
    height=4.4, thick=(0.68, 0.46), speck=2.4, seed=23, corner=4.5,
    # (its upper edge follows the rim around the rune's place)
    panel=[(287, 521), (320, 560), (347, 584), (378, 605), (410, 582), (437, 557), (468, 522), (512, 584), (520, 800), (528, 1104), (228, 1104), (238, 800), (239, 587)],
    ground=[(284, 551), (281, 581), (329, 592), (272, 638), (392, 616), (494, 605), (488, 584), (464, 560), (488, 644), (302, 554), (257, 629), (380, 677), (255, 800), (500, 800), (260, 700), (490, 720), (250, 900), (510, 900), (290, 850), (470, 850), (450, 680)])
_stone.main(stone)