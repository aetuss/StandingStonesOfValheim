# Freyja's stone: her chariot and its two great cats. (blender --background --factory-startup --python freyja.py -- <folder> [nolook | views])
import math
import os
import sys

here = os.path.dirname(os.path.abspath(__file__))
sys.path.insert(0, here)
import _stone

# (from the enlargement of the carving)
p = lambda x, y: (200 + x / 2.143, 480 + y / 2.143)
_stone.Stone.frame = 14
stone = _stone.Stone(
    "freyja", os.path.join(here, "art", "freyja.png"), face=(99, 91, 733, 1177),
    side_picture=os.path.join(here, "art", "odin.png"), side=(777, 67, 924, 815),
    height=4.1, thick=(0.76, 0.46), horns=True, speck=2.4, seed=43, corner=4.5, side_w=170, gain=1.35,
    middle=[p(500, 1140), p(700, 1160), p(100, 1130), p(250, 1160), p(850, 1130), p(350, 1165), p(60, 1165), p(600, 1160)],
    # (its upper edge follows the ring around the rune's place)
    panel=[(416 + 145.8 * math.cos(a), 409 + 145.8 * math.sin(a)) for a in [math.radians(145.4 - i * (145.4 - 34.6) / 24) for i in range(25)]] + [
           (606, 574), (621, 1031), (209, 1031), (229, 574)],
    ground=[p(250, 180), p(100, 300), p(80, 400), p(600, 200), p(720, 400), p(800, 300), p(850, 500), p(650, 620), p(500, 600), p(470, 540), p(400, 500), p(450, 700), p(870, 700), p(50, 600), p(60, 250), p(350, 100), p(380, 300), p(820, 150), p(730, 620), p(860, 900), p(200, 100), p(700, 80), p(40, 800), p(100, 800), p(490, 1000), p(870, 1000), p(430, 640), p(540, 740), p(760, 700), p(140, 480), p(660, 560), p(210, 60), p(30, 1040)])
_stone.main(stone)