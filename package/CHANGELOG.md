## 1.2.0

- Every god has a carved stone of its own: twenty new models, with the god's own things laid out around each one.
- The rune altar has its own model too, with two bowls. Bind a stone and a bowl fills with something of its god: wolf's teeth for Tyr, fish for Njord, a skull for Hel. The second bowl is for your second slot. Everyone sees their own.
- Four new gods, twenty stones in all: Idun (Black Forest, stamina comes back faster), Mimir (Swamp, once a day your map opens around you), Hermod (Plains, once a day free and faster running) and Sigyn (Ashlands, resistant to fire). In existing worlds their stones are added the next time the world loads.
- Stones on your map: like the game's traders, a stone you come near shows on your map with its rune in white. Stones you found before this version go on the map by themselves, where your map is already open.
- The daily power key (H) calls any power stone's power: Freyja's, Mimir's or Hermod's.
- The gods' trials: the first touch of a stone gives you its god's trial (block 5 attacks for Tyr, a watch in the mountains at night for Heimdall, and so on). The stone sleeps until you pass it; stones you had already found are awake.
- The second slot: bind 10 stones to your rune altar and beat Bonemass, and two stones of different kinds can guide you at once. The second one gives half of its benefits and its full cost. The altar has Slot 1 and Slot 2 buttons.
- A "Standing stones" page in the compendium: what each stone you've found does, your trials and how far along they are, your awake and bound stones, and your slots.
- Effects and sounds of their own: each god answers with its own when you choose it at its stone or use its power (Thor's lightning, Odin's ravens, Njord's splash...), and finding a stone, binding it, waking it, the second slot and Hel's mark each have theirs. All the game's own, kept short.
- The rune altar shows each stone's kind, and closes with B on a gamepad.
- Kills by your blood magic summons count as yours (Odin's trial, Freyja's blessing, the other kill trials).
- Idun's and Eir's faster regeneration now adds up with Rested the way the game's own bonuses do; Sigyn's text shows the fire resistance she really gives.
- New config: `Trials`, `SecondSlot`, `SecondSlotBoundStones`, `SecondSlotBossKey`, `SecondSlotStrength`, `StonesOnMap`, `StonesOnMapDistance`. New test command: `ssov_awakeall`.

## 1.1.1

- Fixed: a daily power used in one world no longer stays "used" in another world, and Hel's mark no longer follows you into another world.
- Fixed: the daily power key (H) now works while you move, run or hold other keys.
- Multiplayer: Heimdall's red dots also show creatures another player's game runs, and a server admin can use `ssov_info`, `ssov_goto` and `ssov_placestones` on a dedicated server.
- Safer stones in existing worlds: no stone on ground players dug or levelled, or near a grave, and nothing is changed if the game refuses to build one.
- Smaller fixes: the rune altar never binds a stone for free, Freyja's blessing doesn't heal you for killing your own tamed animals, `CopiesPerStone` and `StoneSpacing` count for a new world without a restart, and a few Turkish texts read better.

## 1.1.0

- Works in existing worlds: the first time a world loads with the mod, the server adds the stones it's missing (one of each god's in land already explored, on open ground away from players' buildings and the game's own places; the rest in unexplored land). Done once per world; `PlaceInExistingWorlds` turns it off, `ssov_placestones` runs it by hand.
- README: says it works in new and existing worlds, and that it needs Jötunn.

## 1.0.0

- First release: sixteen standing stones of the Norse gods (path, blessing, bargain and power stones), Hel's mark, daily powers on H, hints towards unfound stones, and the rune altar. English and Turkish.
