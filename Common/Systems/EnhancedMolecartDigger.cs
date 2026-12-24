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
		private const int FlatAndUpTunnelHeight = 5;
		private const int DownwardTunnelHeight = 6;

		private enum DigStepResult
		{
			Blocked,
			AlreadyConnected,
			Placed
		}

		public static void TryUsingDiggerCart(Player player)
		{
			if (player.whoAmI != Main.myPlayer || !player.mount.Active || player.mount.Type != MountID.DiggingMoleMinecart)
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

			MolecartConfig config = MolecartConfig.Instance;
			if (config == null)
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

			// Look 1-3 tiles ahead depending on current speed so the cart never hits an un-dug wall
			// or launches off the end of an upward 45-degree ramp before the next track is placed.
			int frontProbeTileX = (int)Math.Floor((magnetPos.X + (14f + Math.Abs(player.velocity.X)) * digDirX) / 16f);
			int maxSteps = Math.Clamp(Math.Abs(frontProbeTileX - currentTile.X) + 1, 1, 3);
			float maxDigSpeedPxPerTick = config.DiggingSpeedTracksPerSecond * 16f / 60f;
			bool playedReinforceSound = false;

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

				if (effectiveDigDirY == 0 && TryFollowExistingTrack(currentTile, digDirX, out Point followedTrack))
				{
					currentTile = followedTrack;
					continue;
				}

				Point nextTile = new Point(currentTile.X + digDirX, currentTile.Y + effectiveDigDirY);
				DigStepResult result = TryDigAndPlaceStep(player, currentTile, nextTile, effectiveDigDirY, config);

				if (result == DigStepResult.Blocked)
				{
					break;
				}

				if (result == DigStepResult.Placed)
				{
					player.velocity.X = MathHelper.Clamp(player.velocity.X, -maxDigSpeedPxPerTick, maxDigSpeedPxPerTick);
				}

				currentTile = nextTile;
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
			int tunnelHeight = GetTunnelHeight(digDirY);
			bool reinforcedAny = false;

			for (int d = 0; d <= scanForward; d++)
			{
				int sx = startTile.X + digDirX * d;
				int sy = startTile.Y + digDirY * d;
				int colBottom = sy;
				int colTop = sy - (tunnelHeight - 1);

				// Reinforce the roof (+1 block above the tunnel) and floor (+1 block below the track).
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

			int tunnelHeight = GetTunnelHeight(digDirY);
			int colBottom = targetTile.Y;
			int colTop = targetTile.Y - (tunnelHeight - 1);

			if (!WorldGen.InWorld(targetTile.X, targetTile.Y, WorldBorderMargin) ||
				colTop < WorldBorderMargin ||
				colBottom >= Main.maxTilesY - WorldBorderMargin)
			{
				return DigStepResult.Blocked;
			}

			// Ensure the roof directly above the column we are about to mine is not an un-reinforced falling block.
			if (config.ReinforceLooseTiles)
			{
				Tile roofTile = Framing.GetTileSafely(targetTile.X, colTop - 1);
				if (IsReinforceableLooseTile(roofTile))
				{
					TryReinforceLooseTile(player, targetTile.X, colTop - 1, config);
					roofTile = Framing.GetTileSafely(targetTile.X, colTop - 1);
					if (IsReinforceableLooseTile(roofTile))
					{
						return DigStepResult.Blocked;
					}
				}
			}

			bool targetAlreadyHasTrack = IsTrack(targetTile);

			for (int y = colTop; y <= colBottom; y++)
			{
				if (IsTrack(new Point(targetTile.X, y)))
				{
					continue;
				}

				if (!CanSafelyModifyTile(targetTile.X, y, allowLooseTile: config.ReinforceLooseTiles))
				{
					return DigStepResult.Blocked;
				}

				if (config.RespectPickaxePower && !HasPickPower(player, targetTile.X, y))
				{
					return DigStepResult.Blocked;
				}
			}

			Item trackItem = null;
			if (!targetAlreadyHasTrack)
			{
				trackItem = FindItemInInventory(player, ItemID.MinecartTrack, config.UseTracksFromVoidBag);
				if (trackItem == null)
				{
					return DigStepResult.Blocked;
				}
			}

			// Mine top-to-bottom so loose tiles inside the tunnel are cleared safely under the reinforced roof.
			// Existing tracks in the column are preserved so branching off or crossing lines forms clean junctions.
			for (int y = colTop; y <= colBottom; y++)
			{
				if (IsTrack(new Point(targetTile.X, y)))
				{
					continue;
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

		private static int GetTunnelHeight(int digDirY)
		{
			return digDirY == 1 ? DownwardTunnelHeight : FlatAndUpTunnelHeight;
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
				Minecart.TryFittingTileOrientation(startCoords, expectedStartLeft, expectedStartRight);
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
