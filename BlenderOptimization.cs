using System.Diagnostics;
using LiquidLibrary;
using HarmonyLib;
using System.Collections.Generic;
using System;

namespace ChemicalOptimizations
{
    [HarmonyPatch(typeof(MachineBlender), "BlendContents")]
    public static class BlenderOptimization
    {

        // The main reason this is faster is it caches liquid entries and sets them all at the end. Since the updates are validated setting tags takes a very long time
        static bool Prefix(GameItem machine, GameGridInventory inputGrid, GameSlotInventory containerSlot, GameItem except, ref bool __result)
        {
            if (!ModEntry.bool_configs["optimize_blender"].Value) return true;

            __result = false;

            if (machine == null || inputGrid == null || containerSlot == null) return false;
            if (containerSlot.childItem == null) return false;

            GameItem container = containerSlot.childItem;

            // Cache liquid counts instead of accessing and updating tags every time they change
            int capacity = container.ReadTagInt("LIQUID_CONTAINER_CAPACITY");
            (Dictionary<Liquid, int> contents_dict, int total_contents) = ModLiquidLibrary.GetLiquidPartsInfo(container);
            int initial_contents = total_contents;

            if (total_contents >= capacity) return false;

            // Calculate how much of the material is actually retained
            double blender_loss = MachineBlender.GetLoss(machine) / 100d;
            double blender_reatined = 1d - blender_loss;

            // Keep track of which liquids were actually modified so you don't set any more tags than necessary
            Dictionary<Liquid, int> modified_contents = [];

            foreach (GameItem item in inputGrid.childItems)
            {
                if (total_contents >= capacity) break;
                if (item == except || !item.IsTag("BLENDABLE_TAG")) continue;

                int remaining_capacity = capacity - total_contents;

                // Get the contents of the item being processed
                Dictionary<Liquid, int> item_contents_dict = [];
                int item_total_contents = 0;
                foreach (Liquid liquid in Liquid.Liquids)
                {
                    int liquid_content = (int) Math.Round(item.ReadTagInt(liquid.currentPart) * blender_reatined, MidpointRounding.AwayFromZero);
                    if (liquid_content > 0)
                    {
                        item_total_contents += liquid_content;
                        item_contents_dict.Add(liquid, liquid_content);
                    }
                }

                // Add the liquids from the item to the container, but only enough to at most fill the container
                double retained = (double) Math.Min(item_total_contents, remaining_capacity) / item_total_contents;
                // keeps track of how much extra liquid hasn't been added
                double fraction = 0.0;
                foreach (Liquid liquid in item_contents_dict.Keys)
                {
                    double to_add = item_contents_dict[liquid] * retained + fraction;
                    int actual_add = (int) Math.Round(to_add);
                    fraction = to_add - actual_add;

                    if (!modified_contents.ContainsKey(liquid)) modified_contents.Add(liquid, contents_dict[liquid]);
                    modified_contents[liquid] += actual_add;
                    total_contents += actual_add;
                }

                // Destroying items takes a significant portion of the time, ~10-50%
                item.Destroy();

                __result = true;
            }

            // This function takes anywhere from 50-90% of the time because setting tags is so slow
            // Along with destroying items, it takes almost all of the time
            ModLiquidLibrary.SetContainerContentsNoRemove(container, modified_contents, true);
            WaterFeatureHelper.UpdateWaterFeature(container, false);
            SpriteHelper.UpdateWaterContainerSprite(container);

            if (total_contents <= 0) return false;
            int content_diff = total_contents - initial_contents;
            if (content_diff <= 0) return false;

            double container_initial_temp = container.ReadTagDouble("CONTAINER_TEMP_TAG");
            container.ModifyTag("CONTAINER_TEMP_TAG", (state) => state.SetDouble(
                (container_initial_temp * initial_contents + content_diff * 26d) / total_contents
            ));

            return false;
        }
    }
}