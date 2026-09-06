using System.Collections;
using System.Collections.Generic;
using RimWorld;
using StandardCargoForVehicles.Compat;
using StandardCargoForVehicles.Model;
using Verse;

namespace StandardCargoForVehicles.Apply
{
    // Builds a template out of a vehicle instead of by hand.
    //
    // Ordered 2026-09-05: "I want the ability to set a template based on what
    // is already loaded on the vehicle." Asked which of two readings was
    // meant, because a vehicle mid-load has both cargo inside it and a
    // pending list still being hauled to it, and the two give different
    // templates. **Decision 16: THE FULL INTENDED LOAD** - contents plus
    // whatever is still queued, merged. What the vehicle WILL hold once the
    // haulers finish, not a snapshot of a half-finished haul.
    public static class TemplateBuilder
    {
        public static CargoTemplate FromVehicle(Thing vehicle, string name)
        {
            var template = new CargoTemplate(name);
            if (vehicle == null)
            {
                return template;
            }

            // Counts per def, so a stack of 75 steel and a stack of 125 steel
            // become one line of 200 rather than two lines the editor would
            // then have to explain.
            var counts = new Dictionary<ThingDef, int>();

            // counted per half so a failed capture says WHICH half was empty
            int aboard = 0;
            int queued = 0;

            // --- half one: what is physically aboard ---
            //
            // Keyed on the UNWRAPPED def. Every minifiable building in the
            // game collapses to `MinifiedThing` or `MinifiedTree`, so keying
            // on `t.def` merged a crated bed, table and console into one line
            // reading "minified thing x 3" - architecture 2.4. The outer
            // stackCount is still the right number: one crate is one
            // building.
            foreach (Thing t in VehicleReader.CargoContents(vehicle))
            {
                if (t == null || t.stackCount <= 0)
                {
                    continue;
                }

                ThingDef def = t.GetInnerIfMinified()?.def;
                if (def == null)
                {
                    continue;
                }

                counts.TryGetValue(def, out int have);
                counts[def] = have + t.stackCount;
                aboard += t.stackCount;
            }

            // --- half two: what is still being hauled to it ---
            // Straight off VehiclePawn.cargoToLoad rather than through a
            // headless Dialog_LoadCargo: the dialog builds its list from what
            // the COLONY has available, which is a different question, and
            // constructing one to answer this was overreach.
            IList rows = VehicleReader.PendingCargo(vehicle);
            if (rows != null)
            {
                foreach (object row in rows)
                {
                    ThingDef def = TransferableReader.DefOf(row);
                    int pending = TransferableReader.CountToTransfer(row);
                    if (def == null || pending <= 0)
                    {
                        continue;
                    }

                    counts.TryGetValue(def, out int have);
                    counts[def] = have + pending;
                    queued += pending;
                }
            }

            // Descending by count, so the heaviest commitments sit at the top
            // where template order gives them first claim on capacity
            // (decision 15). The player can reorder; this is only a sensible
            // starting point rather than dictionary order, which is no order
            // at all.
            var defs = new List<ThingDef>(counts.Keys);
            defs.Sort((a, b) => counts[b].CompareTo(counts[a]));

            foreach (ThingDef def in defs)
            {
                template.lines.Add(new CargoLine(def.defName, counts[def]));
            }

            // Tagged for the vehicle it came from - a loadout captured off a
            // Cherokee is a Cherokee loadout until the player says otherwise.
            // Editable like any other tag; an untagged template suits
            // everything.
            string vehicleDef = VehicleReader.VehicleDefNameOf(vehicle);
            if (!vehicleDef.NullOrEmpty())
            {
                template.suitedVehicleDefs.Add(vehicleDef);
            }

            Core.Logger.Message("built template \"" + name + "\" from " + vehicle.LabelShort
                + ": " + template.lines.Count + " line(s) - " + aboard + " aboard, "
                + queued + " still queued"
                + (rows == null ? ", pending-cargo list unavailable" : ""));
            return template;
        }
    }
}
