using System.Diagnostics;
using HarmonyLib;

namespace ChemicalOptimizations
{
    [HarmonyPatch(typeof(WaterHelper), nameof(WaterHelper.EmptyContainer))]
    public class EmptyWaterOptimization
    {
        // ~10x faster than the original version, the only change is that liquid changes skip verification
        static bool Prefix(GameItem gameItem)
        {
            if (!ModEntry.bool_configs["optimize_empty_water"].Value) return true;

            if (!gameItem.IsTag("LIQUID_CONTAINER_TAG")) return false;

            foreach (Liquid liquid in Liquid.Liquids) {
                gameItem.ModifyTag(liquid.currentPart, (tag) => tag.Enable().SetInt(0), true);
            }

            gameItem.unitValue = 0;
            WaterFeatureHelper.UpdateWaterFeature(gameItem, true);

            WaterFeatureHelper.GetWaterFeature(gameItem).SetExposed(false);
            gameItem.DisableTag("STRIP_TESTED_TAG", false);

            SpriteHelper.UpdateWaterContainerSprite(gameItem);

            return false;
        }
    }
}