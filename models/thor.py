# Thor's stone: Mjolnir and the serpent coiled around it. The first of the broad-shouldered stones of the plains. (blender --background --factory-startup --python thor.py -- <folder> [nolook | views])
import math
import os
import sys

here = os.path.dirname(os.path.abspath(__file__))
sys.path.insert(0, here)
import _stone

# (from the 3x enlargement of the carving, whose corner is (270, 300) in the picture)
p = lambda x, y: (270 + x / 3, 300 + y / 3)
_stone.Stone.frame = 14
stone = _stone.Stone(
    "thor", os.path.join(here, "art", "thor.png"), face=(189, 84, 607, 782),
    side_picture=os.path.join(here, "art", "thor.png"), side=(776, 85, 920, 782),
    height=3.7, thick=(0.74, 0.48), speck=2.4, seed=31, corner=4.5, side_w=170,
    # (its upper edge follows the ring around the rune's place)
    panel=[(398.5 + 103 * math.cos(a), 257 + 103 * math.sin(a)) for a in [math.radians(154 - i * (154 - 24) / 24) for i in range(25)]] + [
           p(668, 100), p(722, 1155), p(45, 1155), p(105, 100)],
    ground=[p(655, 110), p(640, 90), p(650, 150), p(120, 60), p(660, 240), p(150, 200), p(620, 200), p(290, 480), p(260, 460), p(480, 440), p(120, 650), p(690, 900), p(305, 740), p(490, 900), p(255, 950), p(150, 1110), p(600, 1120), p(480, 650), p(80, 900), p(250, 880), p(620, 790), p(330, 200), p(100, 420), p(640, 480), p(330, 580), p(560, 470), p(170, 620), p(660, 1050)])
_stone.main(stone)