# StandingStonesOfValheim

A Valheim mod that adds Skyrim-style standing stones of the Norse gods to the world: find them, choose one, and it guides you. See [package/README.md](package/README.md) for what it does.

## Building

`build.ps1` checks the translation files, compiles `src/*.cs` with the .NET Framework C# compiler (C# 5) against the game's assemblies, BepInEx and Jötunn, then packs `package/` and the DLL into `dist/StandingStonesOfValheim-<version>.zip` for Thunderstore. Adjust the paths at the top of the script to your install.

## How the stones are made

Each stone is a Jötunn location built when the game starts: the god's own carved pillar, a ring of rocks and the god's things from vanilla prefabs copied as plain meshes and colliders (scripts removed), a `TerrainModifier` that levels the ground, and the god's rune drawn in code as a sprite that settles onto the pillar's face when the location loads. The twenty pillars and the rune altar are made by the scripts in `models` from a concept picture each (Blender turns the drawn carving into a relief; Unity packs meshes and pictures into one asset bundle that sits inside the dll). They wear the game's own rock material. A stone's effect is a status effect (`SE_Stone`, a `SE_Stats` subclass) using the game's own hooks where they exist, with Harmony patches for the rest. A character's stones are kept in `Player.m_customData`. Hints ask the server for the location list over a routed RPC. The rune altar is a building piece with a Jötunn GUI window; its two bowls are filled on each player's own screen with things of the gods bound to it.

## Made with AI

AI was used to help develop this mod: Claude, an AI model by Anthropic, helped with its code, texts and models, and Google's Gemini made the pictures the stones' carvings come from.

## License

MIT. See [LICENSE](LICENSE).
