using MevSnatchBot.Contracts.BalancerFlashLoanRecipient.ContractDefinition;
using MevSnatchBot.Dexes;

namespace MevSnatchBot.MEV.Arbitrage
{
    public sealed class ArbitrageSwapData
    {
        public required IDexProtocol Dex { get; init; }
        public required DexTokenPathItem[] Route { get; init; } // TODO: remove
        public required OneSwapInfo Swap { get; init; }
    }
}
