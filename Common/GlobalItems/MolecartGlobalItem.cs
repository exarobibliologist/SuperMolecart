using System.Collections.Generic;
using Microsoft.Xna.Framework;
using SuperMolecart.Common.Configs;
using Terraria;
using Terraria.ID;
using Terraria.Localization;
using Terraria.ModLoader;

namespace SuperMolecart.Common.GlobalItems
{
	public class MolecartGlobalItem : GlobalItem
	{
		public static LocalizedText EnhancedTooltip { get; private set; }

		public override void SetStaticDefaults()
		{
			EnhancedTooltip = Mod.GetLocalization($"{nameof(MolecartGlobalItem)}.EnhancedTooltip");
		}

		public override bool AppliesToEntity(Item entity, bool lateInstantiation)
		{
			if (entity.type == ItemID.DiggingMoleMinecart)
			{
				return true;
			}

			return entity.mountType >= 0 &&
				entity.mountType < MountID.Sets.Cart.Length &&
				MountID.Sets.Cart[entity.mountType];
		}

		public override void ModifyTooltips(Item item, List<TooltipLine> tooltips)
		{
			if (item.type != ItemID.DiggingMoleMinecart && MolecartConfig.Instance?.AnyMinecartActsAsMolecart != true)
			{
				return;
			}

			tooltips.Add(new TooltipLine(Mod, "SuperMolecartEnhanced", EnhancedTooltip.Value)
			{
				OverrideColor = new Color(255, 220, 110)
			});
		}
	}
}
