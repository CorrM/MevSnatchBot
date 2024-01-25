using MevSnatchBot.Dexes;
using MevSnatchBot.Token;

namespace MevSnatchBot.MEV.Arbitrage
{
    /// <summary>
    ///     Represents a delegate for creating a trade based on a given path and route.
    /// </summary>
    /// <typeparam name="T">The type of trade to be created.</typeparam>
    /// <param name="path">
    ///     The list of crypto tokens representing the path of the trade.
    ///     <para>The list is isolated and safe to be used as it is.</para>
    /// </param>
    /// <param name="route">
    ///     The list of token pools representing the route of the trade.
    ///     <para>The list is isolated and safe to be used as it is.</para>
    /// </param>
    /// <param name="tokenOut">
    ///     The output token of the trade.
    /// </param>
    /// <returns>
    ///     The created trade of type <typeparamref name="T"/> or <c>null</c> if no trade is created.
    /// </returns>
    public delegate ValueTask<T?> CreateTradeDlg<T>(CryptoToken[] path, DexTokenPoolBase[] route, CryptoToken tokenOut);

    public sealed class ArbitrageFinder
    {
        private readonly List<DexTokenPoolBase> _tokenPools;

        public ArbitrageFinder(List<DexTokenPoolBase> tokenPools)
        {
            _tokenPools = tokenPools;
        }

        public async Task<List<T>> FindArbitrageAsync<T>(CryptoToken inputToken, CryptoToken outputToken, CreateTradeDlg<T> tradeCreator, int maxMultiHop)
        {
            var arbitrageTrades = new List<T>();
            var visitedPairs = new HashSet<DexTokenPoolBase>();

            var path = new List<CryptoToken>(maxMultiHop + 2)
            {
                inputToken
            };
            var route = new List<DexTokenPoolBase>(maxMultiHop);

            await DfsAsync(inputToken, outputToken, visitedPairs, path, route, 0, maxMultiHop, arbitrageTrades, tradeCreator).ConfigureAwait(false);

            return arbitrageTrades;
        }

        private async ValueTask DfsAsync<T>(
            CryptoToken currentToken,
            CryptoToken outputToken,
            HashSet<DexTokenPoolBase> visitedPairs,
            List<CryptoToken> path,
            List<DexTokenPoolBase> route,
            int hopCount,
            int maxMultiHop,
            List<T> arbitrageTrades,
            CreateTradeDlg<T> tradeCreator)
        {
            if (hopCount > maxMultiHop)
            {
                return;
            }

            foreach (DexTokenPoolBase nextPool in _tokenPools)
            {
                if ((currentToken != nextPool.Token0 && currentToken != nextPool.Token1) || visitedPairs.Contains(nextPool))
                {
                    continue;
                }

                if (nextPool.Token0.ConvertToDecimals(nextPool.Reserve0) < 1 || nextPool.Token1.ConvertToDecimals(nextPool.Reserve1) < 1)
                {
                    continue;
                }

                CryptoToken nextToken = currentToken == nextPool.Token0 ? nextPool.Token1 : nextPool.Token0;

                path.Add(nextToken);
                route.Add(nextPool);
                visitedPairs.Add(nextPool);

                if (nextToken == outputToken && path.Count > 2)
                {
                    // Create new instances to avoid modification of the original lists by the delegate.
                    CryptoToken[] newPath = path.ToArray();
                    DexTokenPoolBase[] newRoute = route.ToArray();

                    T? createdTrade = await tradeCreator(newPath, newRoute, outputToken).ConfigureAwait(false);
                    if (createdTrade is not null)
                    {
                        arbitrageTrades.Add(createdTrade);
                    }
                }
                else
                {
                    await DfsAsync(nextToken, outputToken, visitedPairs, path, route, hopCount + 1, maxMultiHop, arbitrageTrades, tradeCreator).ConfigureAwait(false);
                }

                path.RemoveAt(path.Count - 1);
                route.RemoveAt(route.Count - 1);
                visitedPairs.Remove(nextPool);
            }
        }
    }
}
