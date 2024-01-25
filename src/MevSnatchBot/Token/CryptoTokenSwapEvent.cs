using MevSnatchBot.Dexes;

namespace MevSnatchBot.Token
{
    public enum TokenSwapDirection
    {
        ZeroInputOneOutput,
        OneInputZeroOutput,
        Multi
    }

    public sealed class CryptoTokenSwapEvent
    {
        public required string TransactionHash { get; init; }
        public required string Sender { get; init; }
        public required string To { get; init; }
        public required DexTokenPoolBase Pool { get; init; }
        public required TokenSwapDirection Direction { get; init; }
    }
}
