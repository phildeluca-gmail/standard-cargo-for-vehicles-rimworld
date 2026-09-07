using System;
using UnityEngine;
using Verse;

namespace StandardCargoForVehicles.UI
{
    // The prompt raised when leaving a dirty draft - architecture 7.
    //
    // Written rather than reusing Dialog_MessageBox because the ask names
    // three outcomes, not two: "offer to overwrite or create a new template
    // based on the changes when I leave the template view", plus the discard
    // that any editor needs. Cancel is the fourth and is what the X and
    // Escape do.
    public class Dialog_ConfirmTemplateChanges : Window
    {
        private readonly string templateName;
        private readonly bool canOverwrite;
        private readonly Action onOverwrite;
        private readonly Action onSaveAsNew;
        private readonly Action onDiscard;

        private const float ButtonHeight = 32f;

        public override Vector2 InitialSize => new Vector2(460f, 220f);

        public Dialog_ConfirmTemplateChanges(string templateName, bool canOverwrite,
            Action onOverwrite, Action onSaveAsNew, Action onDiscard)
        {
            this.templateName = templateName;
            this.canOverwrite = canOverwrite;
            this.onOverwrite = onOverwrite;
            this.onSaveAsNew = onSaveAsNew;
            this.onDiscard = onDiscard;

            forcePause = true;
            absorbInputAroundWindow = true;
            closeOnClickedOutside = false;
            doCloseX = true;
        }

        public override void DoWindowContents(Rect inRect)
        {
            Text.Font = GameFont.Medium;
            Widgets.Label(new Rect(inRect.x, inRect.y, inRect.width, 30f), "Unsaved changes");
            Text.Font = GameFont.Small;

            Widgets.Label(new Rect(inRect.x, inRect.y + 34f, inRect.width, 44f),
                canOverwrite
                    ? "\"" + templateName + "\" has been changed. Templates are shared by every save."
                    : "\"" + templateName + "\" has not been saved yet.");

            float y = inRect.yMax - ButtonHeight * 3f - 12f;
            float w = inRect.width;

            // Overwrite is offered first and is the destructive one, so it is
            // the only button that is ever disabled: a draft with no origin
            // has nothing to overwrite.
            if (Widgets.ButtonText(new Rect(inRect.x, y, w, ButtonHeight),
                    "Overwrite \"" + templateName + "\"", active: canOverwrite))
            {
                Resolve(onOverwrite);
            }

            y += ButtonHeight + 6f;

            if (Widgets.ButtonText(new Rect(inRect.x, y, w, ButtonHeight), "Save as a new template"))
            {
                Resolve(onSaveAsNew);
            }

            y += ButtonHeight + 6f;

            if (Widgets.ButtonText(new Rect(inRect.x, y, w / 2f - 4f, ButtonHeight), "Discard changes"))
            {
                Resolve(onDiscard);
            }

            if (Widgets.ButtonText(new Rect(inRect.x + w / 2f + 4f, y, w / 2f - 4f, ButtonHeight), "Cancel"))
            {
                Close();
            }
        }

        private void Resolve(Action action)
        {
            Close();
            action?.Invoke();
        }
    }
}
