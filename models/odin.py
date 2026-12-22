# Odin's stone: nine nights on the windy tree. The first of the dark stones with two points. (blender --background --factory-startup --python odin.py -- <folder> [nolook | views])
import math
import os
import sys

here = os.path.dirname(os.path.abspath(__file__))
sys.path.insert(0, here)
import _stone

# (from the enlargement of the carving)
p = lambda x, y: (240 + x / 3, 330 + y / 3)
_stone.Stone.frame = 14
stone = _stone.Stone(
    "odin", os.path.join(here, "art", "odin.png"), face=(178, 63, 614, 814),
    side_picture=os.path.join(here, "art", "odin.png"), side=(777, 67, 924, 815),
    height=4.1, thick=(0.76, 0.46), horns=True, speck=2, seed=41, corner=4.5, side_w=170, gain=1.35,
    # (its upper edge follows the ring around the rune's place)
    panel=[(395.5 + 101.5 * math.cos(a), 284.5 + 101.5 * math.sin(a)) for a in [math.radians(145 - i * (145 - 33) / 24) for i in range(25)]] + [
           p(865, 200), p(890, 1150), p(38, 1150), p(80, 200)],
    ground=[p(215, 60), p(300, 100), p(345, 110), p(480, 220), p(450, 170), p(560, 170), p(640, 130), p(700, 90), p(770, 90), p(800, 170), p(850, 220), p(110, 170), p(200, 240), p(200, 300), p(130, 230), p(300, 210), p(355, 200), p(430, 270), p(160, 250), p(700, 220), p(760, 290), p(850, 260), p(820, 330), p(100, 450), p(200, 480), p(230, 410), p(830, 440), p(740, 420), p(290, 540), p(660, 550), p(250, 720), p(200, 780), p(100, 780), p(70, 800), p(220, 850), p(80, 950), p(250, 930), p(320, 800), p(700, 690), p(640, 780), p(750, 800), p(850, 700), p(850, 900), p(660, 900), p(90, 1030), p(120, 1120), p(230, 1130), p(470, 1080), p(700, 1130), p(640, 1120), p(760, 1130), p(850, 1120), p(870, 1000), p(450, 1130), p(500, 290), p(280, 160), p(590, 230), p(690, 270), p(100, 270), p(60, 560), p(240, 590), p(800, 560), p(660, 480), p(870, 560), p(380, 160), p(240, 130)])
_stone.main(stone)