using System;
using System.Collections.Generic;
using System.Diagnostics;
using Random = UnityEngine.Random;
using HarmonyLib;
using LiquidLibrary;
using UnityEngine;
using System.ComponentModel;
using System.Data;
using System.Runtime.CompilerServices;

namespace ChemicalOptimizations
{
    // Grouped this and handle filter in with addwater because it's used by add water
    [HarmonyPatch(typeof(WaterHelper), "RollNearLowerEdge")]
    public static class RollLowerEdgeOptimization
    {
        // This version is about 2-3x faster than the original on average.
        // It saves an insignificant amount of time but its still here because i forgot to check how long the function even took before trying to optimize it :D
        public static int Roll(int high, int low)
        {
            int range = high - low;
            double roll = Random.value;

            // This is an approximation of the original function
            // Math.Pow is unbearably slow, so use exponents that are powers of 2 so this works
            // b = roll ^ 8
            // c = roll ^ 64
            double b = roll * roll;
            b *= b;
            b *= b;
            double c = b * b;
            c *= c;
            c *= c;

            return low + (int) (range * (roll * 0.3 + b * 0.1 + c * 0.6));
        }

        public static bool Prefix(int high, int low, ref int __result)
        {
            if (!ModEntry.bool_configs["optimize_add_water"].Value) return true;
            __result = Roll(high, low);
            return false;
        }
    }

    [HarmonyPatch(typeof(WaterHelper), nameof(WaterHelper.HandleFilter))]
    public static class FilterOptimization
    {
        // Seems to increase performance by ~5x
        static bool Prefix(string identifier, int amount, GameItem filter, ref int __result)
        {
            if (!ModEntry.bool_configs["optimize_add_water"].Value) return true;

            __result = 0;
            if (amount <= 0) return false;

            __result = amount;
            if (filter == null) return false;

            if (filter.identifier == "uv_filter")
            {
                switch (identifier)
                {
                case "microbe":
                case "catalytic_culture":
                    __result = 0;
                    return false;
                default:
                    return false;
                }
            } else
            {
                if (!filter.IsTag("WATER_FILTER")) return false;

                int durability = DurabilityHelper.GetRealDurability(filter);
                if (durability <= 0 || identifier == "microbe") return false;

                // Don't loop through liquids, thats why we have LiquidDict
                if(!Liquid.LiquidDict.TryGetValue(identifier, out Liquid liquid)) return false;

                int filter_size = filter.ReadTagInt("FILTER_SIZE_TAG");
                if (filter_size > liquid.particleSize) return false;

                // Instead of looping, calculate the amount of material removed
                int target_count = (int) (amount * liquid.filterMinimumPurity);
                int target_removed = amount - target_count;

                // Number of simulated loops
                int loops = (int) Math.Min(Math.Ceiling((double) durability / liquid.filterDurabilityUsage),
                    Math.Ceiling((double) target_removed / liquid.filterVolumeRemoved));
                
                int count_removed = loops * liquid.filterVolumeRemoved;
                int durability_used = loops * liquid.filterDurabilityUsage;

                DurabilityHelper.ChangeDurability(filter, -durability_used);
                __result = Math.Max(amount - count_removed, target_count);
                return false;
            }
        }
    }

    [HarmonyPatch(typeof(WaterHelper), nameof(WaterHelper.AddWater))]
    public static class AddWaterOptimization
    {
        private static Stopwatch stopwatch;
        internal static ModLog log;

        public static Dictionary<string, float> default_distribution = WaterPremadeHelper.gutterflowContaminantDistribution;
        public static readonly List<Dictionary<string, float>> water_distributions = [default_distribution, default_distribution, WaterPremadeHelper.baseWaterContaminantDistribution,
            WaterPremadeHelper.waterContaminantDistribution, WaterPremadeHelper.rustWaterContaminantDistribution];

        public static readonly Tuple<int, int> default_purity_range = new(3500, 8999);
        public static readonly List<Tuple<int, int>> purity_ranges = [new(9990, 9999), new(9900, 9989), new(9800, 9899), new(9600, 9799), new(9000, 9599)];

        // The game uses current part strings instead of ids, so we have to convert back first
        public static readonly Dictionary<string, string> current_part_to_identifier = new() {{"ORGANIC_WASTE_CURRENT_PART", "organic_waste"},
            {"MICROBE_CURRENT_PART", "microbe"}, {"PHYSICAL_CONTAMINANT_CURRENT_PART", "physical_contaminant"}, {"CHEMICAL_CONTAMINANT_CURRENT_PART", "chemical_contaminant"},
            {"MINERAL_CURRENT_PART", "mineral"}, {"HEAVY_METAL_CURRENT_PART", "heavy_metal"}};

        public static void Init()
        {
            Dictionary<string, float> actual_default = [];
            foreach (string current_part in default_distribution.Keys)
            {
                // If the current part is not in the list, then ignore it since we can't know which liquid it comes from
                if (!current_part_to_identifier.TryGetValue(current_part, out string identifier)) continue;
                actual_default.Add(identifier, default_distribution[current_part]);
            }

            default_distribution = actual_default;

            for (int i = 0; i < water_distributions.Count; i++)
            {
                Dictionary<string, float> distribution = water_distributions[i];
                Dictionary<string, float> actual_distribution = [];
                foreach (string current_part in distribution.Keys)
                {
                    if (!current_part_to_identifier.TryGetValue(current_part, out string identifier)) continue;
                    actual_distribution.Add(identifier, distribution[current_part]);
                }

                water_distributions[i] = actual_distribution;
            }
        }

        // This version is about 2x more performant
        static bool Prefix(GameItem waterContainer, int grade, int addAmount = -1, bool useRange = false, int lowPara = 0, int highPara = 1, bool initWaterFeature = true)
        {
            stopwatch = Stopwatch.StartNew();
            if (!ModEntry.bool_configs["optimize_add_water"].Value) return true;

            if (!waterContainer.IsTag("LIQUID_CONTAINER_TAG")) return false;

            Dictionary<string, float> distribution = (grade < 0 || grade >= water_distributions.Count) ? default_distribution : water_distributions[grade];
            int capacity = waterContainer.ReadTagInt("LIQUID_CONTAINER_CAPACITY");

            (Dictionary<string, int> container_contents, int total_contents) = ModLiquidLibrary.GetLiquidPartsInfoStr(waterContainer);
            addAmount = addAmount == -1 ? capacity - total_contents : Math.Min(capacity - total_contents, addAmount);
            if (addAmount <= 0) return false;

            Tuple<int, int> purity_range = useRange ? new(lowPara, highPara) :
                (grade < 0 || grade >= purity_ranges.Count) ? default_purity_range : purity_ranges[grade];

            int purity = !useRange && grade > 0 && grade < 4 ? RollLowerEdgeOptimization.Roll(purity_range.Item1, purity_range.Item2) :
                RNG.GetRandomInt(purity_range.Item1, purity_range.Item2);

            int water_to_add = (purity * addAmount + 9999) / 10000;
            int contaminant_to_add = addAmount - water_to_add;

            Dictionary<string, int> contaminants_added = [];
            double remainder = 0;
            foreach (string identifier in distribution.Keys)
            {
                double to_add = distribution[identifier] * contaminant_to_add + remainder;
                int actual_to_add = (int) Math.Round(to_add);
                remainder = to_add - actual_to_add;

                contaminants_added.Add(identifier, actual_to_add);
            }

            // Skipped a couple seemingly unnecessary sanity checks here

            bool filter_removed = false;
            GameItem filter_item = WaterHelper.GetFilterItem(waterContainer);
            if (filter_item != null)
            {
                foreach (string identifier in contaminants_added.Keys)
                {
                    int amount = contaminants_added[identifier];
                    contaminants_added[identifier] = WaterHelper.HandleFilter(identifier, amount, null, filter_item);
                    filter_removed = filter_removed || contaminants_added[identifier] != amount;
                }
            }

            // No need to set every liquid, just set the ones that changed
            contaminants_added.Add("water", water_to_add);

            // Don't validate because it's incredibly slow
            foreach (string identifer in contaminants_added.Keys)
            {
                if (contaminants_added[identifer] <= 0) continue;
                waterContainer.ModifyTag(Liquid.GetCurrentPartFromId(identifer), (tag) => tag.SetInt(contaminants_added[identifer] + container_contents[identifer]), true);
            }

            

            if (initWaterFeature)
            {
                // Creating the water feature takes the majority of the time
                int water_purity = (total_contents + addAmount) > 0 ? (container_contents["water"] + water_to_add) * 10000 / (total_contents + addAmount) : 0;
                ItemFeature water_feature = WaterFeatureHelper.GetWaterFeature(waterContainer);
                water_feature.identifier = "CATEGORY_WATER_PURITY";
                water_feature.category = "CATEGORY_WATER_PURITY";
                water_feature.isDisabled = total_contents + addAmount == 0;
                water_feature.isFeatureMatch = true;

                string display_name = WaterFeatureHelper.GetWaterDisplayName(water_purity);
                int purity_index = WaterFeatureHelper.GetPurityArrayIndex(water_purity);

                water_feature.SetPublicDisplay(display_name + " (" + WaterFeatureHelper.WATER_VALUE_DISPLAY[purity_index] + " Purity)");
                water_feature.SetActualDisplay(display_name + " (" + WaterFeatureHelper.WATER_VALUE_DISPLAY[purity_index] + " Purity)");
                water_feature.useCondition = true;
                water_feature.fakeCondition = ItemConditionList.conditionWaterPurity[purity_index];
                water_feature.realCondition = water_feature.fakeCondition;
                water_feature.customIntValue1 = water_purity;
                water_feature.SetExposed(false);

                // The UpdateContainerGoodType uses IsEmpty, so replace it with this because we already know if it is empty
                bool is_household_good = waterContainer.IsGameItemType("HOUSEHOLD_GOOD");
                if (total_contents + addAmount <= 0)
                {
                    waterContainer.RemoveGameItemType("WATER");
                    waterContainer.SetGameItemType("HOUSEHOLD_GOOD");
                }
                else
                {
                    waterContainer.SetGameItemType("WATER");
                    waterContainer.RemoveGameItemType("HOUSEHOLD_GOOD");
                }

                if (is_household_good != waterContainer.IsGameItemType("HOUSEHOLD_GOOD") && waterContainer.IsRootedInBackInv() && (waterContainer.parentInventory == null || waterContainer.parentInventory.GetParentItem() == null))
                {
                    waterContainer.RemoveFeatureRelatedToEvent();
                    waterContainer.AddFeatureRelatedToEvent();
                }

                waterContainer.unitValue = WaterFeatureHelper.GetWaterPrice(total_contents + addAmount);
                if (ItemMouseDragHandler.current.GetCurrentItem() != waterContainer &&
                    (ItemMultiSelectHandler.current == null || !ItemMultiSelectHandler.current.IsGroupDraggingItem(waterContainer)))
                {
                    SpriteHelper.UpdateWaterContainerSprite(waterContainer);
                }

                if (filter_removed)
                {
                    // I suppose this estimates the predicted purity after filling the bottle?
                    int volume = total_contents + addAmount;
                    int actual_purity = total_contents > 0 ? WaterFeatureHelper.GetWaterFeature(waterContainer).customIntValue1 : 0;
                    int presumed_purity = (total_contents * actual_purity + water_to_add * 10000) / volume;
                    WaterFeatureHelper.SetPresumedPurity(waterContainer, presumed_purity);
                }
            }

            return false;
        }
    }
}