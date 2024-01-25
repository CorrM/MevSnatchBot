namespace MevSnatchBot.Dexes
{
    public sealed class DexProtocolFee
    {
        public required decimal Percentage { get; init; }
        public required int Bips { get; init; }
        public required int Numerator { get; init; }
        public required int Denominator { get; init; }
    }
}
