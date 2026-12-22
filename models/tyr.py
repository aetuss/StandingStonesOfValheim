# Tyr's stone: his hand in the wolf's jaws. (blender --background --factory-startup --python tyr.py -- <folder> [nolook | views])
import os
import sys

here = os.path.dirname(os.path.abspath(__file__))
sys.path.insert(0, here)
import _stone

# (from the 3x enlargement of the carving, whose corner is (200, 320) in the picture)
p = lambda x, y: (200 + x / 3, 320 + y / 3)
stone = _stone.Stone(
    "tyr", os.path.join(here, "art", "tyr.png"),
    face=(183, 81, 574, 780), side=(777, 90, 905, 772),
    panel=[p(300, 32), p(772, 32), p(868, 215), p(924, 1092), p(136, 1092), p(203, 210)],
    ground=[p(600, 100), p(190, 680), p(500, 700), p(335, 900), p(890, 400), p(500, 450), p(250, 200), p(540, 880), p(480, 1000)],
    rune=(322, 150, 432, 296), seed=3)
_stone.main(stone)
