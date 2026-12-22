# Sigyn's stone: she holds the bowl under the snake. (blender --background --factory-startup --python sigyn.py -- <folder> [nolook | views])
import math
import os
import sys

here = os.path.dirname(os.path.abspath(__file__))
sys.path.insert(0, here)
import _stone

# (from the enlargement of the carving)
p = lambda x, y: (200 + x / 2.143, 480 + y / 2.143)
_stone.Stone.frame = 14
_stone.Stone.tone = 0.40   # (burnt: a paler one turned to gold in the sun)
stone = _stone.Stone(
    "sigyn", os.path.join(here, "art", "sigyn.png"), face=(102, 91, 728, 1176),
    side_picture=os.path.join(here, "art", "odin.png"), side=(777, 67, 924, 815),
    height=4.1, thick=(0.76, 0.46), horns=True, speck=2.4, seed=47, corner=4.5, side_w=170, gain=1.2, pale_side=True,
    # (its upper edge follows the ring around the rune's place)
    panel=[(416 + 145.8 * math.cos(a), 409 + 145.8 * math.sin(a)) for a in [math.radians(145.4 - i * (145.4 - 34.6) / 24) for i in range(25)]] + [
           (606, 574), (621, 1031), (209, 1031), (229, 574)],
    ground=[p(200, 400), p(620, 300), p(250, 350), p(350, 340), p(100, 450), p(100, 700), p(200, 600), p(150, 900), p(80, 800), p(600, 600), p(750, 500), p(820, 450), p(700, 800), p(550, 900), p(850, 700), p(500, 700), p(850, 850), p(500, 1060), p(200, 980), p(420, 540), p(400, 420), p(700, 650), p(780, 620), p(560, 1000), p(60, 600), p(180, 500), p(330, 170), p(480, 180), p(180, 1100), p(850, 950), p(620, 760), p(70, 950), p(800, 780), p(650, 900), p(120, 600), p(870, 1000), p(520, 260), p(130, 1000)])
_stone.main(stone)