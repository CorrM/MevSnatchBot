using MevSnatchBot.Dexes;
using MevSnatchBot.Token;

namespace MevSnatchBot.MEV.Arbitrage;

public sealed class PoolPathFinder
{
    private struct DfsParams
    {
        public CryptoToken CurrentToken { get; set; }
        public CryptoToken OutputToken { get; init; }
        public HashSet<DexTokenPoolBase> VisitedPairs { get; init; }
        public List<DexTokenPathItem> Route { get; init; }
        public int HopCount { get; set; }
        public int MaxMultiHop { get; init; }
    }

    private readonly List<DexTokenPoolBase> _tokenPools;

    public PoolPathFinder(List<DexTokenPoolBase> tokenPools)
    {
        _tokenPools = tokenPools;
    }

    public List<DexTokenPathItem[]> GenerateRoute(CryptoToken inputToken, CryptoToken outputToken, int maxMultiHop)
    {
        var arbitragePaths = new List<DexTokenPathItem[]>();
        var visitedPairs = new HashSet<DexTokenPoolBase>();
        var initialRoute = new List<DexTokenPathItem>();

        var dfsParams = new DfsParams()
        {
            CurrentToken = inputToken,
            OutputToken = outputToken,
            VisitedPairs = visitedPairs,
            Route = initialRoute,
            HopCount = 0,
            MaxMultiHop = maxMultiHop
        };

        Dfs(ref dfsParams, arbitragePaths);
        return arbitragePaths;
    }

    private void Dfs(ref DfsParams dfsParams, List<DexTokenPathItem[]> arbitragePaths)
    {
        if (dfsParams.HopCount > dfsParams.MaxMultiHop)
        {
            return;
        }

        /*
             CurrentToken are current token we have
             NextToken are output
        */
        foreach (DexTokenPoolBase nextPool in _tokenPools)
        {
            if ((dfsParams.CurrentToken != nextPool.Token0 && dfsParams.CurrentToken != nextPool.Token1) || dfsParams.VisitedPairs.Contains(nextPool))
            {
                continue;
            }

            CryptoToken nextToken = dfsParams.CurrentToken == nextPool.Token0 ? nextPool.Token1 : nextPool.Token0;

            dfsParams.Route.Add(new DexTokenPathItem()
                {
                    Pool = nextPool,
                    ZeroAreInput = nextPool.Token0 == dfsParams.CurrentToken
                }
            );
            dfsParams.VisitedPairs.Add(nextPool);

            if (nextToken == dfsParams.OutputToken && dfsParams.Route.Count > 1)
            {
                // Add the current route to ArbitragePaths
                arbitragePaths.Add(dfsParams.Route.ToArray());
            }
            else
            {
                CryptoToken curToken = dfsParams.CurrentToken;

                dfsParams.CurrentToken = nextToken;
                ++dfsParams.HopCount;

                Dfs(ref dfsParams, arbitragePaths);

                dfsParams.CurrentToken = curToken;
                --dfsParams.HopCount;
            }

            // Backtrack
            dfsParams.Route.RemoveAt(dfsParams.Route.Count - 1);
            dfsParams.VisitedPairs.Remove(nextPool);
        }
    }
}
