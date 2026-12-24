## 1.2.1

- You can let go of your chosen stone: Shift+E at the stone again, or "Let go" at the rune altar.
- The first time you read a stone, the way to the next one shows across the screen. The last one is also in the compendium.
- When the next stone of the same land is very far, the runes point to a closer one instead.
- What a bargain stone takes now shows before you choose it.
- `ssov_info` also tells you the direction of the closest stones.

## 1.2.0

- Every stone has a carved model of its own, with its god's things around it.
- The rune altar has a new model too: its two bowls fill with things of the gods that guide you.
- Four new stones: Idun (Black Forest), Mimir (Swamp), Hermod (Plains) and Sigyn (Ashlands). Mimir and Hermod give a power once a day.
- Trials: a stone you find sleeps until you pass its god's trial.
- A second slot: bind enough stones and beat Bonemass, and two stones guide you at once.
- Stones you come near show on your map.
- A "Standing stones" page in the compendium: your stones, your trials and your slots.
- Each god has its own effect and sound when you choose its stone or use its power.
- The rune altar shows each stone's kind.
- Works with Path of Valheiman.
- Eir's faster regeneration now adds up with Rested the way the game's own bonuses do.
- Fixed: kills by your summons, and enemies finished by burning or poison, didn't count as yours for Freyja's blessing.
- Fixed: the rune altar broke when built on a wooden floor.
- Fixed: with ZenPlayer, Hel's mark stayed after you emptied your grave.
- Fixed: stones never came back to a world that had been played without the mod for a while.
- Settings (F1) now say whose they are and when a change counts.
- New settings: `Trials`, `SecondSlot`, `SecondSlotBoundStones`, `SecondSlotBossKey`, `SecondSlotStrength`, `StonesOnMap`, `StonesOnMapDistance`.
- Existing worlds and characters keep working: the stones you've found, chosen and bound stay, those you'd found are awake, and the four new gods' stones are added to your world. 1.1.1 and 1.2.0 can't play together, so the server and every player update together.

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
