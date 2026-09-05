using System;
using System.Reflection;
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

        // The ThingDef this row stands for, or null.
        public static ThingDef DefOf(object transferable)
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
                var thing = anyThingProp.GetValue(transferable, null) as Thing;
                return thing?.def;
            }
            catch (Exception e)
            {
                Core.Logger.Warning("AnyThing threw: " + e.Message);
                return null;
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
