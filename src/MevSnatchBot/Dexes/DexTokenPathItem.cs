namespace MevSnatchBot.Dexes
{
    /// <summary>
    /// Represents swap path
    /// </summary>
    public sealed class DexTokenPathItem
    {
        public required DexTokenPoolBase Pool { get; init; }
        public required bool ZeroAreInput { get; init; }
    }
}
