# Baldr's stone: the sleeping sun, and the mistletoe that was forgotten. (blender --background --factory-startup --python baldr.py -- <folder> [nolook | views])
import math
import os
import sys

here = os.path.dirname(os.path.abspath(__file__))
sys.path.insert(0, here)
import _stone

_stone.Stone.frame = 14
stone = _stone.Stone(
    "baldr", os.path.join(here, "art", "baldr.png"), face=(110, 120, 721, 1129),
    side_picture=os.path.join(here, "art", "thor.png"), side=(776, 85, 920, 782),
    height=3.7, thick=(0.74, 0.48), speck=2.4, seed=33, corner=4.5, side_w=170,
    # (its upper edge follows the ring around the rune's place)
    panel=[(416 + 150 * math.cos(a), 372 + 150 * math.sin(a)) for a in [math.radians(153 - i * (153 - 27) / 24) for i in range(25)]] + [
           (549, 460), (582, 991), (250, 991), (283, 460)],
    ground=[(262, 700), (259, 760), (262, 800), (275, 700), (542, 470), (290, 470), (536, 500), (575, 940), (300, 530), (530, 530), (290, 600), (268, 740), (565, 740), (300, 800), (380, 545), (450, 545), (270, 860), (565, 830), (380, 860), (450, 850), (300, 980), (380, 960), (460, 970), (560, 960), (330, 870), (400, 890), (440, 880), (540, 800), (290, 640), (545, 640), (270, 940)])
_stone.main(stone)