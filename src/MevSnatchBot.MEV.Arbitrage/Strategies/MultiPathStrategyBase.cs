using System.Diagnostics;
using System.Numerics;
using Dasync.Collections;
using MevSnatchBot.Dexes;
using MevSnatchBot.Provider;
using MevSnatchBot.Token;
using Microsoft.Extensions.Logging;

namespace MevSnatchBot.MEV.Arbitrage.Strategies
{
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
            CryptoToken[] startTokens,
            int hopsCount,
            decimal minProfitPercent)
            : base(logger, provider, tokensManager, bridge)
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

        private async ValueTask<(decimal, List<ArbitrageSwapData>)?> TradeCreatorAsync(
            CryptoToken[] path,
            DexTokenPoolBase[] route,
            CryptoToken outputToken)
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

            var swaps = new List<ArbitrageSwapData>(route.Length);
            if (Array.TrueForAll(route, p => p.Dex == route[0].Dex))
            {
                // TODO: Maybe remove `GetAmountOutByCustomReserves` in the future
                BigInteger curOutputAmount = route[0].Dex.GetAmountOutByCustomReserves(optimalAmountIn, ea.Value, eb.Value);
                if (curOutputAmount <= 0)
                {
                    return null;
                }

                var swapPath = new DexTokenPathItem[route.Length];
                for (int i = 0; i < route.Length; i++)
                {
                    DexTokenPoolBase routePool = route[i];

                    bool zeroAreInput = path[i] == routePool.Token0;
                    swapPath[i] = new DexTokenPathItem()
                    {
                        Pool = routePool,
                        ZeroAreInput = zeroAreInput
                    };
                }

                var swapInfo = new ArbitrageSwapData()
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
                for (int i = 0; i < route.Length; i++)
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

                    var swapInfo = new ArbitrageSwapData()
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
                Tokens.NativeToken.Symbol,
                gas,
                Math.Round(networkCostInNativeToken, 4)
            );

            // Execute the trade as soon as possible
#pragma warning disable CS4014
            DoSwapsAsync(swaps); // Fire and forget
#pragma warning restore CS4014

            return (profitPercent, swaps);
        }

        private async Task WorkLoop(ArbitrageFinder arbitrageFinder, CryptoToken token, CancellationToken cancellationToken)
        {
            if (cancellationToken.IsCancellationRequested)
            {
                return; //break;
            }

            try
            {
                await Task.Delay(50, cancellationToken).ConfigureAwait(false);
            }
            catch (TaskCanceledException)
            {
                return; //break;
            }

            await arbitrageFinder.FindArbitrageAsync(
                token,
                token,
                TradeCreatorAsync,
                _hopsCount
            ).ConfigureAwait(false);
        }

        public override async Task RunAsync(IDexProtocol[] dexes, CancellationToken cancellationToken)
        {
            List<DexTokenPoolBase> pools = dexes.SelectMany(d => d.Pools).ToList();
            var arbitrageFinder = new ArbitrageFinder(pools);

            var generatedPaths = new Dictionary<CryptoToken, List<DexTokenPathItem[]>>();

            while (!cancellationToken.IsCancellationRequested)
            {
                var sw = Stopwatch.StartNew();
                await _startTokens.ParallelForEachAsync(
                    token => WorkLoop(arbitrageFinder, token, cancellationToken),
                    Provider.ProvidersCount * 2,
                    cancellationToken
                ).ConfigureAwait(false);
                sw.Stop();

                _logger.LogInformation(
                    "[Strategy] Search opportunities took {Time}ms. ({TimePerOneToken}ms per token) [{ThreadId}]",
                    sw.ElapsedMilliseconds,
                    sw.ElapsedMilliseconds / _startTokens.Length,
                    Environment.CurrentManagedThreadId
                );
            }
        }
    }
}
