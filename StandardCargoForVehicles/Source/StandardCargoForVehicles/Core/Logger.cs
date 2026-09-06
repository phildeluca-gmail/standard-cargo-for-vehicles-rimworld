using Verse;

namespace StandardCargoForVehicles.Core
{
    // Same shape as DoNotBeLazy's logger and for the same reason: a mod that
    // logs on every menu build will bury RimWorld's message cap, and this
    // project has lost three sessions' evidence to exactly that. Message() is
    // gated on a setting; Warning() and Error() are not, because a failure to
    // reach Vehicle Framework must be visible whether or not the player has
    // ticked a box.
    //
    // **Changed 2026-09-06: Message() no longer touches Verse.Log at all.**
    // It writes to this mod's own file instead - see Core/LogFile for why the
    // 1000-message cap made that necessary. The verbose gate stays: a trace
    // nobody asked for is still waste, it just no longer silences the game
    // when somebody does ask for it.
    public static class Logger
    {
        private const string Prefix = "[StandardCargoForVehicles] ";

        public static void Message(string text)
        {
            if (StandardCargoForVehiclesMod.Settings == null
                || !StandardCargoForVehiclesMod.Settings.verboseLogging)
            {
                return;
            }

            if (LogFile.Available)
            {
                LogFile.Write("MSG ", text);
                return;
            }

            // The file could not be opened. Better to spend the cap than to
            // hand back an empty verbose session.
            Log.Message(Prefix + text);
        }

        // Warnings and errors go BOTH places: the file, so the mod's own log
        // is complete on its own and can be read without Player.log beside
        // it, and Verse.Log, because a broken mod has to be visible in-game.
        // There are few enough of these that the cap is not at risk.
        public static void Warning(string text)
        {
            LogFile.Write("WARN", text);
            Log.Warning(Prefix + text);
        }

        public static void Error(string text)
        {
            LogFile.Write("ERR ", text);
            Log.Error(Prefix + text);
        }
    }
}
