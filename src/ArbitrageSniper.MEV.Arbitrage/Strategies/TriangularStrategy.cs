using ArbitrageSniper.Token;
using Microsoft.Extensions.Logging;

namespace ArbitrageSniper.MEV.Arbitrage.Strategies;

public sealed class TriangularStrategy : MultiPathStrategyBase
{
    public TriangularStrategy(ILogger<MultiPathStrategyBase> logger, TokensManager tokensManager, SolidityBridge bridge, decimal minProfitPercent)
        : base(logger, tokensManager, bridge, 2, minProfitPercent)
    {
    }
}
