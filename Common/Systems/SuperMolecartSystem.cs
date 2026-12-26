using System;
using SuperMolecart.Common.Configs;
using Terraria;
using Terraria.ID;
using Terraria.ModLoader;

namespace SuperMolecart.Common.Systems
{
	public class SuperMolecartSystem : ModSystem
	{
		private static bool _savedVanillaMountStats;
		private static float _vanillaRunSpeed;
		private static float _vanillaDashSpeed;
		private static float _vanillaAcceleration;

		public override void Load()
		{
			On_Player.TryUsingDiggerCart += OnTryUsingDiggerCart;
		}

		public override void Unload()
		{
			On_Player.TryUsingDiggerCart -= OnTryUsingDiggerCart;
			RestoreVanillaMountStats();
			MolecartTorchSpreader.ClearCache();
		}

		public override void PostSetupContent()
		{
			SaveVanillaMountStats();
			ApplyMountStats();
		}

		private static void OnTryUsingDiggerCart(On_Player.orig_TryUsingDiggerCart orig, Player self)
		{
			EnhancedMolecartDigger.TryUsingDiggerCart(self);
		}

		private static void SaveVanillaMountStats()
		{
			if (_savedVanillaMountStats || !TryGetMolecartMountData(out Mount.MountData data))
			{
				return;
			}

			_vanillaRunSpeed = data.runSpeed;
			_vanillaDashSpeed = data.dashSpeed;
			_vanillaAcceleration = data.acceleration;
			_savedVanillaMountStats = true;
		}

		public static void ApplyMountStats()
		{
			if (!TryGetMolecartMountData(out Mount.MountData data))
			{
				return;
			}

			MolecartConfig config = MolecartConfig.Instance;
			if (config == null)
			{
				return;
			}

			float digSpeedPxPerTick = config.DiggingSpeedTracksPerSecond * 16f / 60f;
			float targetRunSpeed = Math.Max(config.MaxCartRunSpeed, digSpeedPxPerTick);

			data.runSpeed = targetRunSpeed;
			data.dashSpeed = targetRunSpeed;
			data.acceleration = config.CartAcceleration;
		}

		private static void RestoreVanillaMountStats()
		{
			if (!_savedVanillaMountStats || !TryGetMolecartMountData(out Mount.MountData data))
			{
				return;
			}

			data.runSpeed = _vanillaRunSpeed;
			data.dashSpeed = _vanillaDashSpeed;
			data.acceleration = _vanillaAcceleration;
			_savedVanillaMountStats = false;
		}

		private static bool TryGetMolecartMountData(out Mount.MountData data)
		{
			data = null;
			if (Mount.mounts == null || Mount.mounts.Length <= MountID.DiggingMoleMinecart)
			{
				return false;
			}

			data = Mount.mounts[MountID.DiggingMoleMinecart];
			return data != null;
		}
	}
}
