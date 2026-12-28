using System.ComponentModel;
using SuperMolecart.Common.Systems;
using Terraria.ID;
using Terraria.ModLoader.Config;

namespace SuperMolecart.Common.Configs
{
	public enum ReinforcementBlockType
	{
		Stone,
		Dirt,
		Sandstone,
		GrayBrick
	}

	public class MolecartConfig : ModConfig
	{
		public static MolecartConfig Instance;

		public override ConfigScope Mode => ConfigScope.ServerSide;

		[Header("Movement")]
		[DefaultValue(true)]
		public bool AllowDiggingAnywhere;

		[DefaultValue(true)]
		public bool EnableDiagonalDigging;

		[Range(2f, 30f)]
		[Increment(0.5f)]
		[DefaultValue(12f)]
		public float DiggingSpeedTracksPerSecond;

		[Range(6f, 25f)]
		[Increment(0.5f)]
		[DefaultValue(13f)]
		public float MaxCartRunSpeed;

		[Range(0.02f, 0.25f)]
		[Increment(0.01f)]
		[DefaultValue(0.08f)]
		public float CartAcceleration;

		[DefaultValue(true)]
		public bool RespectPickaxePower;

		[DefaultValue(true)]
		public bool CutDownTrees;

		[DefaultValue(true)]
		public bool UseTracksFromVoidBag;

		[Range(0, 4)]
		[Increment(1)]
		[Slider]
		[DefaultValue(2)]
		public int CeilingClearance;

		[Range(0, 4)]
		[Increment(1)]
		[Slider]
		[DefaultValue(2)]
		public int FloorClearance;

		[Header("Reinforcement")]
		[DefaultValue(true)]
		public bool ReinforceLooseTiles;

		[Range(2, 6)]
		[Increment(1)]
		[Slider]
		[DefaultValue(3)]
		public int ScanForwardDistance;

		[DefaultValue(ReinforcementBlockType.Stone)]
		public ReinforcementBlockType ReinforcementBlock;

		[DefaultValue(false)]
		public bool ReinforceInteriorToo;

		[DefaultValue(false)]
		public bool ConsumeReinforcementBlocks;

		[Header("Torches")]
		[DefaultValue(true)]
		public bool AutoPlaceTorches;

		[Range(4, 16)]
		[Increment(1)]
		[Slider]
		[DefaultValue(8)]
		public int TorchSpacing;

		[Range(0, 6)]
		[Increment(1)]
		[Slider]
		[DefaultValue(0)]
		public int TorchExtraReach;

		[Header("Cheats")]
		[DefaultValue(false)]
		public bool AnyMinecartActsAsMolecart;

		public override void OnChanged()
		{
			SuperMolecartSystem.ApplyMountStats();
		}

		public ushort GetReinforcementTileType()
		{
			return ReinforcementBlock switch
			{
				ReinforcementBlockType.Dirt => TileID.Dirt,
				ReinforcementBlockType.Sandstone => TileID.Sandstone,
				ReinforcementBlockType.GrayBrick => TileID.GrayBrick,
				_ => TileID.Stone,
			};
		}

		public int GetReinforcementItemType()
		{
			return ReinforcementBlock switch
			{
				ReinforcementBlockType.Dirt => ItemID.DirtBlock,
				ReinforcementBlockType.Sandstone => ItemID.Sandstone,
				ReinforcementBlockType.GrayBrick => ItemID.GrayBrick,
				_ => ItemID.StoneBlock,
			};
		}

		public int GetReinforcementDustType()
		{
			return ReinforcementBlock switch
			{
				ReinforcementBlockType.Dirt => DustID.Dirt,
				ReinforcementBlockType.Sandstone => DustID.Sand,
				_ => DustID.Stone,
			};
		}
	}
}
