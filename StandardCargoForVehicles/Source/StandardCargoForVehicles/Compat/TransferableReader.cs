using System;
using System.Reflection;
using RimWorld;
using Verse;

namespace StandardCargoForVehicles.Compat
{
    // TransferableOneWay is a vanilla RimWorld type, not a Vehicle Framework
    // one, so this could in principle be a compile-time reference. It is
    // reflection anyway, for one reason: the list handed back by
    // Dialog_LoadCargo is typed against VF's build, and binding its element
    // type at compile time was the one thing that could not be verified
    // offline against this install. Reading members off the runtime object
    // costs a little speed on a dialog that opens once per click and removes
    // the risk entirely.
    public static class TransferableReader
    {
        private static Type cached;
        private static PropertyInfo anyThingProp;
        private static PropertyInfo countToTransferProp;
        private static MethodInfo adjustToMethod;
        private static PropertyInfo maxCountProp;

        private static void Bind(object transferable)
        {
            Type t = transferable.GetType();
            if (cached == t)
            {
                return;
            }

            cached = t;

            // Plain reflection rather than AccessTools: these members are
            // expected to be absent on some builds, and AccessTools logs a
            // warning of its own every time it misses. One warning from us is
            // the whole budget.
            const BindingFlags Flags = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance;
            anyThingProp = t.GetProperty("AnyThing", Flags);
            countToTransferProp = t.GetProperty("CountToTransfer", Flags);
            maxCountProp = t.GetProperty("MaxCount", Flags);
            adjustToMethod = t.GetMethod("AdjustTo", Flags, null, new[] { typeof(int) }, null);

            if (anyThingProp == null || countToTransferProp == null)
            {
                Core.Logger.Warning("TransferableOneWay did not expose AnyThing / CountToTransfer - templates cannot be applied.");
            }
        }

        // The row's first Thing, or null. Everything below reads through
        // this rather than touching the property twice.
        private static Thing AnyThing(object transferable)
        {
            if (transferable == null)
            {
                return null;
            }

            Bind(transferable);
            if (anyThingProp == null)
            {
                return null;
            }

            try
            {
                return anyThingProp.GetValue(transferable, null) as Thing;
            }
            catch (Exception e)
            {
                Core.Logger.Warning("AnyThing threw: " + e.Message);
                return null;
            }
        }

        // The ThingDef this row stands for, or null - and for a crated
        // building that is the def of the BUILDING, not the crate.
        //
        // Every minifiable building in the game collapses to one of two defs
        // (`MinifiedThing`, `MinifiedTree`), so `thing.def` cannot tell a bed
        // from a table. `GetInnerIfMinified` is vanilla and returns the thing
        // itself when it is not minified, so this is safe for every row.
        // Architecture 2.4 - this one call is what makes every caller above
        // speak in real defs.
        public static ThingDef DefOf(object transferable)
        {
            return AnyThing(transferable)?.GetInnerIfMinified()?.def;
        }

        // What one unit of this row actually weighs, for the mass advisory
        // (architecture 2.5). `ThingDef.BaseMass` is the def's abstract mass:
        // blind to stuff, and for a crated building it prices the empty crate.
        // The Thing's own stat is neither.
        public static float MassOf(object transferable)
        {
            Thing thing = AnyThing(transferable);
            if (thing == null)
            {
                return 0f;
            }

            try
            {
                return thing.GetStatValue(StatDefOf.Mass);
            }
            catch
            {
                return 0f;
            }
        }

        public static int CountToTransfer(object transferable)
        {
            if (transferable == null)
            {
                return 0;
            }

            Bind(transferable);
            if (countToTransferProp == null)
            {
                return 0;
            }

            try
            {
                return (int)countToTransferProp.GetValue(transferable, null);
            }
            catch
            {
                return 0;
            }
        }

        // How many of this the colony can actually supply. -1 when VF did not
        // expose it, which callers read as "no known ceiling".
        public static int MaxCount(object transferable)
        {
            if (transferable == null)
            {
                return -1;
            }

            Bind(transferable);
            if (maxCountProp == null)
            {
                return -1;
            }

            try
            {
                return (int)maxCountProp.GetValue(transferable, null);
            }
            catch
            {
                return -1;
            }
        }

        // AdjustTo is preferred where it exists because it clamps to the
        // transferable's own limits; the setter is the fallback and does not.
        public static bool SetCount(object transferable, int count)
        {
            if (transferable == null)
            {
                return false;
            }

            Bind(transferable);

            try
            {
                if (adjustToMethod != null)
                {
                    adjustToMethod.Invoke(transferable, new object[] { count });
                    return true;
                }

                if (countToTransferProp != null && countToTransferProp.CanWrite)
                {
                    countToTransferProp.SetValue(transferable, count, null);
                    return true;
                }
            }
            catch (Exception e)
            {
                Core.Logger.Warning("could not set a transferable count: " + e.Message);
            }

            return false;
        }
    }
}
