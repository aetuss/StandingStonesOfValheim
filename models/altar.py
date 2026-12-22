# The rune altar: Yggdrasil on its faces, two bowls for offerings on top, one for each stone that can be chosen. (blender --background --factory-startup --python altar.py -- <folder> [nolook | views])
import os
import sys

here = os.path.dirname(os.path.abspath(__file__))
sys.path.insert(0, here)
import _block
import _stone

# (from the 4x enlargement of the carving, whose corner is (110, 250) in the picture)
p = lambda x, y: (110 + x / 4, 250 + y / 4)
block = _block.Block(
    "altar", os.path.join(here, "art", "altar.png"),
    front=(51, 163, 551, 505), side=(610, 163, 882, 505), top=(940, 199, 1440, 468),
    panel=[p(42, 36), p(1492, 36), p(1492, 714), p(42, 714)],
    ground=[p(560, 380), p(1010, 440), p(90, 60), p(1440, 60), p(260, 480), p(1250, 480), p(120, 640), p(1430, 540),
            p(560, 210), p(990, 200), p(660, 200), p(890, 195), p(768, 245), p(440, 150), p(1100, 160), p(330, 690), p(470, 680),
            p(400, 620), p(290, 615), p(560, 700), p(985, 690), p(1070, 640), p(1160, 690), p(1270, 610), p(765, 590), p(650, 635),
            p(100, 440), p(60, 300), p(1480, 300), p(300, 180), p(1250, 170), p(240, 300), p(1190, 250), p(400, 330), p(1130, 330),
            p(540, 60), p(1010, 130), p(740, 655), p(835, 635)],
    bowl=(1190, 334, 101, 87), bowls=[(1085, 334, 94), (1295, 334, 94)])
_stone.main(block)