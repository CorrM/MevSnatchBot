using ArbitrageSniper.Contracts.BalancerFlashLoanRecipient.ContractDefinition;
using ArbitrageSniper.Dexes;
using ArbitrageSniper.MEV.Arbitrage.Strategies;
using ArbitrageSniper.Token;

namespace ArbitrageSniper.MEV.Arbitrage;

public sealed class ArbitrageSwap
{
    public required IDexProtocol Dex { get; init; }
    public required List<DexTokenPoolBase> Route { get; init; }
    public required List<CryptoToken> Path { get; init; }
    public required OneSwapInfo Swap { get; init; }
}

public sealed class ArbitrageOpportunityData
{
    public required IStrategy Strategy { get; init; }
    public required decimal ProfitPercent { get; init; }
    public required List<ArbitrageSwap> Swaps { get; init; }
}
