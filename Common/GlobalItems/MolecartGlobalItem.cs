using System.Collections.Generic;
using Microsoft.Xna.Framework;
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
			return entity.type == ItemID.DiggingMoleMinecart;
		}

		public override void ModifyTooltips(Item item, List<TooltipLine> tooltips)
		{
			tooltips.Add(new TooltipLine(Mod, "SuperMolecartEnhanced", EnhancedTooltip.Value)
			{
				OverrideColor = new Color(255, 220, 110)
			});
		}
	}
}
