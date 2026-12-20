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
        ReactionOptimization.log = log;
        Temp.log = log;
        AddWaterOptimization.log = log;

        bool_configs.Add("disable_nightly_sim", config.Define("disable_nightly_sim", true, "Chemical Optimizations", () => "Disable Nightly Chemical Simulation",
            () => "Disables the game's costly 360 chemical simulation loops every night."));
        bool_configs.Add("optimize_blender", config.Define("optimize_blender", true, "Chemical Optimizations", () => "Optimize Blender",
            () => "Fixes the vanilla unoptimized behavior of the blender."));
        bool_configs.Add("optimize_reactions", config.Define("optimize_reactions", true, "Chemical Optimizations", () => "Optimize Reactions",
            () => "Slightly optimizes vanilla liquid container reactions."));
        bool_configs.Add("optimize_add_water", config.Define("optimize_add_water", true, "Chemical Optimizations", () => "Optimize Water Faucet",
            () => "Makes the water faucet fill bottles faster, as well as a few other things that add water to bottles."));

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

        ModHelper.AddDebugPanel(modID, modID, "Chemical Optimizations", ["Tests"]);
        ModHelper.AddDebugFunction(modID, "Tests", "Handle Filter", delegate
        {
            List<GameItem> filters = [];
            for (int i = 0; i < 1000; i++) filters.Add(DirectoryMaster.Item("water_filter"));

            Stopwatch stopwatch = Stopwatch.StartNew();
            for (int i = 0; i < 1000; i++) WaterHelper.HandleFilter(RNG.Roll(10) ? "microbe" : "debris", RNG.GetRandomInt(0, 10000), null, filters[i]);
            log.Log("Handle Filter took " + (stopwatch.ElapsedTicks * 1e-4).ToString() + " ms");

            for (int i = 0; i < 1000; i++) filters[i].Destroy();
            filters.Clear();
        });
    }
    public void OnDisable()
    {
        ModHelper.RemoveDebugFunctions(modID);
        ModHelper.RemoveDebugPanel(modID, modID);
        if (ReactionOptimization.IsEnabled) ReactionOptimization.RemoveReactions();
        config.Save();
    }
}

