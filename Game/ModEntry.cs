using System;
using System.Reflection;
using HarmonyLib;
using MegaCrit.Sts2.Core.Modding;

[assembly: AssemblyVersion("0.1.0.0")]
[assembly: AssemblyFileVersion("0.1.0.0")]

namespace RelicLedger.Game;

[ModInitializer(nameof(Initialize))]
public static class ModEntry
{
    public static void Initialize()
    {
        var harmony = new Harmony("local.RelicLedger");
        try
        {
            EventPatches.Install(harmony);
            var scopes = EffectScopes.Install(harmony);
            Tracker.Install(harmony);
            LedgerOverlay.Install();
            Tracker.Log($"Loaded for beta v0.115.0; {scopes} effect scopes. Press F8.");
        }
        catch (Exception ex)
        {
            harmony.UnpatchAll(harmony.Id);
            Tracker.Log("Initialization failed: " + ex);
            throw;
        }
    }
}
