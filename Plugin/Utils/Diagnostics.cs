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
        // not const: a const false would make every gated block unreachable at compile time
        internal static readonly bool Enabled = false;
    }
}
