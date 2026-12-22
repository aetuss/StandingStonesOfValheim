# Vidarr's stone: he tears the wolf's jaws apart. (blender --background --factory-startup --python vidarr.py -- <folder> [nolook | views])
import math
import os
import sys

here = os.path.dirname(os.path.abspath(__file__))
sys.path.insert(0, here)
import _stone

# (from the 2.353x enlargement of the carving, whose corner is (240, 500) in the picture)
p = lambda x, y: (240 + x / 2.353, 500 + y / 2.353)
_stone.Stone.frame = 14
stone = _stone.Stone(
    "vidarr", os.path.join(here, "art", "vidarr.png"), face=(108, 122, 723, 1130),
    side_picture=os.path.join(here, "art", "thor.png"), side=(776, 85, 920, 782),
    height=3.7, thick=(0.74, 0.48), speck=2.4, seed=37, corner=4.5, side_w=170, pale_side=True,
    # (its upper edge follows the ring around the rune's place)
    panel=[(416 + 149 * math.cos(a), 371 + 149 * math.sin(a)) for a in [math.radians(153 - i * (153 - 27) / 24) for i in range(25)]] + [
           p(729, 70), p(789, 1155), p(39, 1155), p(96, 70)],
    ground=[p(715, 115), p(700, 60), p(690, 85), p(722, 140), p(100, 110), p(120, 150), p(600, 150), p(180, 280), p(250, 150), p(140, 620), p(100, 700), p(400, 620), p(380, 560), p(370, 680), p(420, 800), p(260, 950), p(300, 1000), p(220, 900), p(740, 700), p(745, 900), p(740, 1080), p(100, 900), p(80, 1000), p(720, 330), p(280, 920), p(440, 700), p(700, 250), p(460, 880), p(100, 400), p(230, 1080)])
_stone.main(stone)