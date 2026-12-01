namespace DynamicMaps.Utils
{
    /// <summary>
    /// Single switch for the port diagnostics (UI state dumps, render dumps, watcher state dump).
    /// They were added to find why the map screen loaded but showed nothing, and they cost a full
    /// hierarchy walk plus a screenshot every time the map is opened - so they stay off by default.
    /// Set <see cref="Enabled"/> to true to debug a build that loads but renders nothing.
    /// </summary>
    internal static class Diagnostics
    {
        // checked lazily against a file next to the dll, so a build that renders nothing can be
        // diagnosed without recompiling: drop "diag.on" into the plugin folder and reopen the map
        internal static bool Enabled =>
            System.IO.File.Exists(System.IO.Path.Combine(Plugin.Path, "diag.on"));
    }
}
