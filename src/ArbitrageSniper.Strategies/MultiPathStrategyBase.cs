using System.Diagnostics;
using System.Numerics;
using ArbitrageSniper.Arbitrage;
using ArbitrageSniper.Dexes;
using ArbitrageSniper.Token;
using Microsoft.Extensions.Logging;

namespace ArbitrageSniper.Strategies;

// https://github.com/ccyanxyz/uniswap-arbitrage-analysis/tree/master

public abstract class MultiPathStrategyBase : StrategyBase
{
    private readonly ILogger<MultiPathStrategyBase> _logger;
    private readonly int _hopsCount;
    private readonly decimal _minProfitPercent;

    /// <summary>
    /// 
    /// </summary>
    /// <param name="logger"></param>
    /// <param name="tokensManager"></param>
    /// <param name="bridge"></param>
    /// <param name="hopsCount"></param>
    /// <param name="minProfitPercent"></param>
    /// <remarks>
    ///     If <paramref name="hopsCount"/> is 1:
    ///         The algorithm explores paths up to 1 hop away.
    ///         It adds trades when reaching the outputToken within this hop limit.
    ///         You may get trades with 2 items in the route because it's exploring paths within the 1-hop limit.
    ///    If <paramref name="hopsCount"/> is 2:
    ///         The algorithm explores paths up to 2 hops away.
    ///         It adds trades when reaching the outputToken within this hop limit.
    ///         You may get trades with 3 items in the route because it's exploring paths within the 2-hop limit.
    /// </remarks>
    protected MultiPathStrategyBase(
        ILogger<MultiPathStrategyBase> logger,
        TokensManager tokensManager,
        SolidityBridge bridge,
        int hopsCount,
        decimal minProfitPercent)
        : base(logger, tokensManager, bridge)
    {
        if (minProfitPercent < 0.01m)
        {
            throw new ArgumentException("minProfitPercent must be greater than 0.01m.", nameof(minProfitPercent));
        }

        _logger = logger;
        _hopsCount = hopsCount;
        _minProfitPercent = minProfitPercent;
    }

    private static BigInteger GetOptimalInputAmount(DexTokenPoolBase pool, BigInteger ea, BigInteger eb)
    {
        if (ea > eb)
        {
            throw new ArgumentException("ea must be less than eb.", nameof(ea));
        }

        (int numerator, int denominator) = pool.Dex.GetSwapFeeNumeratorAndDenominator(pool);
        return (BigInteger)((BigRational.Sqrt(ea * eb * numerator * denominator) - ea * denominator) / numerator);
    }

    private static BigInteger AdjustReserve(CryptoToken token, BigInteger reserve)
    {
        // return token.ConvertToDecimals(reserve);
        return reserve;
    }

    private static (BigInteger? Ea, BigInteger? Eb) GetEaEb(CryptoToken tokenIn, List<DexTokenPoolBase> pools)
    {
        // https://github.com/ccyanxyz/uniswap-arbitrage-analysis/tree/master#12-optimal-input-amount
        BigInteger? ea = null;
        BigInteger? eb = null;
        int idx = 0;

        CryptoToken tokenOut = tokenIn;
        foreach (DexTokenPoolBase pool in pools)
        {
            (int numerator, int denominator) = pool.Dex.GetSwapFeeNumeratorAndDenominator(pool);

            // Skip first pool in the route
            if (idx == 0)
            {
                tokenOut = pool.Token0 == tokenIn ? pool.Token1 : pool.Token0;
            }
            else if (idx == 1)
            {
                BigInteger ra = AdjustReserve(pools[0].Token0, pools[0].Reserve0);
                BigInteger rb = AdjustReserve(pools[0].Token1, pools[0].Reserve1);

                if (tokenIn == pools[0].Token1)
                {
                    (ra, rb) = (rb, ra);
                }

                BigInteger rb1 = AdjustReserve(pool.Token0, pool.Reserve0);
                BigInteger rc = AdjustReserve(pool.Token1, pool.Reserve1);

                if (tokenOut == pool.Token1)
                {
                    (rb1, rc) = (rc, rb1);
                    tokenOut = pool.Token0;
                }
                else
                {
                    tokenOut = pool.Token1;
                }

                ea = denominator * ra * rb1 / (denominator * rb1 + numerator * rb);
                eb = numerator * rb * rc / (denominator * rb1 + numerator * rb);
            }
            else if (idx > 1)
            {
                BigInteger ra = ea!.Value;
                BigInteger rb = eb!.Value;
                BigInteger rb1 = AdjustReserve(pool.Token0, pool.Reserve0);
                BigInteger rc = AdjustReserve(pool.Token1, pool.Reserve1);

                if (tokenOut == pool.Token1)
                {
                    (rb1, rc) = (rc, rb1);
                    tokenOut = pool.Token0;
                }
                else
                {
                    tokenOut = pool.Token1;
                }

                ea = denominator * ra * rb1 / (denominator * rb1 + numerator * rb);
                eb = numerator * rb * rc / (denominator * rb1 + numerator * rb);
            }

            idx++;
        }

        return (ea, eb);
    }

    private async ValueTask<ArbitrageOpportunityData?> TradeCreator(List<CryptoToken> path, List<DexTokenPoolBase> route, CryptoToken outputToken)
    {
        (BigInteger? ea, BigInteger? eb) = GetEaEb(outputToken, route);
        if (ea is null || eb is null || ea >= eb)
        {
            return null;
        }

        BigInteger optimalAmountIn = GetOptimalInputAmount(route[0], ea.Value, eb.Value);
        if (optimalAmountIn <= 0)
        {
            return null;
        }

        var swaps = new List<ArbitrageSwap>(route.Count);
        if (route.TrueForAll(p => p.Dex == route[0].Dex))
        {
            // TODO: Maybe remove `GetAmountOutByCustomReserves` in the future
            BigInteger curOutputAmount = route[0].Dex.GetAmountOutByCustomReserves(optimalAmountIn, ea.Value, eb.Value);
            if (curOutputAmount <= 0)
            {
                return null;
            }

            var swapPath = new DexTokenPathItem[route.Count];
            for (int i = 0; i < route.Count; i++)
            {
                DexTokenPoolBase routePool = route[i];

                bool zeroAreInput = path[i] == routePool.Token0;
                swapPath[i] = new DexTokenPathItem()
                {
                    Pool = routePool,
                    ZeroAreInput = zeroAreInput
                };
            }

            var swapInfo = new ArbitrageSwap()
            {
                Dex = route[0].Dex,
                Path = path,
                Route = route,
                Swap = route[0].Dex.MakeSwapInfo(swapPath, optimalAmountIn, curOutputAmount)
            };
            swaps.Add(swapInfo);
        }
        else
        {
            BigInteger curInputAmount = optimalAmountIn;
            for (int i = 0; i < route.Count; i++)
            {
                DexTokenPoolBase routePool = route[i];

                BigInteger curOutputAmount = await routePool.Dex.GetAmountsOutAsync(curInputAmount, path[i], path[i + 1]).ConfigureAwait(false);
                if (curOutputAmount <= 0)
                {
                    return null;
                }

                bool zeroAreInput = path[i] == routePool.Token0;
                var swapPath = new DexTokenPathItem[]
                {
                    new()
                    {
                        Pool = routePool,
                        ZeroAreInput = zeroAreInput
                    }
                };

                var swapInfo = new ArbitrageSwap()
                {
                    Dex = routePool.Dex,
                    Path = [path[i], path[i + 1]],
                    Route = [routePool],
                    Swap = routePool.Dex.MakeSwapInfo(swapPath, curInputAmount, curOutputAmount)
                };
                swaps.Add(swapInfo);

                curInputAmount = curOutputAmount;
            }
        }

        // TODO: Try move this logic before create `swaps` will save memory and boot performance
        BigInteger finalOutputAmount = swaps[^1].Swap.AmountOutMin;
        BigInteger profitAmount = finalOutputAmount - optimalAmountIn;
        if (profitAmount <= 0)
        {
            return null;
        }

        BigInteger gas = Math.Max(route.Count * 100_000, 380_000); // Should be 180_000 but maybe its too much and let it try execute it
        BigInteger gasPrice = route[0].Dex.Provider.GasPrice;
        (decimal profitInNativeToken, decimal networkCostInNativeToken) =
            await GetProfitAndNetworkCostInNaiveTokenAsync(route[0].Dex, gas, gasPrice, profitAmount, outputToken).ConfigureAwait(false);
        if (networkCostInNativeToken >= profitInNativeToken)
        {
            return null;
        }

        decimal optimalCountIn = outputToken.ConvertToDecimals(optimalAmountIn);
        decimal profitCount = outputToken.ConvertToDecimals(profitAmount);
        decimal profitPercent = (profitCount / optimalCountIn) * 100m;
        if (_minProfitPercent > profitPercent)
        {
            return null;
        }

        decimal netProfitInNativeToken = profitInNativeToken - networkCostInNativeToken;
        _logger.LogInformation(
            "{DexName} Potential gross profit ({Percent}%): {GrossProfit} {OutputToken} ({ProfitInNativeToken} {nativeToken} net profit) GAS({Gas}) COST({Cost})",
            route[0].Dex.Name,
            Math.Round(profitPercent, 3),
            Math.Round(profitCount, 7),
            outputToken.Symbol,
            Math.Round(netProfitInNativeToken, 4),
            GetNativeToken().Symbol,
            gas,
            Math.Round(networkCostInNativeToken, 4)
        );

        return new ArbitrageOpportunityData()
        {
            Strategy = this,
            ProfitPercent = profitPercent,
            Swaps = swaps
        };
    }

    public override async Task<List<ArbitrageOpportunityData>?> CheckAsync(IReadOnlyList<IDexProtocol> dexes, ArbitragePossibleOpportunity opportunity)
    {
        List<DexTokenPoolBase> pools = dexes.SelectMany(d => d.TokenPools).ToList();
        var arbitrageFinder = new ArbitrageFinder(pools);
        var ret = new List<ArbitrageOpportunityData>();

        var sw = Stopwatch.StartNew();

        List<ArbitrageOpportunityData> trades = await arbitrageFinder.FindArbitrageAsync(
            opportunity.TokenA,
            opportunity.TokenA,
            TradeCreator,
            _hopsCount
        ).ConfigureAwait(false);
        sw.Stop();

        ret.AddRange(trades);
        _logger.LogInformation(
            "[Strategy] Found {Count} opportunities for {Token0Symbol} in {Time}ms",
            ret.Count,
            opportunity.TokenA.Symbol,
            sw.ElapsedMilliseconds
        );

        if (ret.Count == 0)
        {
            return null;
        }

        ret.Sort((x, y) => y.ProfitPercent.CompareTo(x.ProfitPercent));
        return ret;
    }
}
