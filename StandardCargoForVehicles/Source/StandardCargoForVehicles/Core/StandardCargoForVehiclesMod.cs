using HarmonyLib;
using UnityEngine;
using Verse;

namespace StandardCargoForVehicles.Core
{
    // Standard Cargo for Vehicles. Designed 2026-09-04/05, built 2026-09-05
    // on an explicit order. See scv-architecture.md at umbrella level - it is
    // the authority, and its section 2 table is the settled requirements.
    //
    // Vehicle Framework is declared as a modDependency in About.xml so
    // RimWorld warns the player, but Vehicles.dll is NOT in lib\ and no VF
    // type is named at compile time. Every access goes through
    // Compat/VehicleReader.
    public class StandardCargoForVehiclesMod : Mod
    {
        public const string HarmonyId = "phildeluca.standardcargoforvehicles";

        public static Settings Settings { get; private set; }

        public StandardCargoForVehiclesMod(ModContentPack content) : base(content)
        {
            Settings = GetSettings<Settings>();

            var harmony = new Harmony(HarmonyId);
            harmony.PatchAll();

            // By hand, after PatchAll, because PatchAll cannot resolve a type
            // this assembly does not reference. This is the ENTIRE user
            // interface - see Patches/VehicleGizmoPatch for why it cannot be
            // an attribute on Pawn.GetGizmos.
            Patches.VehicleGizmoPatch.TryPatch(harmony);

            Log.Message("[StandardCargoForVehicles] Loaded. " + Settings.templates.Count + " template(s).");
        }

        public override string SettingsCategory()
        {
            return "Ketjak's Standard Cargo for Vehicles";
        }

        // Deliberately thin. Decision 13 puts template editing on a gizmo on a
        // selected vehicle, not here - this panel holds the one global toggle
        // and a reminder of where the editor actually is.
        public override void DoSettingsWindowContents(Rect inRect)
        {
            var list = new Listing_Standard();
            list.Begin(inRect);

            list.CheckboxLabeled("Verbose logging", ref Settings.verboseLogging,
                "Writes one [StandardCargoForVehicles] line per template applied. Off by default.");

            list.Gap();
            list.Label("Templates are edited from a vehicle: select one and use the "
                       + "\"Cargo templates\" button in its command bar.");
            list.Label("Templates are shared by every save. " + Settings.templates.Count + " saved.");

            list.End();
        }
    }
}
