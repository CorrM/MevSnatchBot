using ArbitrageSniper.Contracts.BalancerFlashLoanRecipient.ContractDefinition;
using ArbitrageSniper.Dexes;
using ArbitrageSniper.Token;

namespace ArbitrageSniper.MEV.Arbitrage;

public sealed class ArbitrageSwapData
{
    public required IDexProtocol Dex { get; init; }
    public required DexTokenPoolBase[] Route { get; init; } // TODO: remove
    public required CryptoToken[] Path { get; init; } // TODO: remove
    public required OneSwapInfo Swap { get; init; }
}
