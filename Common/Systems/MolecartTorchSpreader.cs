using System;
using System.Collections.Generic;
using Microsoft.Xna.Framework;
using SuperMolecart.Common.Configs;
using Terraria;
using Terraria.ID;

namespace SuperMolecart.Common.Systems
{
	public static class MolecartTorchSpreader
	{
		private const int WorldBorderMargin = 42;
		private const int MaxTorchesPerStep = 4;

		private static readonly List<Point> ExistingTorches = new List<Point>(32);

		public static void ClearCache()
		{
			ExistingTorches.Clear();
		}

		public static void TrySpreadTorches(Player player, MolecartConfig config)
		{
			Item torchItem = FindTorchItem(player, config.UseTracksFromVoidBag);
			if (torchItem == null)
			{
				return;
			}

			int spacing = Math.Clamp(config.TorchSpacing, 4, 16);
			int extraReach = Math.Clamp(config.TorchExtraReach, 0, 6);
			int rangeX = Player.tileRangeX + player.blockRange + torchItem.tileBoost + extraReach;
			int rangeY = Player.tileRangeY + player.blockRange + torchItem.tileBoost + extraReach;

			int startX = Math.Clamp((int)(player.position.X / 16f) - rangeX + 1, WorldBorderMargin, Main.maxTilesX - WorldBorderMargin);
			int endX = Math.Clamp((int)((player.position.X + player.width) / 16f) + rangeX - 1, WorldBorderMargin, Main.maxTilesX - WorldBorderMargin);
			int startY = Math.Clamp((int)(player.position.Y / 16f) - rangeY + 1, WorldBorderMargin, Main.maxTilesY - WorldBorderMargin);
			int endY = Math.Clamp((int)((player.position.Y + player.height) / 16f) + rangeY - 2, WorldBorderMargin, Main.maxTilesY - WorldBorderMargin);

			if (startX > endX || startY > endY)
			{
				return;
			}

			CollectExistingTorches(startX, endX, startY, endY, spacing);

			for (int placed = 0; placed < MaxTorchesPerStep; placed++)
			{
				if (torchItem == null || torchItem.stack <= 0 || torchItem.createTile < 0 || !TileID.Sets.Torch[torchItem.createTile])
				{
					torchItem = FindTorchItem(player, config.UseTracksFromVoidBag);
					if (torchItem == null)
					{
						break;
					}
				}

				bool canPlaceInWater = ItemID.Sets.WaterTorches[player.BiomeTorchHoldStyle(torchItem.type)];

				if (!TryFindFarthestTorchSpot(player.Center, startX, endX, startY, endY, spacing, canPlaceInWater, out Point spot))
				{
					break;
				}

				if (!TryPlaceTorch(player, torchItem, spot.X, spot.Y))
				{
					break;
				}

				ExistingTorches.Add(spot);
			}

			ExistingTorches.Clear();
		}

		private static void CollectExistingTorches(int startX, int endX, int startY, int endY, int spacing)
		{
			ExistingTorches.Clear();

			int scanMinX = Math.Max(1, startX - spacing);
			int scanMaxX = Math.Min(Main.maxTilesX - 2, endX + spacing);
			int scanMinY = Math.Max(1, startY - spacing);
			int scanMaxY = Math.Min(Main.maxTilesY - 2, endY + spacing);

			for (int x = scanMinX; x <= scanMaxX; x++)
			{
				for (int y = scanMinY; y <= scanMaxY; y++)
				{
					Tile tile = Framing.GetTileSafely(x, y);
					if (tile.HasTile && TileID.Sets.Torch[tile.TileType])
					{
						ExistingTorches.Add(new Point(x, y));
					}
				}
			}
		}

		private static bool TryFindFarthestTorchSpot(
			Vector2 playerCenter,
			int startX,
			int endX,
			int startY,
			int endY,
			int spacing,
			bool canPlaceInWater,
			out Point bestSpot)
		{
			bestSpot = Point.Zero;
			float bestDistSq = -1f;

			for (int x = startX; x <= endX; x++)
			{
				for (int y = startY; y <= endY; y++)
				{
					if (HasNearbyTorch(x, y, spacing))
					{
						continue;
					}

					if (!CanPlaceTorchAt(x, y, canPlaceInWater))
					{
						continue;
					}

					Vector2 tileCenter = new Vector2(x * 16f + 8f, y * 16f + 8f);
					float distSq = Vector2.DistanceSquared(tileCenter, playerCenter);
					if (distSq > bestDistSq)
					{
						bestDistSq = distSq;
						bestSpot = new Point(x, y);
					}
				}
			}

			return bestDistSq >= 0f;
		}

		private static bool HasNearbyTorch(int x, int y, int spacing)
		{
			for (int i = 0; i < ExistingTorches.Count; i++)
			{
				Point existing = ExistingTorches[i];
				if (Math.Abs(existing.X - x) <= spacing && Math.Abs(existing.Y - y) <= spacing)
				{
					return true;
				}
			}

			return false;
		}

		private static bool CanPlaceTorchAt(int x, int y, bool canPlaceInWater)
		{
			Tile tile = Framing.GetTileSafely(x, y);

			if (tile.HasTile)
			{
				ushort type = tile.TileType;
				if (type == TileID.MinecartTrack || TileID.Sets.Torch[type])
				{
					return false;
				}

				bool replaceablePlant = TileID.Sets.BreakableWhenPlacing[type] ||
					(Main.tileCut[type] && type != TileID.ImmatureHerbs && type != TileID.MatureHerbs);

				if (!replaceablePlant)
				{
					return false;
				}
			}

			if (tile.LiquidAmount > 0)
			{
				if (tile.LiquidType == LiquidID.Lava || !canPlaceInWater)
				{
					return false;
				}
			}

			// Matches vanilla SmartCursorHelper.Step_Torch anchor rules:
			// background wall, solid/beam/tree side wall (left or right), or flat solid floor/platform below.
			if (tile.WallType > 0)
			{
				return true;
			}

			Tile left = Framing.GetTileSafely(x - 1, y);
			if (IsValidLeftAnchor(left, x - 1, y))
			{
				return true;
			}

			Tile right = Framing.GetTileSafely(x + 1, y);
			if (IsValidRightAnchor(right, x + 1, y))
			{
				return true;
			}

			Tile below = Framing.GetTileSafely(x, y + 1);
			if (IsValidBottomAnchor(below))
			{
				return true;
			}

			return false;
		}

		private static bool IsValidLeftAnchor(Tile tile, int x, int y)
		{
			if (!tile.HasTile)
			{
				return false;
			}

			if (tile.Slope != SlopeType.Solid && (int)tile.Slope % 2 == 1)
			{
				return false;
			}

			return IsValidSideAnchorType(tile.TileType, x, y);
		}

		private static bool IsValidRightAnchor(Tile tile, int x, int y)
		{
			if (!tile.HasTile)
			{
				return false;
			}

			if (tile.Slope != SlopeType.Solid && (int)tile.Slope % 2 == 0)
			{
				return false;
			}

			return IsValidSideAnchorType(tile.TileType, x, y);
		}

		private static bool IsValidSideAnchorType(ushort type, int x, int y)
		{
			if (Main.tileSolid[type] && !Main.tileNoAttach[type] && !Main.tileSolidTop[type] && !TileID.Sets.NotReallySolid[type])
			{
				return true;
			}

			if (TileID.Sets.IsBeam[type])
			{
				return true;
			}

			if (WorldGen.IsTreeType(type))
			{
				Tile above = Framing.GetTileSafely(x, y - 1);
				Tile below = Framing.GetTileSafely(x, y + 1);
				if (above.HasTile && below.HasTile && WorldGen.IsTreeType(above.TileType) && WorldGen.IsTreeType(below.TileType))
				{
					return true;
				}
			}

			return false;
		}

		private static bool IsValidBottomAnchor(Tile tile)
		{
			if (!tile.HasTile || tile.IsHalfBlock || tile.Slope != SlopeType.Solid)
			{
				return false;
			}

			ushort type = tile.TileType;
			if (!Main.tileSolid[type] || Main.tileNoAttach[type] || TileID.Sets.NotReallySolid[type])
			{
				return false;
			}

			if (Main.tileSolidTop[type] && !TileID.Sets.Platforms[type])
			{
				return false;
			}

			return true;
		}

		private static bool TryPlaceTorch(Player player, Item torchItem, int x, int y)
		{
			int tileType = torchItem.createTile;
			int placeStyle = torchItem.placeStyle;
			if (player.UsingBiomeTorches && tileType == TileID.Torches)
			{
				player.BiomeTorchPlaceStyle(ref tileType, ref placeStyle);
			}

			Tile targetTile = Framing.GetTileSafely(x, y);
			if (targetTile.HasTile)
			{
				WorldGen.KillTile(x, y);
				if (Main.netMode == NetmodeID.MultiplayerClient)
				{
					NetMessage.SendData(MessageID.TileManipulation, -1, -1, null, 0, x, y);
				}
			}

			if (!WorldGen.PlaceTile(x, y, tileType, mute: false, forced: false, plr: Main.myPlayer, style: placeStyle))
			{
				return false;
			}

			if (Main.netMode == NetmodeID.MultiplayerClient)
			{
				NetMessage.SendData(MessageID.TileManipulation, -1, -1, null, 1, x, y, tileType, placeStyle);
			}

			torchItem.stack--;
			if (torchItem.stack <= 0)
			{
				torchItem.TurnToAir();
			}

			return true;
		}

		private static Item FindTorchItem(Player player, bool includeVoidBag)
		{
			for (int i = 0; i < 58; i++)
			{
				if (player.selectedItem != i || (player.itemAnimation <= 0 && player.reuseDelay <= 0 && player.itemTime <= 0))
				{
					Item item = player.inventory[i];
					if (IsValidTorchItem(item))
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
					if (IsValidTorchItem(item))
					{
						return item;
					}
				}
			}

			return null;
		}

		private static bool IsValidTorchItem(Item item)
		{
			return item != null && item.stack > 0 && item.createTile >= 0 && TileID.Sets.Torch[item.createTile];
		}
	}
}
