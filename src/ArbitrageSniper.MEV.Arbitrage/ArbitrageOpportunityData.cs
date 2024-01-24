using ArbitrageSniper.Contracts.BalancerFlashLoanRecipient.ContractDefinition;
using ArbitrageSniper.Dexes;
using ArbitrageSniper.Token;

namespace ArbitrageSniper.MEV.Arbitrage;

public sealed class ArbitrageSwapData
{
    public required IDexProtocol Dex { get; init; }
    public required List<DexTokenPoolBase> Route { get; init; } // TODO: remove
    public required List<CryptoToken> Path { get; init; } // TODO: remove
    public required OneSwapInfo Swap { get; init; }
}
