using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using HarmonyLib;
using Verse;

namespace StandardCargoForVehicles.Compat
{
    // EVERY Vehicle Framework access in this mod goes through here. Nothing
    // else in the assembly names a Vehicles type, and Vehicles.dll never
    // enters lib\ - the same rule DoNotBeLazy's VehicleCompat and RimWar
    // Odds' RimWarReader follow. About.xml declares VF as a modDependency so
    // RimWorld warns the player, but that is a warning, not a compile-time
    // reference (architecture 4.1).
    //
    // Everything is resolved once, lazily, on first use. Every member is
    // null-checked at the point of use rather than assumed, because a VF
    // update can rename any of this and the failure must be a logged warning
    // and an inert mod, never an exception storm.
    public static class VehicleReader
    {
        private static bool resolved;

        private static Type vehiclePawnType;
        private static Type vehicleDefType;
        private static Type dialogLoadCargoType;
        private static Type reservationManagerType;

        private static ConstructorInfo dialogCtor;
        private static FieldInfo transferablesField;
        private static MethodInfo recacheMethod;
        private static PropertyInfo massUsageProp;
        private static PropertyInfo massCapacityProp;
        private static MethodInfo registerListerMethod;
        private static FieldInfo cargoToLoadField;

        // The string key VF itself uses for "this vehicle is waiting to be
        // loaded". Verified 2026-09-02; a plain string, not a def.
        private const string LoadVehicleKey = "LoadVehicle";

        private static void Resolve()
        {
            if (resolved)
            {
                return;
            }

            resolved = true;

            vehiclePawnType = AccessTools.TypeByName("Vehicles.VehiclePawn");
            vehicleDefType = AccessTools.TypeByName("Vehicles.VehicleDef");
            dialogLoadCargoType = AccessTools.TypeByName("Vehicles.Dialog_LoadCargo");
            reservationManagerType = AccessTools.TypeByName("Vehicles.VehicleReservationManager");

            if (vehiclePawnType == null || vehicleDefType == null)
            {
                Core.Logger.Warning("Vehicles.VehiclePawn / Vehicles.VehicleDef did not resolve - Vehicle Framework is missing or has renamed them. No cargo template options will be offered.");
                return;
            }

            if (dialogLoadCargoType != null)
            {
                // VF's own loading dialog is used headlessly - constructed,
                // read and written, never shown. That is deliberate: it owns
                // the mass arithmetic and the transferable list, and
                // reimplementing either would drift from VF on the next
                // update. See architecture 4.3.
                dialogCtor = AccessTools.GetDeclaredConstructors(dialogLoadCargoType)
                    ?.Find(c => c.GetParameters().Length == 1);

                transferablesField = AccessTools.Field(dialogLoadCargoType, "transferables");
                recacheMethod = AccessTools.Method(dialogLoadCargoType, "CalculateAndRecacheTransferables");
                massUsageProp = AccessTools.Property(dialogLoadCargoType, "MassUsage");
                massCapacityProp = AccessTools.Property(dialogLoadCargoType, "MassCapacity");
            }

            if (reservationManagerType != null)
            {
                registerListerMethod = AccessTools.Method(reservationManagerType, "RegisterLister");
            }

            // The pending manifest, straight off the vehicle. Verified
            // 2026-09-05 by reflection over the 1.5 assembly this machine
            // loads: a PUBLIC INSTANCE field on Vehicles.VehiclePawn, typed
            // List<RimWorld.TransferableOneWay>.
            //
            // WorkGiver_CarryToVehicle.ThingOwner was tried first and was the
            // wrong tool twice over - it is an INSTANCE method on the
            // WorkGiver (not the vehicle) taking a VehiclePawn, so calling it
            // needs a WorkGiver instance nobody has to hand. This field needs
            // none of that.
            cargoToLoadField = AccessTools.Field(vehiclePawnType, "cargoToLoad");
            if (cargoToLoadField == null)
            {
                Core.Logger.Warning("Vehicles.VehiclePawn.cargoToLoad did not resolve - a template captured from a vehicle will cover only what is already aboard, not what is still on the way.");
            }

            if (dialogCtor == null || transferablesField == null || recacheMethod == null)
            {
                Core.Logger.Warning("Vehicles.Dialog_LoadCargo did not expose the members this mod needs (ctor / transferables / CalculateAndRecacheTransferables). Templates cannot be applied; the editor still works.");
            }

            if (massCapacityProp == null || massUsageProp == null)
            {
                Core.Logger.Warning("Vehicles.Dialog_LoadCargo.MassUsage / MassCapacity did not resolve - the capacity check is disabled and templates will be applied without one.");
            }

            if (registerListerMethod == null)
            {
                Core.Logger.Warning("Vehicles.VehicleReservationManager.RegisterLister did not resolve - a written manifest will not start loading on its own.");
            }

            Core.Logger.Message("Vehicle Framework resolved.");
        }

        public static bool Available
        {
            get
            {
                Resolve();
                return vehiclePawnType != null;
            }
        }

        // The method the whole user interface hangs off. VehiclePawn
        // OVERRIDES Pawn.GetGizmos, and Harmony patches the specific method
        // it is handed - so patching the base class reaches nothing, which
        // is exactly what shipped on 2026-09-05 and produced a mod with no
        // buttons. DeclaredOnly is deliberate: if a future VF stops
        // overriding it, resolving the inherited base method here would
        // silently patch the wrong thing again.
        public static MethodInfo VehiclePawnGetGizmos()
        {
            Resolve();
            if (vehiclePawnType == null)
            {
                return null;
            }

            return vehiclePawnType.GetMethod(
                "GetGizmos",
                BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.DeclaredOnly,
                null,
                Type.EmptyTypes,
                null);
        }

        public static bool CanApply
        {
            get
            {
                Resolve();
                return dialogCtor != null && transferablesField != null && recacheMethod != null;
            }
        }

        public static bool IsVehicle(Thing thing)
        {
            Resolve();
            return vehiclePawnType != null && thing != null && vehiclePawnType.IsInstanceOfType(thing);
        }

        // VehicleDef is a ThingDef subclass, so the defName is reachable
        // without touching a Vehicles type at all - it is the ordinary
        // thing.def.defName. Marshal, Bulldog and Cherokee are each one of
        // these.
        public static string VehicleDefNameOf(Thing vehicle)
        {
            return vehicle?.def?.defName;
        }

        // Every VehicleDef currently loaded, as (defName, label) pairs, for
        // the editor's type picker. Walks ThingDef rather than VehicleDef so
        // no Vehicles type is named; the filter is a runtime type test.
        public static List<KeyValuePair<string, string>> AllVehicleDefs()
        {
            Resolve();
            var result = new List<KeyValuePair<string, string>>();
            if (vehicleDefType == null)
            {
                return result;
            }

            foreach (ThingDef def in DefDatabase<ThingDef>.AllDefsListForReading)
            {
                if (vehicleDefType.IsInstanceOfType(def))
                {
                    result.Add(new KeyValuePair<string, string>(def.defName, def.LabelCap.ToString()));
                }
            }

            result.Sort((a, b) => string.Compare(a.Value, b.Value, StringComparison.CurrentCultureIgnoreCase));
            return result;
        }

        // A headless Dialog_LoadCargo for this vehicle, with its transferable
        // list already built from what the colony holds. Never shown. Returns
        // null on any failure, having logged it.
        public static object OpenHeadlessCargoDialog(Thing vehicle)
        {
            Resolve();
            if (!CanApply || vehicle == null)
            {
                return null;
            }

            try
            {
                object dialog = dialogCtor.Invoke(new object[] { vehicle });
                recacheMethod.Invoke(dialog, null);
                return dialog;
            }
            catch (Exception e)
            {
                Core.Logger.Warning("could not build a cargo dialog for " + vehicle.LabelShort + ": " + e.Message);
                return null;
            }
        }

        // Everything the vehicle is physically carrying right now.
        //
        // A VehiclePawn IS a Verse.Pawn - confirmed, its base type - and VF
        // keeps cargo in the inherited vanilla Pawn_InventoryTracker;
        // VehiclePawn.TakeFromInventory is the giveaway. So this needs NO
        // Vehicle Framework reflection at all, which is the best kind of
        // compatibility code: there is nothing here for a VF update to break.
        public static IEnumerable<Thing> CargoContents(Thing vehicle)
        {
            if (!(vehicle is Pawn pawn) || pawn.inventory?.innerContainer == null)
            {
                yield break;
            }

            foreach (Thing t in pawn.inventory.innerContainer)
            {
                yield return t;
            }
        }

        // What is still being hauled TO the vehicle - VehiclePawn.cargoToLoad,
        // a List<TransferableOneWay>. Returned as a plain IList so callers
        // read the rows through TransferableReader and this assembly never
        // names a VF type.
        //
        // Empty is ambiguous on purpose: it means "nothing pending" OR "the
        // field did not resolve". The resolve above warns in the second case,
        // which is where that distinction belongs.
        public static IList PendingCargo(Thing vehicle)
        {
            Resolve();
            if (cargoToLoadField == null || vehicle == null)
            {
                return null;
            }

            try
            {
                return cargoToLoadField.GetValue(vehicle) as IList;
            }
            catch (Exception e)
            {
                Core.Logger.Warning("could not read " + vehicle.LabelShort + "'s pending cargo: " + e.Message);
                return null;
            }
        }

        public static IList Transferables(object dialog)
        {
            Resolve();
            if (dialog == null || transferablesField == null)
            {
                return null;
            }

            return transferablesField.GetValue(dialog) as IList;
        }

        // Both return -1 when VF did not expose them, which callers must read
        // as "no capacity check possible" rather than "no capacity".
        public static float MassUsage(object dialog)
        {
            Resolve();
            if (dialog == null || massUsageProp == null)
            {
                return -1f;
            }

            try
            {
                return (float)massUsageProp.GetValue(dialog, null);
            }
            catch (Exception e)
            {
                Core.Logger.Warning("MassUsage threw: " + e.Message);
                return -1f;
            }
        }

        public static float MassCapacity(object dialog)
        {
            Resolve();
            if (dialog == null || massCapacityProp == null)
            {
                return -1f;
            }

            try
            {
                return (float)massCapacityProp.GetValue(dialog, null);
            }
            catch (Exception e)
            {
                Core.Logger.Warning("MassCapacity threw: " + e.Message);
                return -1f;
            }
        }

        // HALF ONE OF THE COMMIT, and the half that was missing until
        // 2026-09-06. VF's accept button does TWO things and the build only
        // did the second:
        //
        //     vehicle.cargoToLoad = transferables.Where(t => t.CountToTransfer > 0).ToList();
        //     ...RegisterLister(vehicle, "LoadVehicle");
        //
        // Writing counts onto the headless dialog's own `transferables` list
        // writes them onto an object that is garbage a moment later. **The
        // manifest lives on the vehicle.** Architecture 6.1.
        //
        // It MERGES rather than assigning, which is where this departs from
        // VF deliberately: VF can assign because a human is looking at the
        // whole dialog, while this mod only ever adds (decisions 6 and 12).
        // Anything already queued that the template did not mention is
        // carried across untouched, and no count is ever lowered.
        //
        // Returns the entry count of the manifest actually written, or -1 if
        // nothing could be written.
        public static int WriteManifest(Thing vehicle, IList dialogRows)
        {
            Resolve();
            if (cargoToLoadField == null || vehicle == null || dialogRows == null)
            {
                Core.Logger.Warning("cannot write a manifest - VehiclePawn.cargoToLoad did not resolve.");
                return -1;
            }

            try
            {
                var existing = cargoToLoadField.GetValue(vehicle) as IList;

                // Built from the FIELD's own type rather than a type this
                // assembly names, so the list handed back is exactly the one
                // VF expects to find there.
                var merged = (IList)Activator.CreateInstance(cargoToLoadField.FieldType);

                // Which of the vehicle's existing rows a dialog row has
                // superseded. Indexed by the unwrapped def, same as the
                // applier - see TransferableReader.DefOf.
                var existingByDef = new Dictionary<ThingDef, object>();
                if (existing != null)
                {
                    foreach (object row in existing)
                    {
                        ThingDef def = TransferableReader.DefOf(row);
                        if (def != null && !existingByDef.ContainsKey(def))
                        {
                            existingByDef[def] = row;
                        }
                    }
                }

                var superseded = new HashSet<object>();

                foreach (object row in dialogRows)
                {
                    int wanted = TransferableReader.CountToTransfer(row);
                    if (wanted <= 0)
                    {
                        continue;
                    }

                    ThingDef def = TransferableReader.DefOf(row);
                    if (def != null && existingByDef.TryGetValue(def, out object old))
                    {
                        int already = TransferableReader.CountToTransfer(old);

                        // Never lower. The dialog's row is the fresher of the
                        // two - its ceiling reflects what the colony holds
                        // now - so it is preferred, but only if taking it
                        // does not cost the vehicle something it had already
                        // been promised.
                        if (wanted < already)
                        {
                            TransferableReader.SetCount(row, already);
                            wanted = TransferableReader.CountToTransfer(row);
                        }

                        superseded.Add(old);
                        if (wanted < already)
                        {
                            // The row could not be raised that far, so the
                            // old promise stands instead of being cut.
                            merged.Add(old);
                            continue;
                        }
                    }

                    merged.Add(row);
                }

                // Everything queued that the template never mentioned.
                //
                // A row whose def is null is DROPPED rather than carried
                // across. This is not theoretical: the 2026-09-06 log shows
                // three of them on load -
                //
                //   Could not resolve reference to object with loadID
                //   Thing_RawRice16738660 ... curParent=RimWorld.TransferableOneWay
                //   Some of the things were null after loading.
                //
                // A saved manifest holds direct Thing references, and those
                // go stale when the thing is eaten, burned or hauled away
                // between sessions. Such a row names nothing haulable, so
                // carrying it forward preserves nothing and leaves a dead
                // entry in the manifest for a hauler to trip over.
                int dead = 0;
                if (existing != null)
                {
                    foreach (object row in existing)
                    {
                        if (superseded.Contains(row) || TransferableReader.CountToTransfer(row) <= 0)
                        {
                            continue;
                        }

                        if (TransferableReader.DefOf(row) == null)
                        {
                            dead++;
                            continue;
                        }

                        merged.Add(row);
                    }
                }

                if (dead > 0)
                {
                    Core.Logger.Message("dropped " + dead + " dead manifest row(s) on "
                        + vehicle.LabelShort + " - their things no longer exist");
                }

                cargoToLoadField.SetValue(vehicle, merged);
                return merged.Count;
            }
            catch (Exception e)
            {
                Core.Logger.Warning("could not write " + vehicle.LabelShort + "'s manifest: " + e.Message);
                return -1;
            }
        }

        // HALF TWO OF THE COMMIT. VF's own accept action lives in a
        // compiler-generated closure inside BottomButtons, which has no
        // stable name to call, so this replicates what it does instead.
        // Architecture 4.3 chose this over invoking the closure precisely
        // because RegisterLister is a name VF is unlikely to change.
        //
        // **Call WriteManifest first.** Registering a vehicle whose
        // cargoToLoad is still empty is exactly the bug of 2026-09-05: it
        // logs success and nothing hauls.
        public static bool RegisterAwaitingLoad(Thing vehicle)
        {
            Resolve();
            if (registerListerMethod == null || vehicle?.Map == null || reservationManagerType == null)
            {
                return false;
            }

            try
            {
                object manager = vehicle.Map.components
                    .Find(c => reservationManagerType.IsInstanceOfType(c));
                if (manager == null)
                {
                    Core.Logger.Warning("no VehicleReservationManager on this map - the manifest was written but nothing will start loading.");
                    return false;
                }

                registerListerMethod.Invoke(manager, new object[] { vehicle, LoadVehicleKey });
                return true;
            }
            catch (Exception e)
            {
                Core.Logger.Warning("RegisterLister threw: " + e.Message);
                return false;
            }
        }
    }
}
