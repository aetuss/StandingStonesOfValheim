# Hermod's stone: he rides Sleipnir over the bridge to Hel's gate. (blender --background --factory-startup --python hermod.py -- <folder> [nolook | views])
import math
import os
import sys

here = os.path.dirname(os.path.abspath(__file__))
sys.path.insert(0, here)
import _stone

# (from the 2.143x enlargement of the carving, whose corner is (220, 480) in the picture)
p = lambda x, y: (220 + x / 2.143, 480 + y / 2.143)
_stone.Stone.frame = 14
stone = _stone.Stone(
    "hermod", os.path.join(here, "art", "hermod.png"), face=(83, 75, 749, 1177),
    side_picture=os.path.join(here, "art", "thor.png"), side=(776, 85, 920, 782),
    height=3.7, thick=(0.74, 0.48), speck=2.4, seed=35, corner=4.5, side_w=170,
    middle=[p(400, 1000), p(370, 1060), p(370, 1130), p(520, 1120), p(270, 1110), p(470, 1060), p(330, 1140), p(600, 1140), p(180, 1140), p(420, 1100), p(440, 1030), p(560, 1090)],
    # (its upper edge follows the ring around the rune's place)
    panel=[(417 + 161 * math.cos(a), 349 + 161 * math.sin(a)) for a in [math.radians(157 - i * (157 - 26) / 24) for i in range(25)]] + [
           p(728, 80), p(810, 1165), p(45, 1165), p(105, 80)],
    ground=[p(715, 100), p(700, 60), p(712, 150), p(115, 60), p(90, 400), p(200, 120), p(600, 120), p(100, 400), p(150, 330), p(690, 400), p(420, 620), p(300, 740), p(120, 700), p(560, 720), p(620, 560), p(205, 640), p(265, 660), p(330, 700), p(540, 590), p(470, 590), p(590, 600), p(60, 760), p(400, 920), p(330, 950), p(480, 940), p(380, 740), p(740, 300), p(660, 500), p(100, 560), p(420, 110)])
_stone.main(stone)