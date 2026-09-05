using System.Collections.Generic;
using HarmonyLib;
using RimWorld;
using StandardCargoForVehicles.Apply;
using StandardCargoForVehicles.Compat;
using StandardCargoForVehicles.Core;
using StandardCargoForVehicles.Model;
using StandardCargoForVehicles.UI;
using Verse;

namespace StandardCargoForVehicles.Patches
{
    // Patches Pawn.GetGizmos to add two commands to a selected vehicle:
    // "Load standard cargo" (decision 1) and "Cargo templates" (decision 13).
    //
    // Why a gizmo and not the right-click float menu, which is what decision 1
    // literally says: a vehicle's right-click is intercepted by Vehicle
    // Framework's own FloatMenuMulti, and DoNotBeLazy already had to Harmony-
    // patch that type to get its own options to survive. Doing the same here
    // means a second mod patching VF's menu construction, and the two would
    // have to agree. The gizmo reaches the same place - select a vehicle,
    // click, pick a template from a list - with none of that coupling. See
    // architecture 3.5.
    //
    // VehiclePawn derives from Pawn, so patching Pawn.GetGizmos needs no VF
    // type at compile time; the test is a runtime type check in VehicleReader.
    [HarmonyPatch(typeof(Pawn), nameof(Pawn.GetGizmos))]
    public static class VehicleGizmoPatch
    {
        public static IEnumerable<Gizmo> Postfix(IEnumerable<Gizmo> gizmos, Pawn __instance)
        {
            foreach (Gizmo g in gizmos)
            {
                yield return g;
            }

            if (!VehicleReader.IsVehicle(__instance) || __instance.Faction != Faction.OfPlayer)
            {
                yield break;
            }

            Pawn vehicle = __instance;

            yield return new Command_Action
            {
                defaultLabel = "Load standard cargo",
                defaultDesc = "Apply a saved cargo template to this vehicle. Items already aboard "
                              + "count toward the template; nothing is ever unloaded.",
                icon = ContentFinder<UnityEngine.Texture2D>.Get("UI/Buttons/Rename", false),
                action = () => OpenTemplateMenu(vehicle)
            };

            yield return new Command_Action
            {
                defaultLabel = "Cargo templates",
                defaultDesc = "Create and edit cargo templates. Templates are shared by every save.",
                icon = ContentFinder<UnityEngine.Texture2D>.Get("UI/Buttons/OpenStatsReport", false),
                action = () => Find.WindowStack.Add(new Dialog_CargoTemplates(vehicle))
            };
        }

        // Templates that suit this vehicle sit at the top; the rest are
        // listed below, greyed and unavailable - decision 3 as revised
        // 2026-09-05 and refined the same day. A tag now decides both order
        // and eligibility.
        private static void OpenTemplateMenu(Pawn vehicle)
        {
            Settings settings = StandardCargoForVehiclesMod.Settings;
            string defName = VehicleReader.VehicleDefNameOf(vehicle);

            var options = new List<FloatMenuOption>();
            foreach (CargoTemplate template in settings.OrderedFor(defName))
            {
                CargoTemplate captured = template;
                bool suits = template.Suits(defName);

                // .ToString() on both arms: LabelCap is a TaggedString and
                // C# 7.3 will not pick a common type with string across a
                // conditional.
                string suffix = suits ? "" : "  (not for " + vehicle.def.LabelCap.ToString() + ")";
                var option = new FloatMenuOption(template.name + suffix,
                    () => TemplateApplier.Apply(vehicle, captured));

                // Ordered 2026-09-05: "show those that fit into the vehicle
                // near the top, and gray out any others". Disabled is what
                // greys a FloatMenuOption in RimWorld, and greyed here means
                // what it means everywhere else in the game - not available.
                // A template reaches a vehicle it was not tagged for by being
                // retagged in the editor, not by being clicked anyway.
                if (!suits)
                {
                    option.Disabled = true;
                    option.tooltip = "Tagged for other vehicles. Add "
                                     + vehicle.def.LabelCap.ToString() + " in Cargo templates to use it here.";
                }

                options.Add(option);
            }

            if (options.Count == 0)
            {
                options.Add(new FloatMenuOption("No templates yet - use \"Cargo templates\" to make one", null));
            }

            Find.WindowStack.Add(new FloatMenu(options));
        }
    }
}
