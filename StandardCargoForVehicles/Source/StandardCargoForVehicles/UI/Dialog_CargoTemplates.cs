using System;
using System.Collections.Generic;
using RimWorld;
using StandardCargoForVehicles.Apply;
using StandardCargoForVehicles.Compat;
using StandardCargoForVehicles.Core;
using StandardCargoForVehicles.Model;
using UnityEngine;
using Verse;

namespace StandardCargoForVehicles.UI
{
    // The template editor (decision 2 - our own dialog, not a patch on VF's).
    // Opened from a gizmo on a selected vehicle (decision 13).
    //
    // IT EDITS THE GLOBAL LIBRARY, not anything belonging to the vehicle that
    // opened it. The vehicle is the doorway, not the subject, and the header
    // says so - a player who opens this from a motorcycle and edits the truck
    // loadout has been misled by our own UI.
    public class Dialog_CargoTemplates : Window
    {
        private readonly string openedFromDefName;
        private readonly string openedFromLabel;

        // Held for the "From this vehicle" button (decision 16). The dialog
        // still edits the GLOBAL library - this is the one thing in here
        // that reads the vehicle it was opened from.
        private readonly Thing openedFrom;

        // Architecture 7: the dialog NEVER edits a stored template. `origin`
        // is the stored one being looked at (null for a template that does
        // not exist yet), `draft` is the detached copy every edit lands on.
        private CargoTemplate origin;
        private CargoTemplate draft;

        // Set while a confirmed action is closing the window, so
        // OnCloseRequest lets it through instead of prompting again.
        private bool closingConfirmed;

        private Vector2 templateScroll;
        private Vector2 lineScroll;

        private const float ListWidth = 200f;
        private const float RowHeight = 28f;

        public override Vector2 InitialSize => new Vector2(760f, 560f);

        public Dialog_CargoTemplates(Thing openedFrom)
        {
            this.openedFrom = openedFrom;
            openedFromDefName = VehicleReader.VehicleDefNameOf(openedFrom);
            openedFromLabel = openedFrom?.def?.LabelCap;

            doCloseX = true;
            doCloseButton = true;
            forcePause = true;
            absorbInputAroundWindow = true;

            if (Templates.Count > 0)
            {
                Select(Templates[0]);
            }
        }

        // Start drafting from a stored template. The caller is responsible
        // for having resolved any previous draft first.
        private void Select(CargoTemplate stored)
        {
            origin = stored;
            draft = stored?.CloneExact();
        }

        // A draft with no stored counterpart, or one that no longer says what
        // the stored template says. Content equality rather than a change
        // flag, so typing a character and typing it back is not "dirty".
        private bool IsDirty
        {
            get
            {
                if (draft == null)
                {
                    return false;
                }

                return origin == null || !draft.ContentEquals(origin);
            }
        }

        // Every route out of a draft funnels through here: picking another
        // template in the list, and closing the window by X, button or
        // Escape. `proceed` runs once the draft is resolved, or never if the
        // player cancels.
        private void LeaveDraft(Action proceed)
        {
            if (!IsDirty)
            {
                proceed();
                return;
            }

            Find.WindowStack.Add(new Dialog_ConfirmTemplateChanges(
                draft.name,
                origin != null,
                () => { CommitOverwrite(); proceed(); },
                () => { CommitAsNew(); proceed(); },
                () => { draft = null; origin = null; proceed(); }));
        }

        private void CommitOverwrite()
        {
            origin.CopyFrom(draft);
            Save();
            Core.Logger.Message("template overwritten: " + origin.name + " (" + origin.lines.Count + " line(s))");
        }

        private void CommitAsNew()
        {
            CargoTemplate saved = draft.CloneExact();
            Templates.Add(saved);
            origin = saved;
            draft = saved.CloneExact();
            Save();
            Core.Logger.Message("template saved as new: " + saved.name + " (" + saved.lines.Count + " line(s))");
        }

        private static void Save()
        {
            StandardCargoForVehiclesMod.Settings.Write();
        }

        private static List<CargoTemplate> Templates => StandardCargoForVehiclesMod.Settings.templates;

        public override void DoWindowContents(Rect inRect)
        {
            var header = new Rect(inRect.x, inRect.y, inRect.width, 46f);
            Text.Font = GameFont.Medium;
            Widgets.Label(header, "Cargo templates");
            Text.Font = GameFont.Small;

            GUI.color = Color.gray;
            Widgets.Label(new Rect(header.x, header.y + 26f, header.width, 20f),
                "Shared by every save. Editing here changes them everywhere, not just for "
                + (openedFromLabel ?? "this vehicle") + ".");
            GUI.color = Color.white;

            float top = inRect.y + 52f;
            float bottom = inRect.height - 40f;

            DrawTemplateList(new Rect(inRect.x, top, ListWidth, bottom - top));
            DrawTemplateDetail(new Rect(inRect.x + ListWidth + 12f, top,
                inRect.width - ListWidth - 12f, bottom - top));
        }

        private void DrawTemplateList(Rect rect)
        {
            Widgets.DrawMenuSection(rect);
            var inner = rect.ContractedBy(4f);

            // Two buttons on the bottom row now: an empty template, and one
            // captured off the vehicle this dialog was opened from
            // (decision 16).
            var fromRect = new Rect(inner.x, inner.yMax - RowHeight, inner.width, RowHeight);
            bool canCapture = openedFrom != null;
            if (Widgets.ButtonText(fromRect, "+ From this vehicle", active: canCapture))
            {
                CargoTemplate captured = TemplateBuilder.FromVehicle(
                    openedFrom, (openedFromLabel ?? "Vehicle") + " loadout");

                if (captured.lines.Count == 0)
                {
                    Messages.Message(
                        "Standard Cargo: " + openedFrom.LabelShort + " is carrying nothing and has nothing on the way, so there was nothing to capture.",
                        MessageTypeDefOf.RejectInput, false);
                }
                else
                {
                    // Architecture 7: a capture is a DRAFT. It used to be
                    // added to the library on the spot, so a stray click
                    // added a template nobody asked for.
                    LeaveDraft(() =>
                    {
                        origin = null;
                        draft = captured;
                    });
                }
            }

            if (!canCapture)
            {
                TooltipHandler.TipRegion(fromRect,
                    "Open this dialog from a vehicle to capture what it is carrying.");
            }

            var addRect = new Rect(inner.x, inner.yMax - RowHeight * 2f - 4f, inner.width, RowHeight);
            if (Widgets.ButtonText(addRect, "+ New template"))
            {
                var created = new CargoTemplate("Template " + (Templates.Count + 1));

                // Convenience only: a template made from a vehicle starts
                // tagged for that vehicle's type. This is NOT the library
                // being scoped to the vehicle - the tag is editable and can
                // be removed, and an untagged template suits everything.
                if (!openedFromDefName.NullOrEmpty())
                {
                    created.suitedVehicleDefs.Add(openedFromDefName);
                }

                LeaveDraft(() =>
                {
                    origin = null;
                    draft = created;
                });
            }

            var listRect = new Rect(inner.x, inner.y, inner.width, inner.height - RowHeight * 2f - 10f);

            // An unsaved new draft gets a row of its own at the bottom - it
            // is not in the library yet and must not look as though it is.
            bool pendingRow = draft != null && origin == null;
            int rows = Templates.Count + (pendingRow ? 1 : 0);

            var view = new Rect(0f, 0f, listRect.width - 16f, rows * RowHeight);
            Widgets.BeginScrollView(listRect, ref templateScroll, view);

            float y = 0f;
            foreach (CargoTemplate t in Templates)
            {
                var row = new Rect(0f, y, view.width, RowHeight);
                if (t == origin)
                {
                    Widgets.DrawHighlightSelected(row);
                }

                // Greyed when it does not suit the vehicle this was opened
                // from - the same signal the apply menu uses, so the two
                // agree. Still selectable and still editable.
                bool suits = t.Suits(openedFromDefName);
                if (!suits)
                {
                    GUI.color = Color.gray;
                }

                // The row shows the STORED name. The draft's name lives in
                // the detail pane; showing it here would make an unsaved
                // rename look committed.
                Widgets.Label(new Rect(row.x + 4f, row.y + 4f, row.width - 8f, row.height),
                    t.name + (t == origin && IsDirty ? " *" : ""));
                GUI.color = Color.white;

                if (Widgets.ButtonInvisible(row))
                {
                    CargoTemplate clicked = t;
                    if (clicked != origin)
                    {
                        LeaveDraft(() => Select(clicked));
                    }
                }

                y += RowHeight;
            }

            if (pendingRow)
            {
                var row = new Rect(0f, y, view.width, RowHeight);
                Widgets.DrawHighlightSelected(row);
                GUI.color = new Color(1f, 0.9f, 0.5f);
                Widgets.Label(new Rect(row.x + 4f, row.y + 4f, row.width - 8f, row.height),
                    draft.name + " (unsaved)");
                GUI.color = Color.white;
            }

            Widgets.EndScrollView();
        }

        private void DrawTemplateDetail(Rect rect)
        {
            Widgets.DrawMenuSection(rect);
            var inner = rect.ContractedBy(6f);

            if (draft == null)
            {
                Widgets.Label(inner, "No template selected.");
                return;
            }

            float y = inner.y;

            Widgets.Label(new Rect(inner.x, y, 50f, 24f), "Name");
            draft.name = Widgets.TextField(new Rect(inner.x + 54f, y, 260f, 24f), draft.name);

            if (Widgets.ButtonText(new Rect(inner.xMax - 150f, y, 70f, 24f), "Copy"))
            {
                CargoTemplate copy = draft.Clone();
                LeaveDraft(() =>
                {
                    origin = null;
                    draft = copy;
                });
                return;
            }

            // Delete is NOT drafted - architecture 7. It is an explicit
            // destructive click on a stored template rather than a stray
            // keystroke, and putting it behind the unsaved-changes prompt
            // would read as a bug. Disabled for a draft that was never
            // saved; there is nothing stored to delete.
            if (Widgets.ButtonText(new Rect(inner.xMax - 74f, y, 74f, 24f), "Delete",
                    active: origin != null))
            {
                Templates.Remove(origin);
                Save();
                Core.Logger.Message("template deleted: " + origin.name);
                Select(Templates.Count > 0 ? Templates[0] : null);
                return;
            }

            y += 30f;

            // --- vehicle type tags (decision 3) ---
            string tags = draft.suitedVehicleDefs.Count == 0
                ? "any vehicle"
                : string.Join(", ", VehicleLabels(draft.suitedVehicleDefs).ToArray());
            Widgets.Label(new Rect(inner.x, y, 60f, 24f), "Suits");
            if (Widgets.ButtonText(new Rect(inner.x + 54f, y, inner.width - 54f, 24f), tags))
            {
                OpenVehicleTypeMenu();
            }

            y += 30f;

            GUI.color = Color.gray;
            Widgets.Label(new Rect(inner.x, y, inner.width, 20f),
                "Order is fill priority: when the vehicle runs out of room, lines nearer the top are loaded first.");
            GUI.color = Color.white;
            y += 24f;

            // --- lines ---
            var addRect = new Rect(inner.x, inner.yMax - RowHeight, 140f, RowHeight);
            if (Widgets.ButtonText(addRect, "+ Add item"))
            {
                OpenAddItemMenu();
            }

            // Saving without leaving. The prompt on the way out is the
            // safety net, not the only way to commit.
            bool dirty = IsDirty;
            if (Widgets.ButtonText(new Rect(inner.xMax - 250f, inner.yMax - RowHeight, 120f, RowHeight),
                    "Save", active: dirty && origin != null))
            {
                CommitOverwrite();
            }

            if (Widgets.ButtonText(new Rect(inner.xMax - 124f, inner.yMax - RowHeight, 124f, RowHeight),
                    "Save as new", active: dirty || origin == null))
            {
                CommitAsNew();
            }

            if (dirty)
            {
                GUI.color = new Color(1f, 0.9f, 0.5f);
                Widgets.Label(new Rect(inner.x + 150f, inner.yMax - RowHeight + 6f, 200f, 24f),
                    origin == null ? "unsaved new template" : "unsaved changes");
                GUI.color = Color.white;
            }

            var listRect = new Rect(inner.x, y, inner.width, inner.yMax - y - RowHeight - 6f);
            var view = new Rect(0f, 0f, listRect.width - 16f, draft.lines.Count * RowHeight);
            Widgets.BeginScrollView(listRect, ref lineScroll, view);

            float ly = 0f;
            for (int i = 0; i < draft.lines.Count; i++)
            {
                CargoLine line = draft.lines[i];
                var row = new Rect(0f, ly, view.width, RowHeight);

                if (i % 2 == 1)
                {
                    Widgets.DrawLightHighlight(row);
                }

                // Decision 14 made visible: a line naming a def this save does
                // not load is shown greyed and KEPT, not deleted. It works
                // again in a save that does load that mod.
                bool resolves = line.Resolve() != null;
                if (!resolves)
                {
                    GUI.color = Color.gray;
                }

                Widgets.Label(new Rect(row.x + 4f, row.y + 4f, row.width - 250f, row.height),
                    line.LabelOrDefName() + (resolves ? "" : "  (not in this save)"));
                GUI.color = Color.white;

                string buf = line.count.ToString();
                Widgets.TextFieldNumeric(new Rect(row.xMax - 240f, row.y + 2f, 70f, 24f),
                    ref line.count, ref buf, 0f, 1000000f);

                if (i > 0 && Widgets.ButtonText(new Rect(row.xMax - 160f, row.y + 2f, 28f, 24f), "^"))
                {
                    draft.lines[i] = draft.lines[i - 1];
                    draft.lines[i - 1] = line;
                }

                if (i < draft.lines.Count - 1
                    && Widgets.ButtonText(new Rect(row.xMax - 128f, row.y + 2f, 28f, 24f), "v"))
                {
                    draft.lines[i] = draft.lines[i + 1];
                    draft.lines[i + 1] = line;
                }

                if (Widgets.ButtonText(new Rect(row.xMax - 90f, row.y + 2f, 74f, 24f), "Remove"))
                {
                    draft.lines.RemoveAt(i);
                    break;
                }

                ly += RowHeight;
            }

            Widgets.EndScrollView();
        }

        private static List<string> VehicleLabels(List<string> defNames)
        {
            var labels = new List<string>();
            foreach (string n in defNames)
            {
                ThingDef def = DefDatabase<ThingDef>.GetNamedSilentFail(n);
                labels.Add(def != null ? def.LabelCap.ToString() : n);
            }

            return labels;
        }

        private void OpenVehicleTypeMenu()
        {
            var options = new List<FloatMenuOption>
            {
                new FloatMenuOption("Any vehicle (clear all)", () => draft.suitedVehicleDefs.Clear())
            };

            foreach (KeyValuePair<string, string> pair in VehicleReader.AllVehicleDefs())
            {
                string defName = pair.Key;
                bool on = draft.suitedVehicleDefs.Contains(defName);
                options.Add(new FloatMenuOption((on ? "✓ " : "    ") + pair.Value, () =>
                {
                    if (draft.suitedVehicleDefs.Contains(defName))
                    {
                        draft.suitedVehicleDefs.Remove(defName);
                    }
                    else
                    {
                        draft.suitedVehicleDefs.Add(defName);
                    }
                }));
            }

            if (options.Count == 1)
            {
                options.Add(new FloatMenuOption("No vehicle types found", null));
            }

            Find.WindowStack.Add(new FloatMenu(options));
        }

        // Decision 7: exact ThingDef, no stuff and no quality, so the picker
        // is a flat list of defs and nothing more.
        //
        // Two clauses were added 2026-09-06 (architecture 3.8, "the word
        // minified never appears"):
        //
        //   - crate defs are EXCLUDED. `MinifiedThing` and `MinifiedTree` are
        //     ordinary haulable items as far as RimWorld is concerned, so the
        //     old filter offered exactly one entry called "minified thing" -
        //     useless, because every minifiable building in the game shares
        //     it.
        //   - minifiable BUILDINGS are INCLUDED, by their own name. They are
        //     not `ThingCategory.Item` and are not `EverHaulable`, so nothing
        //     else in this filter would reach them.
        private void OpenAddItemMenu()
        {
            var options = new List<FloatMenuOption>();
            foreach (ThingDef def in DefDatabase<ThingDef>.AllDefsListForReading)
            {
                if (!IsOfferable(def))
                {
                    continue;
                }

                ThingDef captured = def;
                options.Add(new FloatMenuOption(def.LabelCap, () =>
                    draft.lines.Add(new CargoLine(captured.defName, 1))));
            }

            options.SortBy(o => o.Label);
            Find.WindowStack.Add(new FloatMenu(options));
        }

        private static bool IsOfferable(ThingDef def)
        {
            if (def == null || IsCrate(def))
            {
                return false;
            }

            return (def.EverHaulable && def.category == ThingCategory.Item) || def.Minifiable;
        }

        // MinifiedTree derives from MinifiedThing, so one test covers both -
        // and any modded crate class that does the same.
        private static bool IsCrate(ThingDef def)
        {
            return def.thingClass != null && typeof(MinifiedThing).IsAssignableFrom(def.thingClass);
        }

        // The veto hook. Verse.WindowStack.TryRemove calls this and keeps the
        // window open when it returns false - confirmed 2026-09-07 by
        // resolving the call tokens in TryRemove's IL. It covers the X, the
        // Close button and Escape alike, which is why the prompt is here
        // rather than on each of them.
        public override bool OnCloseRequest()
        {
            if (closingConfirmed || !IsDirty)
            {
                return base.OnCloseRequest();
            }

            LeaveDraft(() =>
            {
                closingConfirmed = true;
                Close();
            });

            return false;
        }

        // PreClose used to write the settings unconditionally, which is how
        // an accidental edit reached the file with no confirmation at all.
        // Writing now happens only on Overwrite or Save as new.
        public override void PreClose()
        {
            base.PreClose();
        }
    }
}
