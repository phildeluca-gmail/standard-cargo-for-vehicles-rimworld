using System.Collections.Generic;
using StandardCargoForVehicles.Model;
using Verse;

namespace StandardCargoForVehicles.Core
{
    // Decision 9: templates are GLOBAL, shared by every save, so they live in
    // mod settings rather than in the save file. That is what makes decision
    // 14 necessary - a template written in a modded colony will name defs a
    // vanilla one does not load, and those lines are skipped at apply time
    // rather than dropped from storage.
    public class Settings : ModSettings
    {
        // Bumped whenever the meaning of stored data changes, so a
        // conversion runs once and not on every load. 1 is the 2026-09-06
        // identity rule - see Core/TemplateMigration.
        public const int CurrentFormatVersion = 1;

        public List<CargoTemplate> templates = new List<CargoTemplate>();

        // 0 for anything saved before the conversion existed, which is
        // exactly what the default gives us for free.
        public int formatVersion;

        // Off by default, and it must be. DoNotBeLazy lost three sessions of
        // evidence to logging that fired per click; this mod logs once per
        // apply, but the setting stays opt-in regardless.
        public bool verboseLogging = true;

        public override void ExposeData()
        {
            base.ExposeData();
            Scribe_Collections.Look(ref templates, "templates", LookMode.Deep);
            Scribe_Values.Look(ref verboseLogging, "verboseLogging", true);
            Scribe_Values.Look(ref formatVersion, "formatVersion", 0);

            if (templates == null)
            {
                templates = new List<CargoTemplate>();
            }
        }

        // Templates that suit this vehicle first, everything else after, each
        // group alphabetical. Decision 3 as revised 2026-09-05: a template is
        // never hidden or made ineligible by its tags - the tags only decide
        // what sits at the top and what is greyed out.
        public List<CargoTemplate> OrderedFor(string vehicleDefName)
        {
            var fits = new List<CargoTemplate>();
            var rest = new List<CargoTemplate>();

            foreach (CargoTemplate t in templates)
            {
                if (t.Suits(vehicleDefName))
                {
                    fits.Add(t);
                }
                else
                {
                    rest.Add(t);
                }
            }

            fits.SortBy(t => t.name);
            rest.SortBy(t => t.name);
            fits.AddRange(rest);
            return fits;
        }
    }
}
