using System.Diagnostics;
using System.Numerics;
using Dasync.Collections;
using MevSnatchBot.Dexes;
using MevSnatchBot.Provider;
using MevSnatchBot.Token;
using Microsoft.Extensions.Logging;

namespace MevSnatchBot.MEV.Arbitrage.Strategies;
// https://github.com/ccyanxyz/uniswap-arbitrage-analysis/tree/master

public abstract class MultiPathStrategyBase : StrategyBase
{
    private readonly ILogger<MultiPathStrategyBase> _logger;
    private readonly CryptoToken[] _startTokens;
    private readonly int _hopsCount;
    private readonly decimal _minProfitPercent;

    /// <summary>
    /// 
    /// </summary>
    /// <param name="logger"></param>
    /// <param name="provider"></param>
    /// <param name="tokensManager"></param>
    /// <param name="bridge"></param>
    /// <param name="dexes"></param>
    /// <param name="startTokens"></param>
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
        NodeProviderManager provider,
        TokensManager tokensManager,
        SolidityBridge bridge,
        IDexProtocol[] dexes,
        CryptoToken[] startTokens,
        int hopsCount,
        decimal minProfitPercent)
        : base(logger, provider, tokensManager, bridge, dexes)
    {
        if (minProfitPercent < 0.01m)
        {
            throw new ArgumentException("minProfitPercent must be greater than 0.01m.", nameof(minProfitPercent));
        }

        _logger = logger;
        _startTokens = startTokens;
        _hopsCount = hopsCount;
        _minProfitPercent = minProfitPercent;
    }

    private static BigInteger GetOptimalInputAmount(DexTokenPoolBase pool, BigInteger ea, BigInteger eb)
    {
        if (ea > eb)
        {
            throw new ArgumentException("ea must be less than eb.", nameof(ea));
        }

        DexProtocolFee fee = pool.Dex.GetSwapFee(pool);
        return (BigInteger)((BigRational.Sqrt(ea * eb * fee.Numerator * fee.Denominator) - ea * fee.Denominator) / fee.Numerator);
    }

    private static (BigInteger? Ea, BigInteger? Eb) GetEaEb(CryptoToken tokenIn, DexTokenPoolBase[] pools)
    {
        // https://github.com/ccyanxyz/uniswap-arbitrage-analysis/tree/master#12-optimal-input-amount
        BigInteger? ea = null;
        BigInteger? eb = null;
        int idx = 0;

        CryptoToken tokenOut = tokenIn;
        foreach (DexTokenPoolBase pool in pools)
        {
            DexProtocolFee fee = pool.Dex.GetSwapFee(pool);

            // Skip first pool in the route
            if (idx == 0)
            {
                tokenOut = pool.Token0 == tokenIn ? pool.Token1 : pool.Token0;
            }
            else if (idx == 1)
            {
                BigInteger ra = pools[0].Reserve0;
                BigInteger rb = pools[0].Reserve1;

                if (tokenIn == pools[0].Token1)
                {
                    (ra, rb) = (rb, ra);
                }

                BigInteger rb1 = pool.Reserve0;
                BigInteger rc = pool.Reserve1;

                if (tokenOut == pool.Token1)
                {
                    (rb1, rc) = (rc, rb1);
                    tokenOut = pool.Token0;
                }
                else
                {
                    tokenOut = pool.Token1;
                }

                ea = fee.Denominator * ra * rb1 / (fee.Denominator * rb1 + fee.Numerator * rb);
                eb = fee.Numerator * rb * rc / (fee.Denominator * rb1 + fee.Numerator * rb);
            }
            else if (idx > 1)
            {
                BigInteger ra = ea!.Value;
                BigInteger rb = eb!.Value;
                BigInteger rb1 = pool.Reserve0;
                BigInteger rc = pool.Reserve1;

                if (tokenOut == pool.Token1)
                {
                    (rb1, rc) = (rc, rb1);
                    tokenOut = pool.Token0;
                }
                else
                {
                    tokenOut = pool.Token1;
                }

                ea = fee.Denominator * ra * rb1 / (fee.Denominator * rb1 + fee.Numerator * rb);
                eb = fee.Numerator * rb * rc / (fee.Denominator * rb1 + fee.Numerator * rb);
            }

            idx++;
        }

        return (ea, eb);
    }

    private async ValueTask<(List<ArbitrageSwapData> Swaps, decimal ProfitPercent)?> TradeCreatorAsync(
        DexTokenPathItem[] route,
        CryptoToken outputToken)
    {
        DexTokenPoolBase[] pools = route.Select(p => p.Pool).ToArray();
        (BigInteger? ea, BigInteger? eb) = GetEaEb(outputToken, pools);
        if (ea is null || eb is null || ea >= eb)
        {
            return null;
        }

        BigInteger optimalAmountIn = GetOptimalInputAmount(pools[0], ea.Value, eb.Value);
        if (optimalAmountIn <= 0)
        {
            return null;
        }

        var swaps = new List<ArbitrageSwapData>(route.Length);
        if (Array.TrueForAll(route, p => p.Pool.Dex == route[0].Pool.Dex))
        {
            // TODO: Maybe remove `GetAmountOutByCustomReserves` in the future
            BigInteger curOutputAmount = route[0].Pool.Dex.GetAmountOutByCustomReserves(optimalAmountIn, ea.Value, eb.Value);
            if (curOutputAmount <= 0)
            {
                return null;
            }

            var swapInfo = new ArbitrageSwapData()
            {
                Dex = route[0].Pool.Dex,
                Route = route,
                Swap = route[0].Pool.Dex.MakeSwapInfo(route, optimalAmountIn, curOutputAmount)
            };
            swaps.Add(swapInfo);
        }
        else
        {
            BigInteger curInputAmount = optimalAmountIn;
            foreach (DexTokenPathItem r in route)
            {
                CryptoToken curInput;
                CryptoToken curOutput;
                if (r.ZeroAreInput)
                {
                    curInput = r.Pool.Token0;
                    curOutput = r.Pool.Token1;
                }
                else
                {
                    curInput = r.Pool.Token1;
                    curOutput = r.Pool.Token0;
                }

                BigInteger curOutputAmount = await r.Pool.Dex.GetAmountsOutAsync(curInputAmount, curInput, curOutput).ConfigureAwait(false);
                if (curOutputAmount <= 0)
                {
                    return null;
                }

                DexTokenPathItem[] curSwapRoute = [r];
                var swapInfo = new ArbitrageSwapData()
                {
                    Dex = r.Pool.Dex,
                    Route = curSwapRoute,
                    Swap = r.Pool.Dex.MakeSwapInfo(curSwapRoute, curInputAmount, curOutputAmount)
                };
                swaps.Add(swapInfo);

                curInputAmount = curOutputAmount;
            }
        }

        // TODO: Try move this logic before create `swaps` will save memory and boost performance
        BigInteger finalOutputAmount = swaps[^1].Swap.AmountOutMin;
        BigInteger profitAmount = finalOutputAmount - optimalAmountIn;
        if (profitAmount <= 0)
        {
            return null;
        }

        //BigInteger gas = Math.Max(route.Length * 100_000, 380_000); // Should be 180_000 but maybe its too much and let it try simulate it
        BigInteger gas = 280_000;
        BigInteger gasPrice = Provider.GasPrice;
        (decimal profitInNativeToken, decimal networkCostInNativeToken) =
            await GetProfitAndNetworkCostInNaiveTokenAsync(gas, gasPrice, profitAmount, outputToken).ConfigureAwait(false);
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
            route[0].Pool.Dex.Name,
            Math.Round(profitPercent, 3),
            Math.Round(profitCount, 7),
            outputToken.Symbol,
            Math.Round(netProfitInNativeToken, 4),
            Tokens.NativeToken.Symbol,
            gas,
            Math.Round(networkCostInNativeToken, 4)
        );

        return (swaps, profitPercent);
    }

    public override async Task RunAsync(CancellationToken cancellationToken)
    {
        List<DexTokenPoolBase> pools = Dexes.SelectMany(d => d.Pools).ToList();
        var arbitrageFinder = new PoolPathFinder(pools);

        // TODO: FindArbitrage should be called GeneratePaths and it called only once
        var generatedRoutes = new Dictionary<CryptoToken, List<DexTokenPathItem[]>>();
        _startTokens.AsParallel()
            .WithDegreeOfParallelism(Environment.ProcessorCount)
            .ForAll(token =>
                {
                    List<DexTokenPathItem[]> path = arbitrageFinder.GenerateRoute(token, token, _hopsCount);
                    lock (generatedRoutes)
                    {
                        generatedRoutes.Add(token, path);
                    }
                }
            );

        var trades = new List<List<ArbitrageSwapData>>(20);
        while (!cancellationToken.IsCancellationRequested)
        {
            var sw = Stopwatch.StartNew();
            foreach ((CryptoToken token, List<DexTokenPathItem[]> possiblePaths) in generatedRoutes)
            {
                await possiblePaths.ParallelForEachAsync(
                    async route =>
                    {
                        (List<ArbitrageSwapData> Swaps, decimal ProfitPercent)? pathTrades =
                            await TradeCreatorAsync(route, token).ConfigureAwait(false);

                        if (pathTrades is null)
                        {
                            return;
                        }

                        lock (trades)
                        {
                            trades.Add(pathTrades.Value.Swaps);
                        }
                    },
                    Environment.ProcessorCount,
                    cancellationToken
                ).ConfigureAwait(false);
            }

            sw.Stop();

            if (trades.Count > 0)
            {
                List<ArbitrageSwapData> tradeToDo = trades
                    .OrderByDescending(t => t[^1].Swap.AmountOutMin - t[0].Swap.AmountIn)
                    .First();
                // Execute the trade
                (string Transaction, decimal NetProfitInNativeToken)? result = await DoSwapsAsync(tradeToDo).ConfigureAwait(false);
                if (result.HasValue)
                {
                    Console.WriteLine(result.Value.Transaction);
                }

                trades.Clear();
            }

            _logger.LogInformation(
                "[Strategy] Search opportunities took {Time}ms. ({TimePerOneToken}ms per token) [{ThreadId}]",
                sw.ElapsedMilliseconds,
                sw.ElapsedMilliseconds / _startTokens.Length,
                Environment.CurrentManagedThreadId
            );
        }
    }
}
