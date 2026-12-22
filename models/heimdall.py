# Heimdall's stone: the watchman blows his horn on the rainbow bridge. (blender --background --factory-startup --python heimdall.py -- <folder> [nolook | views])
import os
import sys

here = os.path.dirname(os.path.abspath(__file__))
sys.path.insert(0, here)
import _stone

_stone.Stone.frame = 14
stone = _stone.Stone(
    "heimdall", os.path.join(here, "art", "heimdall.png"), face=(107, 90, 649, 1263),
    side_picture=os.path.join(here, "art", "hel.png"), side=(785, 59, 901, 812),
    height=4.4, thick=(0.68, 0.46), speck=2.4, seed=27, corner=4.5, pale_side=True,
    # (its upper edge follows the rim around the rune's place)
    panel=[(285, 529), (320, 574), (347, 595), (378, 615), (410, 597), (440, 567), (470, 531), (518, 597), (524, 800), (529, 1104), (225, 1104), (232, 800), (234, 597)],
    ground=[(260, 680), (350, 640), (480, 610), (500, 850), (250, 850), (260, 960), (450, 880), (480, 1060), (330, 600), (430, 610), (245, 780), (510, 720), (420, 800), (300, 700), (380, 640), (440, 1080), (360, 900), (440, 700)])
_stone.main(stone)