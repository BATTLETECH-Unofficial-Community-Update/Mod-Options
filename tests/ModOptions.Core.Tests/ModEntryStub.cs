using System.Collections.Generic;

namespace ModOptions
{
    /// <summary>Stands in for the game-side ModEntry so LiveReloadApplier and ModOptionsRegistry compile without Unity.</summary>
    internal static class ModEntry
    {
        internal static readonly List<string> Messages = new List<string>();

        internal static void Log(string message)
        {
            Messages.Add(message);
        }
    }
}
