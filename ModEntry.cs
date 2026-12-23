using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using HarmonyLib;
using LiquidLibrary;

namespace ChemicalOptimizations;
public class ModEntry : IMod
{
    internal static ModLog log;
    internal static ModConfig config;

    public const string modID = "chemical_optimizations";
    public static readonly string modIDUpper = modID.ToUpper();

    internal static Dictionary<string, ConfigEntry<bool>> bool_configs = [];

    public void Init(ModManifest manifest)
    {
        log = new(manifest);
        config = ModConfig.For("chemical_optimizations");

        AddWaterOptimization.log = log;

        bool_configs.Add("disable_nightly_sim", config.Define("disable_nightly_sim", true, "Chemical Optimizations", () => "Disable Nightly Chemical Simulation",
            () => "Disables the game's costly 360 chemical simulation loops every night."));
        bool_configs.Add("optimize_blender", config.Define("optimize_blender", true, "Chemical Optimizations", () => "Optimize Blender",
            () => "Fixes the vanilla unoptimized behavior of the blender."));
        bool_configs.Add("optimize_reactions", config.Define("optimize_reactions", true, "Chemical Optimizations", () => "Optimize Reactions",
            () => "Slightly optimizes vanilla liquid container reactions."));
        bool_configs.Add("optimize_add_water", config.Define("optimize_add_water", true, "Chemical Optimizations", () => "Optimize Water Faucet",
            () => "Makes the water faucet fill bottles faster, as well as speeding up a few related functions."));
        bool_configs.Add("optimize_empty_water", config.Define("optimize_empty_water", true, "Chemical Optimizations", () => "Optimize Drain",
            () => "Makes the drain empty bottles much faster"));
        bool_configs.Add("optimize_heating_plate", config.Define("optimize_heating_plate", true, "Chemical Optimizations", () => "Optimize Heating Plate",
            () => "Optimizes the heating plate's one second function"));

        ReactionOptimization.InitReactions();
        AddWaterOptimization.Init();
    }

    public void OnEnable()
    {
        bool_configs["optimize_reactions"].OnChanged += delegate(bool is_enabled)
        {
            if (is_enabled) ReactionOptimization.AddReactions();
            else ReactionOptimization.RemoveReactions();
        };

        if (bool_configs["optimize_reactions"].Value) ReactionOptimization.AddReactions();
    }
    public void OnDisable()
    {
        if (ReactionOptimization.IsEnabled) ReactionOptimization.RemoveReactions();
        config.Save();
    }
}

