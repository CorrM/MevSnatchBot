using ArbitrageSniper.Dexes;
using ArbitrageSniper.Token;

namespace ArbitrageSniper.Arbitrage;

public sealed class ArbitragePossibleOpportunity
{
    public required IDexProtocol Dex { get; init; }
    public required CryptoToken TokenA { get; init; }
    public required CryptoToken TokenB { get; init; }
}
