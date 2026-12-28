# Super Molecart

A **tModLoader (Terraria 1.4.4+)** mod that upgrades the vanilla **Digging Molecart** into a fast, all-terrain, multi-directional tunnel boring machine.

## Features

- **Dig & Lay Tracks Anywhere:** Removes the vanilla underground-only (`Main.worldSurface`) restriction. Build skybridges in Space, cross the Surface, bore through Caverns, or lay tracks across the Underworld.
- **Much Faster Building:** Replaces the sluggish vanilla speed clamp (`1 px/tick`) and slow acceleration (`0.02`) with configurable high-speed digging (default **12 tracks/second**, adjustable from **2 to 30 tracks/second**) plus lookahead track placement so the cart never slams into un-dug walls or launches off upward ramps.
- **45-Degree Diagonal Steering:**
  - Hold **Left** or **Right** to dig and lay tracks horizontally.
  - Hold **Left/Right + Up** to dig and lay tracks at a **45° upward angle**.
  - Hold **Left/Right + Down** to dig and lay tracks at a **45° downward angle**.
  - Automatically inserts a single flat transition tile when reversing vertical slope (`/` to `\` or `\` to `/`) since Terraria tracks cannot form an instant single-tile peak or valley.
  - Preserves existing overhead tracks when branching off existing lines so you get clean switch junctions.
- **Loose / Falling Tile Reinforcement:**
  - Scans **2+ blocks forward** (default **3**, configurable up to 6) and **+1 block above/below** the tunnel along your travel direction.
  - Atomically converts loose/falling tiles (`TileID.Sets.Falling`: Sand, Ebonsand, Crimsand, Pearlsand, Silt, Slush, Shell Pile, and modded falling tiles — excluding placed Coin Piles) into **Stone** (or Dirt, Sandstone, or Gray Brick) to form a non-falling roof and floor before the cart reaches them.
  - Mines tunnel columns top-to-bottom under the reinforced roof so nothing collapses, while preserving safety checks for chests, altars, trees, and world borders.
- **Auto Torch Spreading:** Automatically spreads torches from your inventory (or open Void Bag) out to your maximum placement reach while digging new tracks—matching vanilla Shift-torch Smart Cursor spacing, respecting reach accessories/potions, water-safe torches, and **Torch God's Favor** biome torch conversion.
- **Automatic Tree Clearing:** Automatically fells trees, palm trees, giant mushroom trees, ash/gemcorn trees, modded trees, and cacti in or standing directly on top of the cart's path (including bases and root stumps) so you never have to stop to chop trees manually.
- **Void Bag & Multiplayer Support:** Pulls Minecart Tracks and Torches from your inventory or an open Void Bag, and syncs all mined, placed, reinforced, and lit tiles over the network.

## Controls

1. Place a starter **Minecart Track** (anywhere — even mid-air in the sky or underworld) and mount the **Digging Molecart** on it while carrying Minecart Tracks (and Torches if you want auto-lighting).
2. Hold **Left** or **Right** to dig horizontally.
3. Combine with **Up** or **Down** to angle up or down at 45°.
4. Release **Up/Down** at any time to level back out horizontally.

## Configuration

All settings are available in-game under **Workshop → Manage Mods → Super Molecart (Config)** (`ServerSide` config):

| Setting | Default | Description |
|---|---|---|
| Dig & Lay Tracks Anywhere | `true` | Removes the underground depth limit |
| Enable 45-Degree Diagonal Digging | `true` | Allows diagonal track digging with Up/Down + Left/Right |
| Digging Speed (Tracks / Second) | `12.0` | Target speed while actively digging (`2.0`–`30.0`) |
| Max Cart Speed (px/tick) | `13.0` | Top speed on existing tracks (`6.0`–`25.0`; vanilla Molecart is `6`) |
| Cart Acceleration | `0.08` | Acceleration on tracks (`0.02`–`0.25`; vanilla Molecart is `0.02`) |
| Respect Pickaxe Power | `true` | Uses your best inventory pickaxe power check |
| Automatically Cut Down Trees | `true` | Fells trees, palm trees, mushroom trees, and cacti in/above the cart's path |
| Pull Tracks & Torches From Open Void Bag | `true` | Pulls tracks, torches, and blocks from an open Void Bag |
| Extra Ceiling Clearance (Tiles) | `2` | Empty tiles cleared above the player's head (`0`–`4`) to prevent ceiling snags on slopes |
| Extra Floor Clearance (Tiles) | `2` | Empty tiles cleared below the track (`0`–`4`) so sloped floors never bounce the cart off the track |
| Reinforce Loose & Falling Tiles | `true` | Scans ahead and reinforces loose tiles before digging |
| Reinforcement Scan Distance | `3` | Blocks forward to scan (`2`–`6`) |
| Reinforcement Block Type | `Stone` | `Stone`, `Dirt`, `Sandstone`, or `GrayBrick` |
| Also Replace Interior Loose Tiles Ahead | `false` | If `false`, only roof/floor are converted so you keep Sand/Silt/Slush drops |
| Consume Reinforcement Blocks | `false` | If `true`, uses blocks from inventory via Block Swap |
| Spread Torches While Digging | `true` | Automatically spreads torches to max reach as new tracks are dug |
| Minimum Torch Spacing (Tiles) | `8` | Minimum tile distance between placed torches (`4`–`16`; vanilla Shift-torch is `8`) |
| Bonus Torch Placement Reach (Tiles) | `0` | Extra tile reach beyond normal player placement reach (`0`–`6`) |
| Any Minecart Acts as Molecart (Cheat) | `false` | Allows any vanilla or modded minecart (including Wooden/Iron/Mechanical carts) to work like the Super Molecart |

## Building & Running in tModLoader

1. Clone this repository into your tModLoader `ModSources` directory:
   - **Windows:** `%USERPROFILE%\Documents\My Games\Terraria\tModLoader\ModSources\SuperMolecart`
   - **Linux:** `~/.local/share/Terraria/tModLoader/ModSources/SuperMolecart`
   - **macOS:** `~/Library/Application Support/Terraria/tModLoader/ModSources/SuperMolecart`
2. Launch **tModLoader**, open **Workshop → Develop Mods**, find **Super Molecart**, and click **Build + Reload**.
3. Equip or mount the **Digging Molecart** with Minecart Tracks (and Torches) in your inventory (or open Void Bag) and test it out!

## Project Structure

- `SuperMolecart.cs` — Mod entry point
- `Common/Configs/MolecartConfig.cs` — Server-side `ModConfig` options
- `Common/Systems/SuperMolecartSystem.cs` — Hooks `On_Player.TryUsingDiggerCart` and manages `Mount.mounts[MountID.DiggingMoleMinecart]` stats
- `Common/Systems/EnhancedMolecartDigger.cs` — Core directional digging, 45° track connection, lookahead placement, ceiling/floor clearance, and loose tile reinforcement logic
- `Common/Systems/MolecartTorchSpreader.cs` — Maximum-reach Shift-style torch spreading with Biome Torch Swap and Void Bag support
- `Common/GlobalItems/MolecartGlobalItem.cs` — Adds enhanced usage tooltip to `ItemID.DiggingMoleMinecart`
- `Localization/en-US_Mods.SuperMolecart.hjson` — English localization for config UI and tooltips
