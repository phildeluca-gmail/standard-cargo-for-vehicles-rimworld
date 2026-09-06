using System.Collections.Generic;
using RimWorld;
using StandardCargoForVehicles.Model;
using Verse;

namespace StandardCargoForVehicles.Core
{
    // The one-time conversion of templates saved before 2026-09-06, ordered
    // that day: "For existing templates, do a one-time identity conversion to
    // the correct thing as part of the next install."
    //
    // Until the fix, a template line naming a crated building stored the
    // CRATE's def. Every minifiable building in the game shares one of two of
    // those, so the line recorded a count and nothing else - see architecture
    // 2.4. **The identity was never written down, so it cannot be read back.**
    // The honest conversion is therefore: remove the line, and say loudly and
    // by name which template lost what, so the player re-adds the building
    // from the picker - which now offers it by its own name.
    //
    // Every other line already stored a real ThingDef and is left exactly as
    // it was.
    //
    // [StaticConstructorOnStartup] rather than the Mod constructor on purpose:
    // Mod constructors run before the DefDatabase is populated, so a def
    // lookup there returns null for everything and the conversion would
    // silently do nothing.
    [StaticConstructorOnStartup]
    public static class TemplateMigration
    {
        static TemplateMigration()
        {
            Run();
        }

        public static void Run()
        {
            Settings settings = StandardCargoForVehiclesMod.Settings;
            if (settings == null || settings.formatVersion >= Settings.CurrentFormatVersion)
            {
                return;
            }

            var dropped = new List<string>();

            foreach (CargoTemplate template in settings.templates)
            {
                if (template?.lines == null)
                {
                    continue;
                }

                // Backwards: the list is being edited while it is walked.
                for (int i = template.lines.Count - 1; i >= 0; i--)
                {
                    CargoLine line = template.lines[i];
                    if (line == null)
                    {
                        template.lines.RemoveAt(i);
                        continue;
                    }

                    if (!NamesACrate(line.defName))
                    {
                        continue;
                    }

                    dropped.Add(template.name + ": " + line.LabelOrDefName() + " x " + line.count);
                    template.lines.RemoveAt(i);
                }
            }

            settings.formatVersion = Settings.CurrentFormatVersion;
            settings.Write();

            // Ungated, both of them. This runs once in the life of an install
            // and changes the player's saved data - the standing rule against
            // chatty logging is about lines that can fire per target, per def
            // or per click, and this can fire once.
            if (dropped.Count == 0)
            {
                Logger.Warning("template format converted to the 2026-09-06 identity rule. Nothing needed changing.");
                return;
            }

            Logger.Warning("template format converted to the 2026-09-06 identity rule. "
                + dropped.Count + " line(s) removed - a crate records no identity, so the building "
                + "it meant cannot be recovered. Re-add it by name in Cargo templates: "
                + string.Join("; ", dropped.ToArray()));
        }

        // True for MinifiedThing, MinifiedTree, and any modded def whose
        // thingClass derives from MinifiedThing. A defName that does not
        // resolve in this save is left alone - decision 14 already covers
        // that case at apply time, and throwing away a line because a mod is
        // switched off would be a data loss the player never asked for.
        private static bool NamesACrate(string defName)
        {
            if (defName.NullOrEmpty())
            {
                return false;
            }

            ThingDef def = DefDatabase<ThingDef>.GetNamedSilentFail(defName);
            return def?.thingClass != null && typeof(MinifiedThing).IsAssignableFrom(def.thingClass);
        }
    }
}
