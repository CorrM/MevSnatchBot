using MevSnatchBot.Dexes;
using MevSnatchBot.Provider;
using MevSnatchBot.Token;
using Microsoft.Extensions.Logging;

namespace MevSnatchBot.MEV.Arbitrage.Strategies;

public sealed class TriangularStrategy : MultiPathStrategyBase
{
    public TriangularStrategy(
        ILogger<MultiPathStrategyBase> logger,
        NodeProviderManager provider,
        TokensManager tokensManager,
        SolidityBridge bridge,
        IDexProtocol[] dexes,
        CryptoToken[] startTokens,
        decimal minProfitPercent)
        : base(logger, provider, tokensManager, bridge, dexes, startTokens, 2, minProfitPercent) // Should be 2
    {
    }
}
