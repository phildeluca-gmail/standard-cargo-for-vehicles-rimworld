using System.Collections;
using System.Collections.Generic;
using System.Text;
using RimWorld;
using StandardCargoForVehicles.Compat;
using StandardCargoForVehicles.Model;
using Verse;

namespace StandardCargoForVehicles.Apply
{
    // Architecture 3.2, step for step. The whole of this mod's behaviour is
    // here; everything else is storage, reflection or UI.
    //
    // The one sentence that governs all of it: THIS MOD ONLY EVER ADDS. It
    // never unloads, never lowers a pending count and never replaces a
    // manifest. Decisions 5, 6, 11 and 12 are four statements of that.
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

            // Index the vehicle's transferable rows by def so each template
            // line is one lookup rather than a walk.
            var rowByDef = new Dictionary<ThingDef, object>();
            foreach (object row in transferables)
            {
                ThingDef def = TransferableReader.DefOf(row);
                if (def != null && !rowByDef.ContainsKey(def))
                {
                    rowByDef[def] = row;
                }
            }

            float capacity = VehicleReader.MassCapacity(dialog);
            float used = VehicleReader.MassUsage(dialog);
            bool capacityKnown = capacity >= 0f && used >= 0f;
            float remaining = capacityKnown ? capacity - used : float.MaxValue;

            var unresolved = new List<string>();
            var short_ = new List<string>();
            var omitted = new List<string>();
            int linesFilled = 0;

            // STEP 5 - walk in template order, because order IS fill priority
            // (decision 15) and it is the only thing arbitrating the capacity
            // contest.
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

                if (!rowByDef.TryGetValue(def, out object row))
                {
                    // No row at all means the colony holds none of it and VF
                    // did not offer it. Same user-visible outcome as being
                    // short, so it is reported the same way.
                    short_.Add(def.LabelCap + " (none available)");
                    continue;
                }

                // STEP 3 - merge with whatever is already pending, taking the
                // higher of the two (decision 12). Combined with the floor at
                // zero below, this is also decisions 5 and 6: already-present
                // cargo counts toward the target, and excess is left alone.
                int pending = TransferableReader.CountToTransfer(row);
                int wanted = line.count > pending ? line.count : pending;
                if (wanted <= pending)
                {
                    // Already at or above the template. Nothing to do, and
                    // explicitly nothing to remove.
                    continue;
                }

                // decision 11 - take what the colony actually has and say so
                // if that is less than asked.
                int ceiling = TransferableReader.MaxCount(row);
                int target = ceiling >= 0 && wanted > ceiling ? ceiling : wanted;
                if (target < wanted)
                {
                    short_.Add(def.LabelCap + " " + target + "/" + line.count);
                }

                // decision 8 as revised - fill to capacity in template order.
                // A line that does not fit is SKIPPED and the walk continues,
                // so a heavy line near the top cannot starve a light one below
                // it that would still have fitted.
                if (capacityKnown)
                {
                    float perUnit = def.BaseMass;
                    int added = target - pending;
                    float cost = perUnit * added;

                    if (cost > remaining)
                    {
                        int affordable = perUnit > 0f ? UnityEngine.Mathf.FloorToInt(remaining / perUnit) : added;
                        if (affordable <= 0)
                        {
                            omitted.Add(def.LabelCap.ToString());
                            continue;
                        }

                        target = pending + affordable;
                        cost = perUnit * affordable;
                        omitted.Add(def.LabelCap + " (partial)");
                    }

                    remaining -= cost;
                }

                if (TransferableReader.SetCount(row, target))
                {
                    linesFilled++;
                }
            }

            // STEP 6 - the only case where writing nothing is right, and it
            // needs no invented threshold to detect (architecture 2.2).
            if (linesFilled == 0)
            {
                Messages.Message(
                    "Standard Cargo: nothing from \"" + template.name + "\" fits " + vehicle.LabelShort + ".",
                    vehicle, MessageTypeDefOf.RejectInput, false);
                Core.Logger.Message("apply " + template.name + " to " + vehicle.LabelShort + ": nothing fit, wrote nothing");
                return;
            }

            // STEP 7 - the commit. See architecture 4.3: VF's own accept
            // action is a compiler-generated closure with no stable name, so
            // this replicates it instead.
            bool registered = VehicleReader.RegisterAwaitingLoad(vehicle);

            // STEP 8 - one message, always, covering all three shortfalls.
            Report(vehicle, template, linesFilled, short_, omitted, unresolved, registered);
        }

        private static void Report(Thing vehicle, CargoTemplate template, int linesFilled,
            List<string> short_, List<string> omitted, List<string> unresolved, bool registered)
        {
            var sb = new StringBuilder();
            sb.Append("Standard Cargo: \"").Append(template.name).Append("\" applied to ")
              .Append(vehicle.LabelShort).Append(" - ").Append(linesFilled).Append(" line")
              .Append(linesFilled == 1 ? "" : "s").Append(" set.");

            if (short_.Count > 0)
            {
                sb.Append("\nColony is short: ").Append(string.Join(", ", short_.ToArray()));
            }

            if (omitted.Count > 0)
            {
                sb.Append("\nNo room for: ").Append(string.Join(", ", omitted.ToArray()));
            }

            if (unresolved.Count > 0)
            {
                sb.Append("\nNot available in this save: ").Append(string.Join(", ", unresolved.ToArray()));
            }

            if (!registered)
            {
                sb.Append("\nThe manifest was written but loading did not start - see the log.");
            }

            Messages.Message(sb.ToString(), vehicle,
                registered ? MessageTypeDefOf.TaskCompletion : MessageTypeDefOf.CautionInput, false);

            // One line per apply, which is a deliberate player action - not
            // per line, per def or per click. The standing rule.
            Core.Logger.Message("apply " + template.name + " to " + vehicle.LabelShort + ": " + linesFilled
                + " filled, " + short_.Count + " short, " + omitted.Count + " omitted, "
                + unresolved.Count + " unresolved, registered=" + registered);
        }
    }
}
