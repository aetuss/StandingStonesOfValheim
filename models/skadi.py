# Skadi's stone: the huntress and her wolf under the peaks. (blender --background --factory-startup --python skadi.py -- <folder> [nolook | views])
import os
import sys

here = os.path.dirname(os.path.abspath(__file__))
sys.path.insert(0, here)
import _stone

_stone.Stone.frame = 14
stone = _stone.Stone(
    "skadi", os.path.join(here, "art", "skadi.png"), face=(107, 90, 649, 1263),
    side_picture=os.path.join(here, "art", "hel.png"), side=(785, 59, 901, 812),
    height=4.4, thick=(0.68, 0.46), speck=2.4, seed=25, corner=4.5, pale_side=True,
    middle=[(380, 700), (360, 720), (400, 720), (330, 740), (440, 740), (500, 740), (270, 750), (470, 820), (430, 850), (500, 860), (250, 790), (245, 880), (340, 765), (385, 830), (390, 920), (255, 970), (510, 910), (515, 1000), (250, 1030), (400, 780), (300, 720), (480, 760)],
    # (its upper edge follows the rim around the rune's place)
    panel=[(285, 529), (320, 574), (347, 595), (378, 615), (410, 597), (440, 567), (470, 531), (518, 597), (524, 800), (529, 1104), (225, 1104), (232, 800), (234, 597)],
    ground=[(270, 610), (480, 610), (300, 670), (460, 680), (380, 632), (250, 680), (505, 680)])
_stone.main(stone)