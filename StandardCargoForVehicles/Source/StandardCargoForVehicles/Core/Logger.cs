using Verse;

namespace StandardCargoForVehicles.Core
{
    // Same shape as DoNotBeLazy's logger and for the same reason: a mod that
    // logs on every menu build will bury RimWorld's message cap, and this
    // project has lost three sessions' evidence to exactly that. Message() is
    // gated on a setting; Warning() and Error() are not, because a failure to
    // reach Vehicle Framework must be visible whether or not the player has
    // ticked a box.
    public static class Logger
    {
        private const string Prefix = "[StandardCargoForVehicles] ";

        public static void Message(string text)
        {
            if (StandardCargoForVehiclesMod.Settings != null
                && StandardCargoForVehiclesMod.Settings.verboseLogging)
            {
                Log.Message(Prefix + text);
            }
        }

        public static void Warning(string text)
        {
            Log.Warning(Prefix + text);
        }

        public static void Error(string text)
        {
            Log.Error(Prefix + text);
        }
    }
}
