using ArbitrageSniper.Arbitrage;
using ArbitrageSniper.Dexes;

namespace ArbitrageSniper.MEV.Arbitrage.Strategies;

public interface IStrategy
{
    Task<List<ArbitrageOpportunityData>?> CheckAsync(IReadOnlyList<IDexProtocol> dexes, ArbitragePossibleOpportunity opportunity);

    Task<(string Transaction, decimal NetProfitInNativeToken)?> ExecuteAsync(ArbitrageOpportunityData data);
}
