using System;
using HarmonyLib;

namespace GunsmithExpansion
{
    /// <summary>Fit the completed item. The game's directory still owns and invokes its original factory during load.</summary>
    [HarmonyPatch(typeof(DirectoryMaster), nameof(DirectoryMaster.Item), new[] { typeof(string), typeof(bool) })]
    internal static class GameItemCreatedPatch
    {
        private static Exception Cleanup(Exception error) => PatchGuard.Skip(error, nameof(GameItemCreatedPatch));

        [HarmonyPriority(Priority.Last)]
        private static void Postfix(GameItem __result, bool __runOriginal)
        {
            if (!__runOriginal || __result?.identifier == null) return;
            try
            {
                switch (__result.identifier)
                {
                    case "printer":
                        PrinterCycle.FitNow(__result);
                        break;
                    case "screwdriver":
                        FriesSoul.SetUpScrewdriver(__result);
                        goto default;
                    case AmmoCase.GUN_BAY:
                        AmmoCase.FitBay(__result);
                        break;
                    default:
                        ReservedMods.Fit(__result);
                        Finish.Fit(__result);
                        break;
                }
            }
            catch (Exception error)
            {
                PatchGuard.Fail(nameof(GameItemCreatedPatch), error);
            }
        }
    }
}
