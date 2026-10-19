using System;
using System.Collections.Generic;
using System.Reflection;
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
    // Adds two commands to a selected vehicle: "Load standard cargo"
    // (decision 1) and "Cargo templates" (decision 13).
    //
    // PATCHED BY HAND ON Vehicles.VehiclePawn.GetGizmos, NOT ON
    // Pawn.GetGizmos, and that distinction is the whole reason this file
    // exists twice over.
    //
    // The first version used [HarmonyPatch(typeof(Pawn), "GetGizmos")] on the
    // reasoning that VehiclePawn derives from Pawn. It shipped, installed
    // clean, logged "Loaded" on startup - and no button ever appeared.
    // Harmony patches the SPECIFIC method it is given; VehiclePawn overrides
    // GetGizmos, so a patch on the base class is simply never reached. Do
    // Not Be Lazy had already learned the same lesson from the other
    // direction, having to patch Vehicles.FloatMenuMulti by name because VF
    // intercepts its own UI, and this mod made the mistake anyway.
    //
    // Applied manually after PatchAll because PatchAll cannot resolve a type
    // this assembly does not reference. Everything stays soft: no
    // Vehicles.dll in lib\, no compile-time type reference, and an absent
    // Vehicle Framework means TryPatch does nothing.
    //
    // The postfix takes `object __instance` rather than a typed vehicle -
    // Harmony fills it whatever the declaring type is, and naming that type
    // here would be the compile-time reference the whole design avoids.
    public static class VehicleGizmoPatch
    {
        public static void TryPatch(Harmony harmony)
        {
            if (!VehicleReader.Available)
            {
                return;
            }

            MethodInfo target = VehicleReader.VehiclePawnGetGizmos();
            if (target == null)
            {
                Logger.Warning("Vehicles.VehiclePawn.GetGizmos did not resolve - no cargo template buttons will appear on a vehicle. This is the whole user interface, so the mod will do nothing visible.");
                return;
            }

            // LOCKED (scv H1): the patch and its startup line passed test 0.2 five times. Do not change without the user's order naming it.
            try
            {
                harmony.Patch(target, postfix: new HarmonyMethod(typeof(VehicleGizmoPatch), nameof(Postfix)));
                Log.Message("[StandardCargoForVehicles] Patched Vehicles.VehiclePawn.GetGizmos - cargo template buttons will appear on a selected vehicle.");
            }
            catch (Exception e)
            {
                // A failed patch costs the buttons and nothing else. It must
                // never take the mod, or the game's load, down with it.
                Logger.Error("could not patch Vehicles.VehiclePawn.GetGizmos, so no cargo template buttons will appear: " + e);
            }
        }

        public static IEnumerable<Gizmo> Postfix(IEnumerable<Gizmo> values, object __instance)
        {
            foreach (Gizmo g in values)
            {
                yield return g;
            }

            // Pawn is vanilla, so this cast needs no VF type. A VehiclePawn
            // is a Pawn; if it somehow is not, we simply add nothing.
            if (!(__instance is Pawn vehicle) || vehicle.Faction != Faction.OfPlayer)
            {
                yield break;
            }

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
        // 2026-09-05. A tag decides both order and eligibility.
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
