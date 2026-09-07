using System.Collections.Generic;
using Verse;

namespace StandardCargoForVehicles.Model
{
    // One line of a template: a ThingDef and how many of it the vehicle
    // should end up holding. Stored by defName rather than by ThingDef,
    // because templates are global (decision 9) and a save that does not load
    // the mod owning that def must still be able to read the template - the
    // line is skipped at apply time, not lost from storage. See decision 14.
    public class CargoLine : IExposable
    {
        public string defName;
        public int count;

        public CargoLine()
        {
        }

        public CargoLine(string defName, int count)
        {
            this.defName = defName;
            this.count = count;
        }

        // Null when the def is not loaded in this save. Callers must handle
        // that - it is the normal case for a template built in a modded
        // colony and opened in a vanilla one.
        public ThingDef Resolve()
        {
            return defName.NullOrEmpty()
                ? null
                : DefDatabase<ThingDef>.GetNamedSilentFail(defName);
        }

        public string LabelOrDefName()
        {
            ThingDef def = Resolve();
            return def != null ? def.LabelCap.ToString() : defName;
        }

        public void ExposeData()
        {
            Scribe_Values.Look(ref defName, "defName");
            Scribe_Values.Look(ref count, "count");
        }
    }

    // A named manifest. Order of `lines` is fill priority (decision 15) - it
    // is the only thing that arbitrates the capacity contest, so the editor
    // must let it be changed and nothing may quietly re-sort it.
    public class CargoTemplate : IExposable
    {
        public string name = "New template";
        public List<CargoLine> lines = new List<CargoLine>();

        // VehicleDefs this template is meant for, by defName - Marshal,
        // Bulldog, Cherokee and so on. Decision 3: the library is global and
        // shared, and this only drives menu ordering, never eligibility. An
        // EMPTY list means "suits everything", so a template is never
        // invisible merely because nobody tagged it.
        public List<string> suitedVehicleDefs = new List<string>();

        public CargoTemplate()
        {
        }

        public CargoTemplate(string name)
        {
            this.name = name;
        }

        public bool Suits(string vehicleDefName)
        {
            return suitedVehicleDefs == null
                || suitedVehicleDefs.Count == 0
                || suitedVehicleDefs.Contains(vehicleDefName);
        }

        // A faithful copy, name and all - what the editor drafts from.
        // Clone() below is the "Copy" button and deliberately renames; using
        // it for a draft would rename the template every time you looked at
        // it. Added 2026-09-07 with the draft editing, architecture 7.
        public CargoTemplate CloneExact()
        {
            var copy = new CargoTemplate(name);
            foreach (CargoLine line in lines)
            {
                copy.lines.Add(new CargoLine(line.defName, line.count));
            }

            copy.suitedVehicleDefs = new List<string>(suitedVehicleDefs);
            return copy;
        }

        // Whether this template says the same thing as another. The editor's
        // dirty test, so that typing a character and typing it back leaves
        // the draft clean - a change FLAG would call that dirty and prompt
        // over nothing.
        //
        // Line order is compared, not just line content: order is fill
        // priority (decision 15), so the same lines in a different order are
        // a different template.
        public bool ContentEquals(CargoTemplate other)
        {
            if (other == null)
            {
                return false;
            }

            if (name != other.name
                || lines.Count != other.lines.Count
                || suitedVehicleDefs.Count != other.suitedVehicleDefs.Count)
            {
                return false;
            }

            for (int i = 0; i < lines.Count; i++)
            {
                if (lines[i].defName != other.lines[i].defName
                    || lines[i].count != other.lines[i].count)
                {
                    return false;
                }
            }

            // Tags are a set - the order they were ticked in means nothing.
            foreach (string tag in suitedVehicleDefs)
            {
                if (!other.suitedVehicleDefs.Contains(tag))
                {
                    return false;
                }
            }

            return true;
        }

        // Overwrite this template's contents from another, keeping the same
        // object so every reference to it stays valid.
        public void CopyFrom(CargoTemplate other)
        {
            name = other.name;

            lines.Clear();
            foreach (CargoLine line in other.lines)
            {
                lines.Add(new CargoLine(line.defName, line.count));
            }

            suitedVehicleDefs.Clear();
            suitedVehicleDefs.AddRange(other.suitedVehicleDefs);
        }

        public CargoTemplate Clone()
        {
            var copy = new CargoTemplate(name + " (copy)");
            foreach (CargoLine line in lines)
            {
                copy.lines.Add(new CargoLine(line.defName, line.count));
            }

            copy.suitedVehicleDefs = new List<string>(suitedVehicleDefs);
            return copy;
        }

        public void ExposeData()
        {
            Scribe_Values.Look(ref name, "name", "New template");
            Scribe_Collections.Look(ref lines, "lines", LookMode.Deep);
            Scribe_Collections.Look(ref suitedVehicleDefs, "suitedVehicleDefs", LookMode.Value);

            // Scribe hands back null for an empty collection, and every other
            // member here assumes these are non-null.
            if (lines == null)
            {
                lines = new List<CargoLine>();
            }

            if (suitedVehicleDefs == null)
            {
                suitedVehicleDefs = new List<string>();
            }
        }
    }
}
