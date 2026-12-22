# Loki's stone: his smile between two snakes. Burnt stone of the Ashlands. (blender --background --factory-startup --python loki.py -- <folder> [nolook | views])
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
    "loki", os.path.join(here, "art", "loki.png"), face=(103, 91, 729, 1176),
    side_picture=os.path.join(here, "art", "odin.png"), side=(777, 67, 924, 815),
    height=4.1, thick=(0.76, 0.46), horns=True, speck=2.4, seed=45, corner=4.5, side_w=170, gain=1.2, pale_side=True,
    # (its upper edge follows the ring around the rune's place)
    panel=[(416 + 145.8 * math.cos(a), 409 + 145.8 * math.sin(a)) for a in [math.radians(145.4 - i * (145.4 - 34.6) / 24) for i in range(25)]] + [
           (606, 574), (621, 1031), (209, 1031), (229, 574)],
    ground=[p(460, 200), p(460, 270), p(220, 270), p(700, 270), p(330, 320), p(600, 320), p(70, 250), p(860, 250), p(65, 500), p(885, 500), p(335, 450), p(590, 450), p(320, 640), p(610, 640), p(210, 540), p(710, 540), p(60, 800), p(880, 800), p(230, 800), p(700, 800), p(250, 920), p(680, 910), p(470, 910), p(420, 1000), p(180, 1010), p(740, 1010), p(60, 1100), p(870, 1100), p(230, 1040), p(690, 1040), p(210, 60), p(710, 60), p(460, 1070), p(530, 1000), p(330, 1100), p(590, 1100), p(100, 660), p(820, 660), p(380, 330), p(150, 130), p(780, 130)])
_stone.main(stone)