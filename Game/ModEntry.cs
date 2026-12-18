using System;
using System.Reflection;
using HarmonyLib;
using MegaCrit.Sts2.Core.Modding;

[assembly: AssemblyVersion("0.8.0.0")]
[assembly: AssemblyFileVersion("0.8.0.0")]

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
            WalletGold.Install(harmony);
            MerchantGold.Install(harmony);
            RestHealing.Install(harmony);
            var scopes = EffectScopes.Install(harmony);
            OrbEffects.Install(harmony);
            FoolEffects.Install(harmony);
            CharacterEffects.Install(harmony);
            Tracker.Install(harmony);
            LedgerOverlay.Install(harmony);
            RelicHover.Install(harmony);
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
