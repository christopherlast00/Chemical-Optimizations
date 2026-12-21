using System;
using System.Collections.Generic;
using System.Diagnostics;
using HarmonyLib;
using LiquidLibrary;
using LiquidLibrary.ReactionTypes;
using UnityEngine;

namespace ChemicalOptimizations
{
    // After updating the liquid library, this function is now about 2x faster than the original, even when reactions are settled
    [HarmonyPatch(typeof(ChemicalHelper), nameof(ChemicalHelper.HandleTemperatureReaction))]
    public static class ReactionOptimization
    {
        private static readonly List<GenericLiquidReaction> reaction_replacements = [];
        private static bool is_enabled = false;
        public static bool IsEnabled {
            get{ return is_enabled; }
        }

        public static readonly List<string> charrable_liquids = ["plant_matter", "starch", "sugar"];

        private static readonly GenericLiquidReaction.GetLiquidContentType GetLiquidContent = GenericLiquidReaction.GetLiquidContent;
        private static readonly GenericLiquidReaction.SetLiquidContentType SetLiquidContent = GenericLiquidReaction.SetLiquidContent;
        private static readonly GenericLiquidReaction.ChangeLiquidContentType ChangeLiquidContent = GenericLiquidReaction.ChangeLiquidContent;

        internal static void AddReactions()
        {
            if (!is_enabled)
            {
                is_enabled = true;
                LiquidReactionHandler.RegisterReactions([..reaction_replacements]);
            }
        }

        internal static void RemoveReactions()
        {
            if (is_enabled)
            {
                is_enabled = false;
                LiquidReactionHandler.RemoveReactions([..reaction_replacements]);
            }
        }


        private static int MicrobeAlcoholReaction (GameItem container, int capacity, ref int total_contents,
            ref Dictionary<Liquid, int> container_contents, Dictionary<Liquid, int> initial_contents, ref double container_temp)
        {
            Liquid microbe = Liquid.GetLiquidFromId("microbe");
            Liquid alcohol = Liquid.GetLiquidFromId("alcohol");

            int alcohol_content = GetLiquidContent(container_contents, initial_contents, alcohol);
            int microbe_content = GetLiquidContent(container_contents, initial_contents, microbe);

            if ((double) alcohol_content / total_contents < 0.4) return 0;
            if (alcohol_content == 0 || microbe_content == 0) return 0;

            int to_remove = Math.Min(alcohol_content, microbe_content);
            total_contents -= to_remove;
            ChangeLiquidContent(ref container_contents, initial_contents, microbe, -to_remove);

            return 1;
        }

        private static int NomoreReaction (GameItem container, int capacity, ref int total_contents,
            ref Dictionary<Liquid, int> container_contents, Dictionary<Liquid, int> initial_contents, ref double container_temp)
        {
            if (container_temp < 45 || container_temp > 55) return 0;

            Liquid dream_cap = Liquid.GetLiquidFromId("dream_cap_extract");
            Liquid reducing_agent = Liquid.GetLiquidFromId("reducing_agent");
            int lipobond_content = GetLiquidContent(container_contents, initial_contents, Liquid.GetLiquidFromId("lipobond_agent"));
            int alcohol_content = GetLiquidContent(container_contents, initial_contents, Liquid.GetLiquidFromId("alcohol"));
            int dream_cap_content = GetLiquidContent(container_contents, initial_contents, dream_cap);
            int reducing_agent_content = GetLiquidContent(container_contents, initial_contents, reducing_agent);
            
            if (dream_cap_content <= 0 || reducing_agent_content <= 0 || lipobond_content <= 0) return 0;
            if ((double) alcohol_content / total_contents < 0.1) return 0;

            double reaction_percent = container_temp >= 50 ? 0.1 : 0.05;
            reaction_percent *= Math.Min(1, lipobond_content * 4d / dream_cap_content);
            int max_reaction = Math.Min(dream_cap_content, reducing_agent_content);

            int to_process = (int) Math.Round(reaction_percent * max_reaction);
            to_process = Math.Min(Math.Max(to_process, 100), max_reaction);

            ChangeLiquidContent(ref container_contents, initial_contents, dream_cap, -to_process);
            ChangeLiquidContent(ref container_contents, initial_contents, reducing_agent, -to_process);

            int nomore_amount = (int) Math.Round(to_process * 0.6);
            ChangeLiquidContent(ref container_contents, initial_contents, Liquid.GetLiquidFromId("nomore"), nomore_amount);
            ChangeLiquidContent(ref container_contents, initial_contents, Liquid.GetLiquidFromId("debris"), to_process - nomore_amount);

            return 1;
        }

        private static bool CharEarlyReaction (GameItem container, int capacity, int total_contents,
            Dictionary<Liquid, int> container_contents, Dictionary<Liquid, int> initial_contents, double container_temp)
        {
            if (GetLiquidContent(container_contents, initial_contents, Liquid.GetLiquidFromId("char")) <= 0) return false;
            foreach (Liquid liquid in Liquid.Liquids) if (liquid.isEvaporative && GetLiquidContent(container_contents, initial_contents, liquid) > 0) return false;

            return true;
        }

        private static int SaltpeterReaction (GameItem container, int capacity, ref int total_contents,
            ref Dictionary<Liquid, int> container_contents, Dictionary<Liquid, int> initial_contents, ref double container_temp)
        {
            if (container_temp < 20 || container_temp > 40) return 0;

            Liquid organic_waste = Liquid.GetLiquidFromId("organic_waste");
            Liquid mineral = Liquid.GetLiquidFromId("mineral");

            int catalayst_content = GetLiquidContent(container_contents, initial_contents, Liquid.GetLiquidFromId("catalytic_culture"));
            int waste_content = GetLiquidContent(container_contents, initial_contents, organic_waste);
            int mineral_content = GetLiquidContent(container_contents, initial_contents, mineral);

            if (catalayst_content <= 0 || waste_content <= 0 || mineral_content <= 0) return 0;

            double reaction_percent = Math.Min(0.2, catalayst_content * 4 / waste_content);
            int to_process = (int) Math.Round(waste_content * reaction_percent);
            to_process = Math.Max(to_process, Math.Min(waste_content, (int) (50 * reaction_percent)));
            to_process = Math.Min(to_process, (int) Math.Floor(mineral_content * 40d));
            
            if (to_process <= 0) return 0;

            int product = (int) Math.Round(to_process * 0.25);
            int mineral_used = Math.Min(mineral_content, (int) Math.Round(product * 0.1, MidpointRounding.AwayFromZero));

            total_contents -= mineral_used;
            
            ChangeLiquidContent(ref container_contents, initial_contents, Liquid.GetLiquidFromId("saltpeter"), product);
            ChangeLiquidContent(ref container_contents, initial_contents, Liquid.GetLiquidFromId("debris"), to_process - product);
            ChangeLiquidContent(ref container_contents, initial_contents, organic_waste, -to_process);
            ChangeLiquidContent(ref container_contents, initial_contents, mineral, -mineral_used);
            return 1;
        }

        private static int BlackpowderReaction (GameItem container, int capacity, ref int total_contents,
            ref Dictionary<Liquid, int> container_contents, Dictionary<Liquid, int> initial_contents, ref double container_temp)
        {
            Liquid saltpeter = Liquid.GetLiquidFromId("saltpeter");
            Liquid sulfur = Liquid.GetLiquidFromId("sulfur");
            Liquid char_liquid = Liquid.GetLiquidFromId("char");

            int saltpeter_content = GetLiquidContent(container_contents, initial_contents, saltpeter);
            int sulfur_content = GetLiquidContent(container_contents, initial_contents, sulfur);
            int char_content = GetLiquidContent(container_contents, initial_contents, char_liquid);

            int possible_reactions = Math.Min(saltpeter_content / 15, Math.Min(char_content / 3, sulfur_content / 2));
            if (possible_reactions <= 0) return 0;

            int num_reactions = (int) (possible_reactions * 0.2);
            num_reactions = Math.Max(num_reactions, Math.Min(50, possible_reactions));

            ChangeLiquidContent(ref container_contents, initial_contents, Liquid.GetLiquidFromId("black_powder"), 20 * num_reactions);
            ChangeLiquidContent(ref container_contents, initial_contents, saltpeter, -15 * num_reactions);
            ChangeLiquidContent(ref container_contents, initial_contents, sulfur, -3 * num_reactions);
            ChangeLiquidContent(ref container_contents, initial_contents, char_liquid, -2 * num_reactions);

            return 1;
        }

        private static int OrganicWasteMineralization (GameItem container, int capacity, ref int total_contents,
            ref Dictionary<Liquid, int> container_contents, Dictionary<Liquid, int> initial_contents, ref double container_temp)
        {
            Liquid acid_liquid = Liquid.GetLiquidFromId("acid");
            Liquid base_liquid = Liquid.GetLiquidFromId("base");
            Liquid organic_waste = Liquid.GetLiquidFromId("organic_waste");

            int acid_content = GetLiquidContent(container_contents, initial_contents, acid_liquid);
            int base_content = GetLiquidContent(container_contents, initial_contents, base_liquid);
            int waste_content = GetLiquidContent(container_contents, initial_contents, organic_waste);
            
            int disinfectant_content = acid_content + base_content;
            if (disinfectant_content <= 0 || waste_content <= 0) return 0;

            int to_process = Math.Min(waste_content, 40 * disinfectant_content);
            int disinfectant_consumed = (to_process + 39) / 40;
            int acid_consumed = Math.Min(disinfectant_consumed, acid_content);

            total_contents -= disinfectant_consumed + (int) Math.Ceiling(to_process * 0.9);

            ChangeLiquidContent(ref container_contents, initial_contents, acid_liquid, -acid_consumed);
            ChangeLiquidContent(ref container_contents, initial_contents, base_liquid, acid_consumed - disinfectant_consumed);
            ChangeLiquidContent(ref container_contents, initial_contents, organic_waste, -to_process);
            ChangeLiquidContent(ref container_contents, initial_contents, Liquid.GetLiquidFromId("mineral"), to_process / 10);

            return 1;
        }

        private static int AcidBaseMicrobeKill (GameItem container, int capacity, ref int total_contents,
            ref Dictionary<Liquid, int> container_contents, Dictionary<Liquid, int> initial_contents, ref double container_temp)
        {
            Liquid acid_liquid = Liquid.GetLiquidFromId("acid");
            Liquid base_liquid = Liquid.GetLiquidFromId("base");
            Liquid microbes = Liquid.GetLiquidFromId("microbe");

            int acid_content = GetLiquidContent(container_contents, initial_contents, acid_liquid);
            int base_content = GetLiquidContent(container_contents, initial_contents, base_liquid);
            int microbe_content = GetLiquidContent(container_contents, initial_contents, microbes);
            
            int disinfectant_content = acid_content + base_content;
            if (disinfectant_content <= 0 || microbe_content <= 0) return 0;

            int to_process = Math.Min(microbe_content, 20 * disinfectant_content);
            int disinfectant_consumed = (to_process + 99) / 100;
            int acid_consumed = Math.Min(disinfectant_consumed, acid_content);

            total_contents -= disinfectant_consumed + to_process;

            ChangeLiquidContent(ref container_contents, initial_contents, acid_liquid, -acid_consumed);
            ChangeLiquidContent(ref container_contents, initial_contents, base_liquid, acid_consumed - disinfectant_consumed);
            ChangeLiquidContent(ref container_contents, initial_contents, microbes, -to_process);

            return 1;
        }

        private static int StabilizingAgentSedimentation (GameItem container, int capacity, ref int total_contents,
            ref Dictionary<Liquid, int> container_contents, Dictionary<Liquid, int> initial_contents, ref double container_temp)
        {
            Liquid acid_liquid = Liquid.GetLiquidFromId("acid");
            Liquid base_liquid = Liquid.GetLiquidFromId("base");
            Liquid stabilizing_agent = Liquid.GetLiquidFromId("stabilizing_agent");

            int acid_content = GetLiquidContent(container_contents, initial_contents, acid_liquid);
            int base_content = GetLiquidContent(container_contents, initial_contents, base_liquid);
            int stabilizing_content = GetLiquidContent(container_contents, initial_contents, stabilizing_agent);

            int disinfectant_content = acid_content + base_content;
            int possible_reactions = Math.Min(disinfectant_content, stabilizing_content);
            if (possible_reactions <= 0) return 0;

            int to_process = Math.Min(possible_reactions, Math.Max(1000, (int) (possible_reactions * 0.2)));
            int acid_consumed = Math.Min(acid_content, Math.Max(100, (int) (acid_content * 0.05)));
            int base_consumed = Math.Min(base_content, Math.Max(100, (int) (base_content * 0.05)));

            total_contents -= acid_consumed + base_consumed;

            ChangeLiquidContent(ref container_contents, initial_contents, stabilizing_agent, -to_process);
            ChangeLiquidContent(ref container_contents, initial_contents, Liquid.GetLiquidFromId("debris"), to_process);
            ChangeLiquidContent(ref container_contents, initial_contents, acid_liquid, -acid_consumed);
            ChangeLiquidContent(ref container_contents, initial_contents, base_liquid, -base_consumed);

            return 1;
        }

        private static GenericLiquidReaction.ProcessReaction Precipitation(string identifier) =>
            delegate  (GameItem container, int capacity, ref int total_contents,
                ref Dictionary<Liquid, int> container_contents, Dictionary<Liquid, int> initial_contents, ref double container_temp)
            {
                Liquid acid_liquid = Liquid.GetLiquidFromId("acid");
                Liquid base_liquid = Liquid.GetLiquidFromId("base");
                Liquid precipitate = Liquid.GetLiquidFromId(identifier);

                int acid_content = GetLiquidContent(container_contents, initial_contents, acid_liquid);
                int base_content = GetLiquidContent(container_contents, initial_contents, base_liquid);
                int precipitate_content = GetLiquidContent(container_contents, initial_contents, precipitate);

                int diff = Math.Max(acid_content, base_content) - Math.Min(acid_content, base_content);
                int possible_reactions = Math.Min(diff, precipitate_content);
                if (possible_reactions <= 0) return 0;

                int to_process = (int) Math.Max(1, possible_reactions * 0.2);
                int acid_consumed = Math.Min(acid_content, to_process);
                
                total_contents -= to_process;

                ChangeLiquidContent(ref container_contents, initial_contents, acid_liquid, -acid_consumed);
                ChangeLiquidContent(ref container_contents, initial_contents, base_liquid, acid_consumed - to_process);
                ChangeLiquidContent(ref container_contents, initial_contents, precipitate, -to_process);
                ChangeLiquidContent(ref container_contents, initial_contents, Liquid.GetLiquidFromId("debris"), to_process);

                return 1;
            };

        private static int LipobondSedimentation (GameItem container, int capacity, ref int total_contents,
            ref Dictionary<Liquid, int> container_contents, Dictionary<Liquid, int> initial_contents, ref double container_temp)
        {
            Liquid lipobond = Liquid.GetLiquidFromId("lipobond_agent");
            Liquid fat = Liquid.GetLiquidFromId("fat");

            int lipobond_content = GetLiquidContent(container_contents, initial_contents, lipobond);
            int fat_content = GetLiquidContent(container_contents, initial_contents, fat);

            int max_reactions = Math.Min(fat_content, lipobond_content * 8);
            if (max_reactions <= 0) return 0;

            int to_process = Math.Min(max_reactions, Math.Max(1000, (int) (max_reactions * 0.2)));
            int lipobond_consumed = (int) (to_process * 0.125);
            
            total_contents -= to_process;

            ChangeLiquidContent(ref container_contents, initial_contents, lipobond, -lipobond_consumed);
            ChangeLiquidContent(ref container_contents, initial_contents, Liquid.GetLiquidFromId("debris"), lipobond_consumed);
            ChangeLiquidContent(ref container_contents, initial_contents, fat, -to_process);

            return 1;
        }

        private static int AcidBaseNeutralization (GameItem container, int capacity, ref int total_contents,
            ref Dictionary<Liquid, int> container_contents, Dictionary<Liquid, int> initial_contents, ref double container_temp)
        {
            Liquid acid_liquid = Liquid.GetLiquidFromId("acid");
            Liquid base_liquid = Liquid.GetLiquidFromId("base");

            int acid_content = GetLiquidContent(container_contents, initial_contents, acid_liquid);
            int base_content = GetLiquidContent(container_contents, initial_contents, base_liquid);

            if (acid_content <= 0 || base_content <= 0) return 0;

            int max_reactions = Math.Min(acid_content, base_content);
            int to_process = Math.Min(max_reactions, Math.Max(1000, (int) (max_reactions * 0.1)));

            total_contents -= to_process * 2;
            ChangeLiquidContent(ref container_contents, initial_contents, acid_liquid, -to_process);
            ChangeLiquidContent(ref container_contents, initial_contents, base_liquid, -to_process);

            return 1;
        }

        private static int FantaReaction (GameItem container, int capacity, ref int total_contents,
            ref Dictionary<Liquid, int> container_contents, Dictionary<Liquid, int> initial_contents, ref double container_temp)
        {
            if (container_temp < 110 || container_temp > 130) return 0;

            Liquid methylol = Liquid.GetLiquidFromId("methylol");
            Liquid reducing_agent = Liquid.GetLiquidFromId("reducing_agent");

            int methylol_content = GetLiquidContent(container_contents, initial_contents, methylol);
            int reducing_content = GetLiquidContent(container_contents, initial_contents, reducing_agent);
            int stabilizing_content = GetLiquidContent(container_contents, initial_contents, Liquid.GetLiquidFromId("stabilizing_agent"));

            if (methylol_content <= stabilizing_content || reducing_content <= 0) return 0;

            int max_reactions = Math.Min(reducing_content - stabilizing_content, methylol_content);
            int to_process = (int) (max_reactions * (container_temp >= 120 ? 0.025 : 0.15));

            // Many a histiorian has studied it, yet none understood how the fuck it gets the right answer every time
            total_contents -= (int) Math.Ceiling(to_process * 1.75) - (int) Math.Floor(to_process * 0.1);

            ChangeLiquidContent(ref container_contents, initial_contents, methylol, -to_process);
            ChangeLiquidContent(ref container_contents, initial_contents, reducing_agent, -(int) Math.Round(to_process * 0.75));
            ChangeLiquidContent(ref container_contents, initial_contents, Liquid.GetLiquidFromId("fanta"), (int) Math.Round(to_process * 0.1));

            return 1;
        }

        private static int ChlorineReaction (GameItem container, int capacity, ref int total_contents,
            ref Dictionary<Liquid, int> container_contents, Dictionary<Liquid, int> initial_contents, ref double container_temp)
        {
            Liquid chlorine = Liquid.GetLiquidFromId("chlorine");
            Liquid chem_contaminant = Liquid.GetLiquidFromId("chemical_contaminant");
            Liquid microbes = Liquid.GetLiquidFromId("microbe");
            Liquid culture = Liquid.GetLiquidFromId("catalytic_culture");

            int chlorine_content = GetLiquidContent(container_contents, initial_contents, chlorine);
            int chem_content = GetLiquidContent(container_contents, initial_contents, chem_contaminant);
            int microbe_content = GetLiquidContent(container_contents, initial_contents, microbes);
            int water_content = GetLiquidContent(container_contents, initial_contents, Liquid.GetLiquidFromId("water"));
            int culture_content = GetLiquidContent(container_contents, initial_contents, culture);

            if (water_content <= 0 || chlorine_content <= 0) return 0;

            int effective_chlorine = Math.Min(chlorine_content, 15000);
            int max_effect = (int) (effective_chlorine * 5.1);

            int min_chem_content = (int) (total_contents * 0.007);
            int chem_removed = chem_content > min_chem_content ? Math.Min(max_effect, chem_content - min_chem_content) : 0;
            max_effect -= chem_removed;

            int microbes_removed = Math.Min(max_effect, microbe_content);
            max_effect -= microbes_removed;

            int culture_removed = Math.Min(max_effect, culture_content);
            int chlorine_remaining = chlorine_content - effective_chlorine;
            chlorine_remaining = Math.Min(chlorine_remaining, Math.Max(1000, (int) (chlorine_remaining * 0.2)));

            total_contents -= culture_removed + microbes_removed + chem_removed + chlorine_content - chlorine_remaining;

            ChangeLiquidContent(ref container_contents, initial_contents, culture, -culture_removed);
            ChangeLiquidContent(ref container_contents, initial_contents, microbes, -microbes_removed);
            ChangeLiquidContent(ref container_contents, initial_contents, chem_contaminant, -chem_removed);
            SetLiquidContent(ref container_contents, chlorine, chlorine_remaining);

            return 1;
        }

        private static int BoilingReaction (GameItem container, int capacity, ref int total_contents,
            ref Dictionary<Liquid, int> container_contents, Dictionary<Liquid, int> initial_contents, ref double container_temp)
        {
            int change = 0;
            foreach (Liquid liquid in Liquid.Liquids)
            {
                if (!liquid.isEvaporative || liquid.boilingPoint > container_temp) continue;

                int content = GetLiquidContent(container_contents, initial_contents, liquid);
                int to_remove = (int) Math.Min(Math.Max(content * 0.2, 100), content);

                ChangeLiquidContent(ref container_contents, initial_contents, liquid, -to_remove);
                total_contents -= to_remove;
            }
            return change;
        }


        internal static void InitReactions()
        {
            DissipationReaction microbe_heat = new(ModEntry.modIDUpper + "_MICROBE_HEAT", Liquid.GetLiquidFromId("microbe"), 0.2);
            microbe_heat.SetReactionTemperatureSettings(70, 300, 100);
            reaction_replacements.Add(microbe_heat);

            GenericLiquidReaction microbe_alcohol = new(ModEntry.modIDUpper + "_MICROBE_ALCOHOL") { OnProcessReaction = MicrobeAlcoholReaction };
            reaction_replacements.Add(microbe_alcohol);

            DissipationReaction catalytic_culture_heat = new(ModEntry.modIDUpper + "_CATALYTIC_CULTURE_HEAT", Liquid.GetLiquidFromId("catalytic_culture"), 0.2);
            catalytic_culture_heat.SetReactionTemperatureSettings(70, 300, 100);
            reaction_replacements.Add(catalytic_culture_heat);

            DegradationReaction organic_waste_heat = new(ModEntry.modIDUpper + "_ORGANIC_WASTE_HEAT", Liquid.GetLiquidFromId("organic_waste"), 0.15,
                Liquid.GetLiquidFromId("physical_contaminant"), 0.33);
            organic_waste_heat.SetReactionTemperatureSettings(80, 300, 100);
            reaction_replacements.Add(organic_waste_heat);

            CatalystReaction dream_cap_mush = new(ModEntry.modIDUpper + "_DREAM_CAP_MUSH", Liquid.GetLiquidFromId("dream_cap_mush"), Liquid.GetLiquidFromId("alcohol"),
                5, 0.1, 2000, Liquid.GetLiquidFromId("dream_cap_extract"), Liquid.GetLiquidFromId("plant_matter"), 0.5);
            dream_cap_mush.SetReactionTemperatureSettings(40);
            reaction_replacements.Add(dream_cap_mush);

            CatalystReaction nightmare_cap_mush = new(ModEntry.modIDUpper + "_NIGHTMARE_CAP_MUSH", Liquid.GetLiquidFromId("nightmare_cap_mush"), Liquid.GetLiquidFromId("alcohol"),
                5, 0.1, 2000, Liquid.GetLiquidFromId("nightmare_extract"), Liquid.GetLiquidFromId("plant_matter"), 0.5);
            nightmare_cap_mush.SetReactionTemperatureSettings(40);
            reaction_replacements.Add(nightmare_cap_mush);

            CatalystReaction coffee_mush_solvent = new(ModEntry.modIDUpper + "_COFFEE_MUSH_SOLVENT", Liquid.GetLiquidFromId("coffee_mush"), Liquid.GetLiquidFromId("alcohol"),
                0.75, 0.2, 1, Liquid.GetLiquidFromId("caffeine"), Liquid.GetLiquidFromId("plant_matter"), 0.75);
            reaction_replacements.Add(coffee_mush_solvent);

            CatalystReaction coffee_mush_water = new(ModEntry.modIDUpper + "_COFFE_MUSH_WATER", Liquid.GetLiquidFromId("coffee_mush"), Liquid.GetLiquidFromId("water"),
                0.25, 0.2, 1, Liquid.GetLiquidFromId("caffeine"), Liquid.GetLiquidFromId("plant_matter"), 0.125);
            reaction_replacements.Add(coffee_mush_water);
            
            GenericLiquidReaction nomore_reaction = new(ModEntry.modIDUpper + "_NOMORE_REACTION") { OnProcessReaction = NomoreReaction };
            reaction_replacements.Add(nomore_reaction);

            AdvancedDissipationReaction dream_extract_degrade = new(ModEntry.modIDUpper + "_DREAM_EXTRACT_DEGRADE", Liquid.GetLiquidFromId("dream_cap_extract"),
                new() {{60, 0}, {70, 0.1}, {100, 0.9}, {120, 1}});
            dream_extract_degrade.SetReactionTemperatureSettings(60);
            reaction_replacements.Add(dream_extract_degrade);

            // The following 3 reactions do not behave the exact same as the game, but they fix the bad interpolation in the game
            AdvancedDissipationReaction nightmare_extract_degrade = new(ModEntry.modIDUpper + "_NIGHTMARE_EXTRACT_DEGRADE", Liquid.GetLiquidFromId("nightmare_extract"),
                new() {{50, 0}, {70, 0.1}, {100, 0.9}, {120, 1}});
            nightmare_extract_degrade.SetReactionTemperatureSettings(50);
            reaction_replacements.Add(nightmare_extract_degrade);

            AdvancedDissipationReaction dream_mush_degrade = new(ModEntry.modIDUpper + "_DREAM_MUSH_DEGRADE", Liquid.GetLiquidFromId("dream_cap_mush"),
                new() {{50, 0}, {70, 0.1}, {100, 0.9}, {120, 1}});
            dream_mush_degrade.SetReactionTemperatureSettings(50);
            reaction_replacements.Add(dream_mush_degrade);

            AdvancedDissipationReaction nightmare_mush_degrade = new(ModEntry.modIDUpper + "_NIGHTMARE_MUSH_DEGRADE", Liquid.GetLiquidFromId("nightmare_cap_mush"),
                new() {{50, 0}, {70, 0.1}, {100, 0.9}, {120, 1}});
            nightmare_mush_degrade.SetReactionTemperatureSettings(50);
            reaction_replacements.Add(nightmare_mush_degrade);

            foreach (string identifier in charrable_liquids)
            {
                DegradationReaction char_reaction = new(ModEntry.modIDUpper + "_" + identifier.ToUpper() + "_CHAR", Liquid.GetLiquidFromId(identifier), 0.2,
                    Liquid.GetLiquidFromId("char"), 1, 100) { OnProcessReactionEarly = CharEarlyReaction };
                char_reaction.SetReactionTemperatureSettings(130);
                reaction_replacements.Add(char_reaction);
            }

            AdvancedDegradationReaction char_ashing_reaction = new(ModEntry.modIDUpper + "_CHAR_ASHING", Liquid.GetLiquidFromId("char"),
                new() {{150, 0}, {160, 0.005}}, new() {{Liquid.GetLiquidFromId("mineral"), 0.25}}, new() {{150, 1}}) { OnProcessReactionEarly = CharEarlyReaction };
            char_ashing_reaction.SetReactionTemperatureSettings(150);
            reaction_replacements.Add(char_ashing_reaction);
            
            GenericLiquidReaction saltpeter_reaction = new(ModEntry.modIDUpper + "_SALTPETER") { OnProcessReaction = SaltpeterReaction };
            reaction_replacements.Add(saltpeter_reaction);

            GenericLiquidReaction blackpowder_reaction = new(ModEntry.modIDUpper + "_BLACKPOWDER") { OnProcessReaction = BlackpowderReaction };
            reaction_replacements.Add(blackpowder_reaction);

            GenericLiquidReaction organic_waste_mineralization = new(ModEntry.modIDUpper + "_ORGANIC_WASTE_MINERALIZATION") { OnProcessReaction = OrganicWasteMineralization };
            reaction_replacements.Add(organic_waste_mineralization);

            GenericLiquidReaction acid_base_microbe_kill = new(ModEntry.modIDUpper + "_ACID_BASE_MICROBE_KILL") { OnProcessReaction = AcidBaseMicrobeKill };
            reaction_replacements.Add(acid_base_microbe_kill);

            GenericLiquidReaction stabilizing_agent_sedimentation = new(ModEntry.modIDUpper + "_STABILIZING_AGENT_SEDIMENTATION") { OnProcessReaction = StabilizingAgentSedimentation };
            reaction_replacements.Add(stabilizing_agent_sedimentation);

            GenericLiquidReaction protein_precipitation = new(ModEntry.modIDUpper + "_PROTEIN_PRECIPITATION") { OnProcessReaction = Precipitation("protein") };
            reaction_replacements.Add(protein_precipitation);

            GenericLiquidReaction sugar_precipitation = new(ModEntry.modIDUpper + "_SUGAR_PRECIPITATION") { OnProcessReaction = Precipitation("sugar") };
            reaction_replacements.Add(sugar_precipitation);

            GenericLiquidReaction lipobond_sedimentation = new(ModEntry.modIDUpper + "_LIPOBOND_SEDIMENTATION") { OnProcessReaction = LipobondSedimentation };
            reaction_replacements.Add(lipobond_sedimentation);

            GenericLiquidReaction acid_base_neutralization = new(ModEntry.modIDUpper + "_ACID_BASE_NEUTRALIZATION") { OnProcessReaction = AcidBaseNeutralization };
            reaction_replacements.Add(acid_base_neutralization);

            DissipationReaction fanta_heat = new(ModEntry.modIDUpper + "_FANTA_HEAT", Liquid.GetLiquidFromId("fanta"), 0.02);
            fanta_heat.SetReactionTemperatureSettings(130);
            reaction_replacements.Add(fanta_heat);

            GenericLiquidReaction chlorine_reaction = new(ModEntry.modIDUpper + "_CHLORINE_REACTION") { OnProcessReaction = ChlorineReaction };
            reaction_replacements.Add(chlorine_reaction);

            GenericLiquidReaction boiling_reaction = new(ModEntry.modIDUpper + "_BOILING_REACTION") { OnProcessReaction = BoilingReaction };
            reaction_replacements.Add(boiling_reaction);
        }

        static bool Prefix()
        {
            return !ModEntry.bool_configs["optimize_reactions"].Value;
        }
    }
}