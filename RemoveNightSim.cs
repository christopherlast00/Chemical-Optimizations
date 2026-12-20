using HarmonyLib;

namespace ChemicalOptimizations
{
    // Probably the shortest class i've ever created
    [HarmonyPatch(typeof(ChemicalHelper), nameof(ChemicalHelper.RunNightlyChemicalSimulation))]
    public static class RemoveNightSim
    {
        static bool Prefix()
        {
            return !ModEntry.bool_configs["disable_nightly_sim"].Value;
        }
    }
}