using System.Collections;
using System.Collections.Generic;
using System.Text;
using RimWorld;
using StandardCargoForVehicles.Compat;
using StandardCargoForVehicles.Model;
using Verse;

namespace StandardCargoForVehicles.Apply
{
    // Architecture 3.2, step for step, as corrected by section 6 on
    // 2026-09-06. The whole of this mod's behaviour is here; everything else
    // is storage, reflection or UI.
    //
    // The one sentence that governs all of it: THIS MOD ONLY EVER ADDS. It
    // never unloads, never lowers a pending count and never replaces a
    // manifest. Decisions 5, 6, 11 and 12 are four statements of that.
    //
    // Three things changed on 2026-09-06 and each is marked below:
    //   A. the manifest is written to the VEHICLE, not to the throwaway
    //      dialog. This is why nothing loaded before.
    //   B. the capacity gate is gone. VF has none, and ours refused loads the
    //      player could make by hand.
    //   C. rows are matched on the UNWRAPPED def, so a crated bed is a bed.
    public static class TemplateApplier
    {
        public static void Apply(Thing vehicle, CargoTemplate template)
        {
            if (vehicle == null || template == null)
            {
                return;
            }

            if (!VehicleReader.CanApply)
            {
                Messages.Message(
                    "Standard Cargo: Vehicle Framework did not expose the cargo dialog, so templates cannot be applied. See the log.",
                    MessageTypeDefOf.RejectInput, false);
                return;
            }

            object dialog = VehicleReader.OpenHeadlessCargoDialog(vehicle);
            IList transferables = VehicleReader.Transferables(dialog);
            if (transferables == null)
            {
                Messages.Message(
                    "Standard Cargo: could not read " + vehicle.LabelShort + "'s cargo list.",
                    MessageTypeDefOf.RejectInput, false);
                return;
            }

            // (C) Index the vehicle's transferable rows by def - but SEVERAL
            // rows can share one def and every one of them is reachable.
            // TransferableUtility.TransferAsOne unwraps a crate and then
            // compares the inner def AND its stuff, so a steel bed and a
            // wooden bed are two rows that one template line matches.
            // Decision 7 says stuff is not part of a line's identity, so the
            // line spreads across them in VF's own row order.
            var rowsByDef = new Dictionary<ThingDef, List<object>>();
            foreach (object row in transferables)
            {
                ThingDef def = TransferableReader.DefOf(row);
                if (def == null)
                {
                    continue;
                }

                if (!rowsByDef.TryGetValue(def, out List<object> rows))
                {
                    rows = new List<object>();
                    rowsByDef[def] = rows;
                }

                rows.Add(row);
            }

            Dictionary<ThingDef, int> aboard = CargoAboard(vehicle);

            // (B) Read once, BEFORE anything is written, while every count is
            // still zero - so this is the vehicle's current load and nothing
            // else. VF only marks its cached figure dirty from
            // CountToTransferChanged, which nothing here calls, so reading it
            // again afterwards would hand back this same number. The mass we
            // add is tracked ourselves instead.
            float capacity = VehicleReader.MassCapacity(dialog);
            float loadedMass = VehicleReader.MassUsage(dialog);
            float addedMass = 0f;

            var unresolved = new List<string>();
            var short_ = new List<string>();
            int linesFilled = 0;

            // STEP 5 - walk in template order. Order no longer arbitrates a
            // capacity contest, because there is no longer a contest to
            // arbitrate (architecture 2.5); it is simply the order the player
            // arranged and the order the manifest is written in.
            foreach (CargoLine line in template.lines)
            {
                if (line == null || line.count <= 0)
                {
                    continue;
                }

                // decision 14 - a template is global, so a line naming a def
                // this save does not load is routine, not exceptional. Skip
                // it, remember it, keep going.
                ThingDef def = line.Resolve();
                if (def == null)
                {
                    unresolved.Add(line.defName);
                    continue;
                }

                // STEP 2 - the shortfall. What the vehicle already carries
                // counts toward the template (decisions 5 and 6), floored at
                // zero so excess is invisible here rather than negative.
                aboard.TryGetValue(def, out int have);
                int wanted = line.count - have;
                if (wanted <= 0)
                {
                    continue;
                }

                if (!rowsByDef.TryGetValue(def, out List<object> rows))
                {
                    // No row at all means the colony holds none of it and VF
                    // did not offer it.
                    short_.Add(def.LabelCap + " (none available)");
                    continue;
                }

                int remaining = wanted;
                bool wroteAny = false;

                foreach (object row in rows)
                {
                    if (remaining <= 0)
                    {
                        break;
                    }

                    // decision 11 - take what the colony actually has.
                    // MaxCount is -1 when VF did not expose it, which reads
                    // as "no known ceiling".
                    int ceiling = TransferableReader.MaxCount(row);
                    int give = ceiling >= 0 && remaining > ceiling ? ceiling : remaining;
                    if (give <= 0)
                    {
                        continue;
                    }

                    if (!TransferableReader.SetCount(row, give))
                    {
                        continue;
                    }

                    // Read back rather than trusting the write - AdjustTo
                    // clamps to the transferable's own limits.
                    int actual = TransferableReader.CountToTransfer(row);
                    if (actual <= 0)
                    {
                        continue;
                    }

                    remaining -= actual;
                    addedMass += TransferableReader.MassOf(row) * actual;
                    wroteAny = true;
                }

                if (wroteAny)
                {
                    linesFilled++;
                }

                if (remaining > 0)
                {
                    short_.Add(def.LabelCap + " " + (wanted - remaining) + "/" + wanted);
                }
            }

            // STEP 6 - the only case where writing nothing is right, and it
            // needs no invented threshold to detect (architecture 2.2).
            if (linesFilled == 0)
            {
                Messages.Message(
                    "Standard Cargo: nothing from \"" + template.name + "\" could be added to " + vehicle.LabelShort + ".",
                    vehicle, MessageTypeDefOf.RejectInput, false);
                Core.Logger.Message("apply " + template.name + " to " + vehicle.LabelShort + ": nothing to add, wrote nothing");
                return;
            }

            // (A) STEP 7 - THE COMMIT, and the half that was missing. The
            // manifest goes onto the vehicle first; only then is the vehicle
            // registered as awaiting a load. Doing it the other way round is
            // the 2026-09-05 bug: it logs success and nothing hauls.
            int manifestEntries = VehicleReader.WriteManifest(vehicle, transferables);
            bool registered = manifestEntries >= 0 && VehicleReader.RegisterAwaitingLoad(vehicle);

            // (B) The mass advisory. A WARNING, never a blocker - ordered
            // 2026-09-06, and it matches what VF itself does: its accept
            // button applies no capacity check at all and merely colours the
            // number.
            bool overCapacity = capacity > 0f && loadedMass >= 0f
                                && loadedMass + addedMass > capacity;

            Report(vehicle, template, linesFilled, short_, unresolved, registered,
                manifestEntries, overCapacity, loadedMass + addedMass, capacity);
        }

        // What the vehicle is physically carrying, by UNWRAPPED def. A crate
        // holding a bed counts as one bed, not one crate - the outer
        // stackCount is right (one crate is one building) and the inner def
        // is the identity. Architecture 2.4.
        private static Dictionary<ThingDef, int> CargoAboard(Thing vehicle)
        {
            var counts = new Dictionary<ThingDef, int>();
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
            }

            return counts;
        }

        private static void Report(Thing vehicle, CargoTemplate template, int linesFilled,
            List<string> short_, List<string> unresolved, bool registered,
            int manifestEntries, bool overCapacity, float totalMass, float capacity)
        {
            var sb = new StringBuilder();
            sb.Append("Standard Cargo: \"").Append(template.name).Append("\" applied to ")
              .Append(vehicle.LabelShort).Append(" - ").Append(linesFilled).Append(" line")
              .Append(linesFilled == 1 ? "" : "s").Append(" set.");

            if (short_.Count > 0)
            {
                sb.Append("\nColony is short: ").Append(string.Join(", ", short_.ToArray()));
            }

            if (unresolved.Count > 0)
            {
                sb.Append("\nNot available in this save: ").Append(string.Join(", ", unresolved.ToArray()));
            }

            if (overCapacity)
            {
                sb.Append("\nOver capacity: ").Append(totalMass.ToString("F0")).Append(" / ")
                  .Append(capacity.ToString("F0")).Append(" kg. It will still be loaded.");
            }

            if (!registered)
            {
                sb.Append("\nThe manifest was written but loading did not start - see the log.");
            }

            // PositiveEvent, not TaskCompletion. Ordered 2026-09-06: "Applying a
            // template plays the 'complete' sound. It should use a more positive
            // indicator." Both are green, but TaskCompletion's Message_TaskCompletion
            // is the flat "a job finished" blip RimWorld uses for a bill running out
            // - and applying a template is a thing the player chose to do, not a
            // chore ticking over. PositiveEvent plays Message_PositiveEvent.
            //
            // The failure arm is untouched: CautionInput still means "written, but
            // loading did not start", which is not something to sound pleased about.
            Messages.Message(sb.ToString(), vehicle,
                registered ? MessageTypeDefOf.PositiveEvent : MessageTypeDefOf.CautionInput, false);

            // One line per apply, which is a deliberate player action - not
            // per line, per def or per click. The standing rule.
            //
            // `manifest=` is the direct instrument for the 2026-09-05 bug: it
            // is the entry count of the list actually sitting on the vehicle
            // afterwards. Had it existed, "the button did nothing" would have
            // been one glance rather than a decompile.
            Core.Logger.Message("apply " + template.name + " to " + vehicle.LabelShort + ": " + linesFilled
                + " filled, " + short_.Count + " short, " + unresolved.Count + " unresolved, manifest="
                + manifestEntries + " entries, mass=" + totalMass.ToString("F0") + "/" + capacity.ToString("F0")
                + (overCapacity ? " OVER" : "") + ", registered=" + registered);
        }
    }
}
