using System;
using Microsoft.Xna.Framework;
using SuperMolecart.Common.Configs;
using Terraria;
using Terraria.Audio;
using Terraria.GameContent.Achievements;
using Terraria.ID;

namespace SuperMolecart.Common.Systems
{
	public static class EnhancedMolecartDigger
	{
		private const int WorldBorderMargin = 42;
		private const int CoreFlatAndUpAbove = 4;
		private const int CoreDownwardAbove = 5;

		private enum DigStepResult
		{
			Blocked,
			AlreadyConnected,
			Placed
		}

		public static void TryUsingDiggerCart(Player player)
		{
			if (player.whoAmI != Main.myPlayer || !player.mount.Active)
			{
				return;
			}

			MolecartConfig config = MolecartConfig.Instance;
			if (config == null)
			{
				return;
			}

			bool isMolecart = player.mount.Type == MountID.DiggingMoleMinecart;
			bool isAnyMinecart = config.AnyMinecartActsAsMolecart && player.mount.Cart;
			if (!isMolecart && !isAnyMinecart)
			{
				return;
			}

			if (player.gravDir != 1f)
			{
				return;
			}

			// Allow digging whenever riding on a track (including 45-degree slopes) or resting level on a track,
			// but avoid digging mid-air after jumping off a track.
			if (!player.onTrack && Math.Abs(player.velocity.Y) > 0.01f)
			{
				return;
			}

			if (!TryGetDigDirection(player, config, out int digDirX, out int digDirY))
			{
				return;
			}

			Vector2 magnetPos = Minecart.GetMagnetPosition(player.position, player.width, player.height);
			if (!TryFindCurrentTrackTile(player, magnetPos, digDirX, out Point currentTile))
			{
				return;
			}

			if (!config.AllowDiggingAnywhere && currentTile.Y < Main.worldSurface)
			{
				return;
			}

			// Ensure tracks are placed far enough ahead that the cart never reaches an unconnected track end
			// (which starts at 4px into the end tile on slopes: 16 - 12 = 4px) or collides with solid blocks.
			// At typical speeds (~12 tracks/sec), this keeps lookahead to 1 tile ahead so turning into angles
			// bends cleanly right at the tip without pre-laying excess horizontal tracks.
			int reachPixels = (int)Math.Ceiling(Math.Abs(player.velocity.X) + 12f);
			int frontReachTileX = (int)Math.Floor((magnetPos.X + reachPixels * digDirX) / 16f);
			int maxSteps = Math.Clamp(Math.Abs(frontReachTileX - currentTile.X), 1, 3);
			float maxDigSpeedPxPerTick = config.DiggingSpeedTracksPerSecond * 16f / 60f;
			bool playedReinforceSound = false;
			bool steppedOntoForwardTrack = false;
			bool placedAnyTrack = false;

			for (int step = 0; step < maxSteps; step++)
			{
				int effectiveDigDirY = ResolveSmoothVerticalDirection(currentTile, digDirX, digDirY);

				if (config.ReinforceLooseTiles)
				{
					bool reinforcedAny = ScanAndReinforceLooseTiles(player, currentTile, digDirX, effectiveDigDirY, config);
					if (reinforcedAny && !playedReinforceSound)
					{
						SoundEngine.PlaySound(SoundID.Dig, player.Center);
						playedReinforceSound = true;
					}
				}

				Point nextTile = new Point(currentTile.X + digDirX, currentTile.Y + effectiveDigDirY);

				// Already connected in the exact direction we want: advance along it.
				if (AlreadyLeadsIntoWantedTrack(currentTile, nextTile))
				{
					currentTile = nextTile;
					continue;
				}

				// When holding horizontal only, follow any existing track (flat or sloped) instead of branching off it.
				if (effectiveDigDirY == 0 && TryFollowExistingTrack(currentTile, digDirX, out Point followedTrack))
				{
					currentTile = followedTrack;
					continue;
				}

				// When angling up or down while currentTile ALREADY leads into an existing track ahead,
				// never branch mid-tile on currentTile (Terraria track switches diverge 4-8px into a tile,
				// so branching after passing that point causes the cart to stay horizontal and lay parallel tracks).
				// Instead, advance onto the upcoming tile first and start the angle cleanly BEFORE the cart enters it.
				if (step == 0 && !steppedOntoForwardTrack && TryFollowExistingTrack(currentTile, digDirX, out Point existingForward))
				{
					currentTile = existingForward;
					steppedOntoForwardTrack = true;
					if (maxSteps < 2)
					{
						maxSteps = 2;
					}

					continue;
				}

				DigStepResult result = TryDigAndPlaceStep(player, currentTile, nextTile, effectiveDigDirY, config);

				if (result == DigStepResult.Blocked)
				{
					break;
				}

				if (result == DigStepResult.Placed)
				{
					placedAnyTrack = true;
					player.velocity.X = MathHelper.Clamp(player.velocity.X, -maxDigSpeedPxPerTick, maxDigSpeedPxPerTick);
				}

				currentTile = nextTile;
			}

			if (placedAnyTrack && config.AutoPlaceTorches)
			{
				MolecartTorchSpreader.TrySpreadTorches(player, config);
			}
		}

		private static bool TryGetDigDirection(Player player, MolecartConfig config, out int digDirX, out int digDirY)
		{
			digDirX = 0;
			digDirY = 0;

			bool left = player.controlLeft && !player.controlRight;
			bool right = player.controlRight && !player.controlLeft;
			bool up = player.controlUp && !player.controlDown;
			bool down = player.controlDown && !player.controlUp;

			if (right)
			{
				digDirX = 1;
			}
			else if (left)
			{
				digDirX = -1;
			}
			else if ((up || down) && Math.Abs(player.velocity.X) > 0.05f)
			{
				// Allow steering up/down at 45 degrees while coasting on existing momentum.
				digDirX = Math.Sign(player.velocity.X);
			}
			else
			{
				return false;
			}

			// Do not dig behind the cart while braking from high speed to reverse direction.
			if (Math.Abs(player.velocity.X) > 1.5f && Math.Sign(player.velocity.X) != digDirX)
			{
				return false;
			}

			if (config.EnableDiagonalDigging)
			{
				digDirY = (down ? 1 : 0) - (up ? 1 : 0);
			}

			return true;
		}

		private static bool TryFindCurrentTrackTile(Player player, Vector2 magnetPos, int digDirX, out Point trackTile)
		{
			Point magnetTile = magnetPos.ToTileCoordinates();
			if (IsTrack(magnetTile))
			{
				trackTile = magnetTile;
				return true;
			}

			// On 45-degree slopes, the magnet position can briefly cross a vertical tile boundary.
			Point belowMagnet = new Point(magnetTile.X, magnetTile.Y + 1);
			if (IsTrack(belowMagnet))
			{
				trackTile = belowMagnet;
				return true;
			}

			Point aboveMagnet = new Point(magnetTile.X, magnetTile.Y - 1);
			if (IsTrack(aboveMagnet))
			{
				trackTile = aboveMagnet;
				return true;
			}

			// Fallback: probe the front wheel position (similar to vanilla TryUsingDiggerCart).
			Vector2 frontProbe = magnetPos + new Vector2(12f * digDirX, 0f);
			Point frontTile = frontProbe.ToTileCoordinates();
			for (int dy = -1; dy <= 1; dy++)
			{
				Point candidate = new Point(frontTile.X, frontTile.Y + dy);
				if (IsTrack(candidate))
				{
					trackTile = candidate;
					return true;
				}
			}

			Vector2 vanillaProbe = player.RotatedRelativePoint(player.Center + new Vector2(12f * digDirX, player.gravDir * 20f)) + new Vector2(0f, player.gravDir * 10f);
			Point vanillaTile = vanillaProbe.ToTileCoordinates();
			if (IsTrack(vanillaTile))
			{
				trackTile = vanillaTile;
				return true;
			}

			trackTile = Point.Zero;
			return false;
		}

		private static int ResolveSmoothVerticalDirection(Point startTile, int digDirX, int wantedDigDirY)
		{
			if (wantedDigDirY == 0)
			{
				return 0;
			}

			// Terraria minecart tracks do not have a single-tile V-valley (left=-1, right=-1)
			// or ^-peak (left=+1, right=+1) frame. Insert one horizontal transition track first
			// so the cart crests or bottoms out cleanly without derailing.
			bool incomingMatchesWantedVertical = digDirX == 1
				? Minecart.GetAreExpectationsForSidesMet(startTile, wantedDigDirY, null)
				: Minecart.GetAreExpectationsForSidesMet(startTile, null, wantedDigDirY);

			return incomingMatchesWantedVertical ? 0 : wantedDigDirY;
		}

		private static bool TryFollowExistingTrack(Point startTile, int digDirX, out Point nextTrack)
		{
			Point straight = new Point(startTile.X + digDirX, startTile.Y);
			if (AlreadyLeadsIntoWantedTrack(startTile, straight))
			{
				nextTrack = straight;
				return true;
			}

			Point slopedUp = new Point(startTile.X + digDirX, startTile.Y - 1);
			if (AlreadyLeadsIntoWantedTrack(startTile, slopedUp))
			{
				nextTrack = slopedUp;
				return true;
			}

			Point slopedDown = new Point(startTile.X + digDirX, startTile.Y + 1);
			if (AlreadyLeadsIntoWantedTrack(startTile, slopedDown))
			{
				nextTrack = slopedDown;
				return true;
			}

			nextTrack = Point.Zero;
			return false;
		}

		private static bool ScanAndReinforceLooseTiles(Player player, Point startTile, int digDirX, int digDirY, MolecartConfig config)
		{
			int scanForward = Math.Max(2, config.ScanForwardDistance);
			bool reinforcedAny = false;

			for (int d = 0; d <= scanForward; d++)
			{
				int sx = startTile.X + digDirX * d;
				int sy = startTile.Y + digDirY * d;
				GetTunnelVerticalBounds(sy, digDirY, config, out int colTop, out int colBottom, out _, out _);

				// Reinforce the roof (+1 block above the expanded ceiling) and floor (+1 block below the expanded floor).
				if (TryReinforceLooseTile(player, sx, colTop - 1, config))
				{
					reinforcedAny = true;
				}

				if (TryReinforceLooseTile(player, sx, colBottom + 1, config))
				{
					reinforcedAny = true;
				}

				// When ascending 45 degrees, also reinforce one extra tile above the current column's roof
				// so the diagonal step-up corner never drops loose sand into the tunnel.
				if (digDirY == -1 && d == 0)
				{
					if (TryReinforceLooseTile(player, sx, colTop - 2, config))
					{
						reinforcedAny = true;
					}
				}

				// Optionally convert loose tiles inside the upcoming tunnel body as well.
				if (config.ReinforceInteriorToo && d >= 1)
				{
					for (int y = colTop; y <= colBottom; y++)
					{
						if (TryReinforceLooseTile(player, sx, y, config))
						{
							reinforcedAny = true;
						}
					}
				}
			}

			return reinforcedAny;
		}

		private static bool TryReinforceLooseTile(Player player, int x, int y, MolecartConfig config)
		{
			if (!WorldGen.InWorld(x, y, WorldBorderMargin))
			{
				return false;
			}

			Tile tile = Framing.GetTileSafely(x, y);
			if (!IsReinforceableLooseTile(tile))
			{
				return false;
			}

			// If a palm tree, tree trunk, or cactus is standing on this loose tile, fell it first
			// so WorldGen breakability checks allow reinforcing the sand underneath.
			if (config.CutDownTrees && y > WorldBorderMargin)
			{
				Tile above = Framing.GetTileSafely(x, y - 1);
				if (IsChoppableTreeTile(above))
				{
					TryCutTreeAt(x, y - 1);
				}
			}

			if (!CanSafelyModifyTile(x, y, allowLooseTile: true))
			{
				return false;
			}

			if (config.RespectPickaxePower && !HasPickPower(player, x, y))
			{
				return false;
			}

			ushort reinforceTileType = config.GetReinforcementTileType();
			if (tile.TileType == reinforceTileType)
			{
				return false;
			}

			if (config.ConsumeReinforcementBlocks)
			{
				int itemType = config.GetReinforcementItemType();
				Item blockItem = FindItemInInventory(player, itemType, config.UseTracksFromVoidBag);
				if (blockItem == null)
				{
					return false;
				}

				if (!WorldGen.ReplaceTile(x, y, reinforceTileType, 0))
				{
					return false;
				}

				ConsumeItem(blockItem);
				if (Main.netMode == NetmodeID.MultiplayerClient)
				{
					NetMessage.SendData(MessageID.TileManipulation, -1, -1, null, 21, x, y, reinforceTileType, 0);
				}

				return true;
			}

			// In-place compaction: converts the loose tile atomically into a solid non-falling block
			// without clearing HasTile (so tiles above never fall) and without duplicating item drops.
			tile.TileType = reinforceTileType;
			tile.Slope = SlopeType.Solid;
			tile.IsHalfBlock = false;
			WorldGen.SquareTileFrame(x, y, resetFrame: true);

			int dustType = config.GetReinforcementDustType();
			for (int i = 0; i < 3; i++)
			{
				Dust.NewDust(new Vector2(x * 16, y * 16), 16, 16, dustType);
			}

			if (Main.netMode == NetmodeID.MultiplayerClient)
			{
				NetMessage.SendTileSquare(-1, x, y, 1);
			}

			return true;
		}

		private static DigStepResult TryDigAndPlaceStep(Player player, Point startTile, Point targetTile, int digDirY, MolecartConfig config)
		{
			if (!config.AllowDiggingAnywhere && targetTile.Y < Main.worldSurface)
			{
				return DigStepResult.Blocked;
			}

			if (AlreadyLeadsIntoWantedTrack(startTile, targetTile))
			{
				return DigStepResult.AlreadyConnected;
			}

			GetTunnelVerticalBounds(targetTile.Y, digDirY, config, out int colTop, out int colBottom, out int coreTop, out int coreBottom);

			if (!WorldGen.InWorld(targetTile.X, targetTile.Y, WorldBorderMargin) ||
				coreTop < WorldBorderMargin ||
				coreBottom >= Main.maxTilesY - WorldBorderMargin)
			{
				return DigStepResult.Blocked;
			}

			bool targetAlreadyHasTrack = IsTrack(targetTile);

			Item trackItem = null;
			if (!targetAlreadyHasTrack)
			{
				trackItem = FindItemInInventory(player, ItemID.MinecartTrack, config.UseTracksFromVoidBag);
				if (trackItem == null)
				{
					return DigStepResult.Blocked;
				}
			}

			int effectiveColTop = Math.Max(colTop, WorldBorderMargin);
			int effectiveColBottom = Math.Min(colBottom, Main.maxTilesY - WorldBorderMargin - 1);

			// Fell any trees, palm trees, giant mushroom trees, or cacti in or standing directly on top of
			// this column BEFORE running tile breakability checks, because Terraria marks ground tiles under
			// a tree base or root stump as unbreakable until the tree is cut down first.
			if (config.CutDownTrees)
			{
				ClearTreesInColumn(targetTile.X, Math.Max(WorldBorderMargin, effectiveColTop - 1), effectiveColBottom);
			}

			// Determine the highest safe row to start mining from.
			// Outer ceiling clearance tiles (above coreTop) are cleared best-effort so a protected block
			// or un-reinforceable falling tile above the outer buffer won't unnecessarily halt the cart.
			int mineTop = effectiveColTop;
			while (mineTop < coreTop)
			{
				bool roofSafe = EnsureRoofSafeAbove(player, targetTile.X, mineTop, config);
				bool tileClearable = IsTrack(new Point(targetTile.X, mineTop)) || CanPlayerMineTile(player, targetTile.X, mineTop, config);
				if (roofSafe && tileClearable)
				{
					break;
				}

				mineTop++;
			}

			// If any intermediate buffer tile between mineTop and coreTop isn't mineable, drop mineTop below it.
			for (int y = mineTop; y < coreTop; y++)
			{
				if (!IsTrack(new Point(targetTile.X, y)) && !CanPlayerMineTile(player, targetTile.X, y, config))
				{
					mineTop = y + 1;
				}
			}

			// The roof immediately above mineTop MUST be safe before we mine into the core tunnel.
			if (!EnsureRoofSafeAbove(player, targetTile.X, mineTop, config))
			{
				return DigStepResult.Blocked;
			}

			// Core tunnel [coreTop .. coreBottom] is mandatory for the cart & player to pass through.
			for (int y = coreTop; y <= coreBottom; y++)
			{
				if (IsTrack(new Point(targetTile.X, y)))
				{
					continue;
				}

				if (!CanPlayerMineTile(player, targetTile.X, y, config))
				{
					return DigStepResult.Blocked;
				}
			}

			// Mine top-to-bottom from mineTop through coreBottom so loose tiles inside the tunnel
			// are cleared safely under the reinforced roof. Existing tracks are preserved for clean junctions.
			for (int y = mineTop; y <= coreBottom; y++)
			{
				if (IsTrack(new Point(targetTile.X, y)))
				{
					continue;
				}

				MineTheTileIfNecessary(targetTile.X, y);
			}

			// Clear extra floor clearance below the track (default +2 tiles) best-effort so perpendicularly
			// sloped terrain blocks never contact the track or bounce the cart off it.
			for (int y = coreBottom + 1; y <= effectiveColBottom; y++)
			{
				if (IsTrack(new Point(targetTile.X, y)))
				{
					continue;
				}

				if (!CanPlayerMineTile(player, targetTile.X, y, config))
				{
					break;
				}

				MineTheTileIfNecessary(targetTile.X, y);
			}

			if (!targetAlreadyHasTrack)
			{
				if (!PlaceATrack(targetTile.X, targetTile.Y))
				{
					return DigStepResult.Blocked;
				}

				ConsumeItem(trackItem);
			}
			else
			{
				Minecart.FrameTrack(targetTile.X, targetTile.Y, pound: false);
			}

			if (!AlreadyLeadsIntoWantedTrack(startTile, targetTile))
			{
				CorrectTrackConnections(startTile, targetTile);
			}

			return DigStepResult.Placed;
		}

		private static bool IsChoppableTreeTile(Tile tile)
		{
			if (!tile.HasTile)
			{
				return false;
			}

			ushort type = tile.TileType;
			return TileID.Sets.IsATreeTrunk[type] ||
				type == TileID.PalmTree ||
				type == TileID.Cactus;
		}

		private static void ClearTreesInColumn(int x, int minY, int maxY)
		{
			for (int y = minY; y <= maxY; y++)
			{
				Tile tile = Framing.GetTileSafely(x, y);
				if (IsChoppableTreeTile(tile))
				{
					TryCutTreeAt(x, y);
				}
			}
		}

		private static void TryCutTreeAt(int x, int y)
		{
			if (!WorldGen.InWorld(x, y, WorldBorderMargin))
			{
				return;
			}

			Tile tile = Framing.GetTileSafely(x, y);
			if (!IsChoppableTreeTile(tile))
			{
				return;
			}

			ushort treeType = tile.TileType;

			// Walk down to the base of this trunk column so the entire tree is felled cleanly from the root.
			int baseY = y;
			int maxWalk = 60;
			while (maxWalk-- > 0 && baseY + 1 < Main.maxTilesY - WorldBorderMargin)
			{
				Tile below = Framing.GetTileSafely(x, baseY + 1);
				if (!below.HasTile || below.TileType != treeType)
				{
					break;
				}

				baseY++;
			}

			if (WorldGen.CanKillTile(x, baseY))
			{
				MineTheTileIfNecessary(x, baseY);
			}

			// If the originally encountered tile is still active (for example a side branch or separate segment), clear it too.
			if (baseY != y && IsChoppableTreeTile(Framing.GetTileSafely(x, y)) && WorldGen.CanKillTile(x, y))
			{
				MineTheTileIfNecessary(x, y);
			}
		}

		private static bool EnsureRoofSafeAbove(Player player, int x, int rowToMine, MolecartConfig config)
		{
			if (!config.ReinforceLooseTiles)
			{
				return true;
			}

			int roofY = rowToMine - 1;
			Tile roofTile = Framing.GetTileSafely(x, roofY);
			if (!IsReinforceableLooseTile(roofTile))
			{
				return true;
			}

			TryReinforceLooseTile(player, x, roofY, config);
			roofTile = Framing.GetTileSafely(x, roofY);
			return !IsReinforceableLooseTile(roofTile);
		}

		private static bool CanPlayerMineTile(Player player, int x, int y, MolecartConfig config)
		{
			if (!CanSafelyModifyTile(x, y, allowLooseTile: config.ReinforceLooseTiles))
			{
				return false;
			}

			if (config.RespectPickaxePower && !HasPickPower(player, x, y))
			{
				return false;
			}

			return true;
		}

		private static void GetTunnelVerticalBounds(int trackY, int digDirY, MolecartConfig config, out int colTop, out int colBottom, out int coreTop, out int coreBottom)
		{
			int ceilingClearance = Math.Clamp(config.CeilingClearance, 0, 4);
			int floorClearance = Math.Clamp(config.FloorClearance, 0, 4);

			int coreAbove = digDirY == 1 ? CoreDownwardAbove : CoreFlatAndUpAbove;
			coreTop = trackY - coreAbove;
			coreBottom = trackY;

			// Cart + player body spans [trackY - 3 .. trackY]. Adding CeilingClearance clears that many
			// extra empty tiles above the player's head (+1 extra when descending 45 degrees), and
			// FloorClearance clears that many empty tiles below the track itself.
			int totalAbove = Math.Max(coreAbove, 3 + ceilingClearance + (digDirY == 1 ? 1 : 0));
			colTop = trackY - totalAbove;
			colBottom = trackY + floorClearance;
		}

		private static bool IsTrack(Point coords)
		{
			if (!WorldGen.InWorld(coords.X, coords.Y, 1))
			{
				return false;
			}

			Tile tile = Framing.GetTileSafely(coords);
			return tile.HasTile && tile.TileType == TileID.MinecartTrack;
		}

		private static bool IsReinforceableLooseTile(Tile tile)
		{
			if (!tile.HasTile)
			{
				return false;
			}

			ushort type = tile.TileType;
			if (!TileID.Sets.Falling[type])
			{
				return false;
			}

			// Do not convert player-placed coin piles into stone/dirt.
			if (type == TileID.CopperCoinPile ||
				type == TileID.SilverCoinPile ||
				type == TileID.GoldCoinPile ||
				type == TileID.PlatinumCoinPile)
			{
				return false;
			}

			return true;
		}

		private static bool CanSafelyModifyTile(int x, int y, bool allowLooseTile)
		{
			if (WorldGen.CheckTileBreakability(x, y) != 0)
			{
				return false;
			}

			if (WorldGen.CheckTileBreakability2_ShouldTileSurvive(x, y))
			{
				return false;
			}

			Tile tile = Framing.GetTileSafely(x, y);
			if (!tile.HasTile)
			{
				return true;
			}

			if (!allowLooseTile && TileID.Sets.Falling[tile.TileType])
			{
				return false;
			}

			if (tile.TileType == TileID.DemonAltar)
			{
				return false;
			}

			if (!WorldGen.CanKillTile(x, y))
			{
				return false;
			}

			return true;
		}

		private static bool HasPickPower(Player player, int x, int y)
		{
			Tile tile = Framing.GetTileSafely(x, y);
			if (!tile.HasTile)
			{
				return true;
			}

			return player.HasEnoughPickPowerToHurtTile(x, y);
		}

		private static bool AlreadyLeadsIntoWantedTrack(Point startCoords, Point endCoords)
		{
			if (!IsTrack(startCoords) || !IsTrack(endCoords))
			{
				return false;
			}

			GetExpectedDirections(
				startCoords,
				endCoords,
				out int? expectedStartLeft,
				out int? expectedStartRight,
				out int? expectedEndLeft,
				out int? expectedEndRight);

			if (!Minecart.GetAreExpectationsForSidesMet(startCoords, expectedStartLeft, expectedStartRight))
			{
				return false;
			}

			if (!Minecart.GetAreExpectationsForSidesMet(endCoords, expectedEndLeft, expectedEndRight))
			{
				return false;
			}

			return true;
		}

		private static void CorrectTrackConnections(Point startCoords, Point endCoords)
		{
			GetExpectedDirections(
				startCoords,
				endCoords,
				out int? expectedStartLeft,
				out int? expectedStartRight,
				out int? expectedEndLeft,
				out int? expectedEndRight);

			if (IsTrack(startCoords))
			{
				Tile startTile = Framing.GetTileSafely(startCoords);
				short previousFront = startTile.TileFrameX;
				Minecart.TryFittingTileOrientation(startCoords, expectedStartLeft, expectedStartRight);

				// Preserve the previous track orientation in BackTrack if TryFittingTileOrientation
				// set FrontTrack equal to BackTrack on a multi-way junction.
				if (startTile.TileFrameX != previousFront && startTile.TileFrameY == startTile.TileFrameX)
				{
					startTile.TileFrameY = previousFront;
					NetMessage.SendTileSquare(-1, startCoords.X, startCoords.Y, 1);
				}
			}

			if (IsTrack(endCoords))
			{
				Minecart.TryFittingTileOrientation(endCoords, expectedEndLeft, expectedEndRight);
			}
		}

		private static void GetExpectedDirections(
			Point startCoords,
			Point endCoords,
			out int? expectedStartLeft,
			out int? expectedStartRight,
			out int? expectedEndLeft,
			out int? expectedEndRight)
		{
			int dy = endCoords.Y - startCoords.Y;
			int dx = endCoords.X - startCoords.X;

			expectedStartLeft = null;
			expectedStartRight = null;
			expectedEndLeft = null;
			expectedEndRight = null;

			if (dx == -1)
			{
				expectedStartLeft = dy;
				expectedEndRight = -dy;
			}
			else if (dx == 1)
			{
				expectedStartRight = dy;
				expectedEndLeft = -dy;
			}
		}

		private static bool PlaceATrack(int x, int y)
		{
			if (WorldGen.PlaceTile(x, y, TileID.MinecartTrack, mute: false, forced: false, plr: Main.myPlayer, style: 0))
			{
				if (Main.netMode == NetmodeID.MultiplayerClient)
				{
					NetMessage.SendData(MessageID.TileManipulation, -1, -1, null, 1, x, y, TileID.MinecartTrack, 0);
				}

				return true;
			}

			return false;
		}

		private static void MineTheTileIfNecessary(int x, int y)
		{
			Tile tile = Framing.GetTileSafely(x, y);
			if (!tile.HasTile)
			{
				return;
			}

			AchievementsHelper.CurrentlyMining = true;
			try
			{
				WorldGen.KillTile(x, y);
				if (Main.netMode == NetmodeID.MultiplayerClient)
				{
					NetMessage.SendData(MessageID.TileManipulation, -1, -1, null, 0, x, y);
				}
			}
			finally
			{
				AchievementsHelper.CurrentlyMining = false;
			}
		}

		private static Item FindItemInInventory(Player player, int itemType, bool includeVoidBag)
		{
			for (int i = 0; i < 58; i++)
			{
				if (player.selectedItem != i || (player.itemAnimation <= 0 && player.reuseDelay <= 0 && player.itemTime <= 0))
				{
					Item item = player.inventory[i];
					if (item.type == itemType && item.stack > 0)
					{
						return item;
					}
				}
			}

			if (includeVoidBag && player.IsVoidVaultEnabled)
			{
				Item[] voidItems = player.bank4.item;
				for (int i = 0; i < voidItems.Length; i++)
				{
					Item item = voidItems[i];
					if (item.type == itemType && item.stack > 0)
					{
						return item;
					}
				}
			}

			return null;
		}

		private static void ConsumeItem(Item item)
		{
			item.stack--;
			if (item.stack <= 0)
			{
				item.TurnToAir();
			}
		}
	}
}
