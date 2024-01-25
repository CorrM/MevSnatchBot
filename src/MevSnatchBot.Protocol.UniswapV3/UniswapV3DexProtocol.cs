using System.Collections.Concurrent;
using System.Globalization;
using System.Numerics;
using Dasync.Collections;
using MevSnatchBot.Contracts.BalancerFlashLoanRecipient.ContractDefinition;
using MevSnatchBot.Dexes;
using MevSnatchBot.Provider;
using MevSnatchBot.Token;
using Microsoft.Extensions.Logging;
using Nethereum.Contracts.ContractHandlers;
using Nethereum.RPC.Eth.DTOs;
using Nethereum.StandardTokenEIP20;
using Nethereum.Util;
using Newtonsoft.Json.Linq;

namespace MevSnatchBot.Protocol.UniswapV3
{
    internal enum UniswapV3PoolFeeAmount : uint
    {
        Lowest = 100, // TICK_SPACINGS => 1
        Low = 500, // TICK_SPACINGS => 10
        Medium = 3000, // TICK_SPACINGS => 60
        High = 10000 // TICK_SPACINGS => 200
    }

    public sealed class UniswapV3DexProtocol : DexProtocolBase<UniswapV3TokenPool>
    {
        private readonly ILogger _logger;
        private readonly string _factoryContract;
        private readonly string _routerContract;
        private readonly string _quoterContract;

        public override DexProtocolType ProtocolType { get; }

        public UniswapV3DexProtocol(ILogger logger, ConfigDex configDex, NodeProviderManager provider)
            : base(configDex, provider)
        {
            _logger = logger;

            ConfigDexNetwork configDexNetwork = configDex.Networks.First(n => n.Name == provider.Network.ToString("G"));

            _factoryContract = configDexNetwork.Options["factory"];
            _routerContract = configDexNetwork.Options["router"];
            _quoterContract = configDexNetwork.Options["quoter"];

            ProtocolType = DexProtocolType.UniswapV3;
        }

        private void OnSwapEvent(Pool.SwapEventDTO ev, FilterLog log, DexTokenPoolBase pool)
        {
            // Update reserves
            _ = GetReservesAsync(pool).ContinueWith(async r =>
                {
                    (BigInteger reserve0, BigInteger reserve1) = await r.ConfigureAwait(false);
                    pool.UpdateReserve(reserve0, reserve1);
                }
            );

            TokenSwapDirection direction;
            if (BigInteger.IsPositive(ev.Amount0))
            {
                direction = TokenSwapDirection.ZeroInputOneOutput;
            }
            else if (BigInteger.IsPositive(ev.Amount1))
            {
                direction = TokenSwapDirection.OneInputZeroOutput;
            }
            else
            {
                //direction = TokenSwapDirection.Multi;
                throw new Exception("Is that okay?!");
            }

            var tokenSwapEvent = new CryptoTokenSwapEvent()
            {
                TransactionHash = log.TransactionHash,
                Sender = ev.Sender,
                To = ev.Recipient,
                Pool = pool,
                Direction = direction
            };

            OnSwap.OnNext(tokenSwapEvent);
        }

        private void OnCollectEvent(Pool.CollectEventDTO ev, FilterLog log, DexTokenPoolBase pool)
        {
            // Update reserves
            _ = GetReservesAsync(pool).ContinueWith(async r =>
                {
                    (BigInteger reserve0, BigInteger reserve1) = await r.ConfigureAwait(false);
                    pool.UpdateReserve(reserve0, reserve1);
                }
            );
        }

        private void OnMintEvent(Pool.MintEventDTO ev, FilterLog log, DexTokenPoolBase pool)
        {
            // Update reserves
            _ = GetReservesAsync(pool).ContinueWith(async r =>
                {
                    (BigInteger reserve0, BigInteger reserve1) = await r.ConfigureAwait(false);
                    pool.UpdateReserve(reserve0, reserve1);
                }
            );
        }

        private void OnBurnEvent(Pool.BurnEventDTO ev, FilterLog log, DexTokenPoolBase pool)
        {
            // Update reserves
            _ = GetReservesAsync(pool).ContinueWith(async r =>
                {
                    (BigInteger reserve0, BigInteger reserve1) = await r.ConfigureAwait(false);
                    pool.UpdateReserve(reserve0, reserve1);
                }
            );
        }

        private void OnCollectProtocolEvent(Pool.CollectProtocolEventDTO ev, FilterLog log, DexTokenPoolBase pool)
        {
            // Update reserves
            _ = GetReservesAsync(pool).ContinueWith(async r =>
                {
                    (BigInteger reserve0, BigInteger reserve1) = await r.ConfigureAwait(false);
                    pool.UpdateReserve(reserve0, reserve1);
                }
            );
        }

        private async Task<(string Address, uint Fee)?> GetTokenPairContractAsync(CryptoToken tokenA, CryptoToken tokenB)
        {
            var tasks = new List<Task>();
            var pools = new ConcurrentBag<(string PoolAddress, BigInteger Liquidity, uint Fee)>();

            foreach (uint feeHundredth in Enum.GetValuesAsUnderlyingType<UniswapV3PoolFeeAmount>())
            {
                Task task = Task.Run(async () =>
                    {
                        ContractHandler factoryContractHandler = Provider.GetNextProvider().Web3Instance.Eth.GetContractHandler(_factoryContract);

                        var func = new Factory.GetPoolFunction()
                        {
                            TokenA = tokenA.Address,
                            TokenB = tokenB.Address,
                            Fee = feeHundredth
                        };

                        string poolAddress = await factoryContractHandler.QueryAsync<Factory.GetPoolFunction, string>(func);
                        if (poolAddress == AddressUtil.ZERO_ADDRESS)
                        {
                            return;
                        }

                        ContractHandler contractHandler = Provider.GetNextProvider().Web3Instance.Eth.GetContractHandler(poolAddress);
                        BigInteger liquidity = await contractHandler.QueryAsync<Pool.LiquidityFunction, BigInteger>().ConfigureAwait(false);

                        pools.Add((poolAddress, liquidity, feeHundredth));
                    }
                );
                tasks.Add(task);
            }

            await Task.WhenAll(tasks).ConfigureAwait(false);

            if (pools.IsEmpty)
            {
                return null;
            }

            (string? address, BigInteger poolLiquidity, uint fee) = pools.MaxBy(t => t.Liquidity);
            if (poolLiquidity == 0)
            {
                return null;
            }

            return (address, fee);
        }

        private async Task<string?> GetToken0Async(string poolAddress)
        {
            var func = new Pool.Token0Function();

            ContractHandler tokenPairContractHandler = Provider.GetNextProvider().Web3Instance.Eth.GetContractHandler(poolAddress);
            return await tokenPairContractHandler.QueryAsync<Pool.Token0Function, string>(func);
        }

        private async Task<string?> GetToken1Async(string poolAddress)
        {
            var func = new Pool.Token1Function();

            ContractHandler tokenPairContractHandler = Provider.GetNextProvider().Web3Instance.Eth.GetContractHandler(poolAddress);
            return await tokenPairContractHandler.QueryAsync<Pool.Token1Function, string>(func);
        }

        private async Task<QuoterV2.QuoteExactInputSingleOutputDTO> GetAmountsOutImplAsync(BigInteger amountIn, CryptoToken tokenIn, CryptoToken tokenOut)
        {
            if (amountIn == 0)
            {
                throw new ArgumentException("AmountIn must be greater than 0", nameof(amountIn));
            }

            UniswapV3TokenPool? tokenPair = GetTokenPair(tokenIn, tokenOut);
            if (tokenPair is null)
            {
                throw new InvalidOperationException("Token pair not found");
            }

            ContractHandler quoterContractHandler = Provider.GetNextProvider().Web3Instance.Eth.GetContractHandler(_quoterContract);

            // Dont ever use 'QuoteExactOutputFunction' it gives wrong values
            var func = new QuoterV2.QuoteExactInputSingleFunction()
            {
                Params = new QuoterV2.QuoteExactInputSingleParams()
                {
                    TokenIn = tokenIn.Address,
                    TokenOut = tokenOut.Address,
                    Fee = tokenPair.FeeInHundredthsOfBip,
                    AmountIn = amountIn,
                    SqrtPriceLimitX96 = 0
                }
            };

            QuoterV2.QuoteExactInputSingleOutputDTO x = await quoterContractHandler.QueryAsync<QuoterV2.QuoteExactInputSingleFunction, QuoterV2.QuoteExactInputSingleOutputDTO>(func);
            return x;
        }

        protected override async Task<IEnumerable<DexSubscription>> SubscribeToEventAsync()
        {
            var subscriptions = new List<DexSubscription>();

            foreach (UniswapV3TokenPool tokensPairContractAddress in Pools)
            {
                await SubscribeAsync<Pool.SwapEventDTO>(subscriptions, tokensPairContractAddress, OnSwapEvent).ConfigureAwait(false);
                await SubscribeAsync<Pool.CollectEventDTO>(subscriptions, tokensPairContractAddress, OnCollectEvent).ConfigureAwait(false);
                await SubscribeAsync<Pool.MintEventDTO>(subscriptions, tokensPairContractAddress, OnMintEvent).ConfigureAwait(false);
                await SubscribeAsync<Pool.BurnEventDTO>(subscriptions, tokensPairContractAddress, OnBurnEvent).ConfigureAwait(false);
                await SubscribeAsync<Pool.CollectProtocolEventDTO>(subscriptions, tokensPairContractAddress, OnCollectProtocolEvent).ConfigureAwait(false);
            }

            return subscriptions;
        }

        protected override async Task<List<UniswapV3TokenPool>> InitTokenPools(DatabaseManager db, (string, string)[] pairs, IReadOnlyList<CryptoToken> tokens)
        {
            var tokenPains = new List<UniswapV3TokenPool>(pairs.Length);
            foreach ((string tokenAAddress, string tokenBAddress) in pairs)
            {
                CryptoToken tokenA = tokens.First(t => t.Address == tokenAAddress);
                CryptoToken tokenB = tokens.First(t => t.Address == tokenBAddress);

                UniswapV3TokenPool tokenPair;
                JObject? jObject = db.GetPool(Name, Provider.Network, tokenAAddress, tokenBAddress);
                if (jObject is not null)
                {
                    if (jObject[CacheManagerConstants.POOL_ADDRESS_KEY].Value<string>() == AddressUtil.ZERO_ADDRESS)
                    {
                        _logger.LogWarning("[{DexName,-15}] Pair [{Token0,-8}-{Token1,8}] not found",
                            Name,
                            tokenA.Symbol,
                            tokenB.Symbol
                        );

                        continue;
                    }

                    tokenPair = UniswapV3TokenPool.FromJson(this, Provider.Network, tokenA, tokenB, jObject);
                }
                else
                {
                    // TODO: Cache tokens pairs contract address
                    (string Address, uint Fee)? pairTokenContractInfo = await GetTokenPairContractAsync(tokenA, tokenB).ConfigureAwait(false);
                    if (pairTokenContractInfo is null || pairTokenContractInfo.Value.Address == AddressUtil.ZERO_ADDRESS)
                    {
                        _logger.LogWarning("[{DexName,-15}] Pair [{Token0,-8}-{Token1,8}] not found",
                            Name,
                            tokenA.Symbol,
                            tokenB.Symbol
                        );

                        db.AddNotfoundPool(this, Provider.Network, tokenA, tokenB);
                        continue;
                    }

                    Task<string?> token0Task = GetToken0Async(pairTokenContractInfo.Value.Address);
                    Task<string?> token1Task = GetToken1Async(pairTokenContractInfo.Value.Address);

                    string? token0Address = await token0Task.ConfigureAwait(false);
                    string? token1Address = await token1Task.ConfigureAwait(false);

                    if (string.IsNullOrWhiteSpace(token0Address))
                    {
                        throw new InvalidOperationException("Failed to get token0 address");
                    }

                    if (string.IsNullOrWhiteSpace(token1Address))
                    {
                        throw new InvalidOperationException("Failed to get token1 address");
                    }

                    CryptoToken? token0 = tokens.FirstOrDefault(t => t.Address == token0Address);
                    if (token0 is null)
                    {
                        throw new InvalidOperationException("Failed to find token0");
                    }

                    CryptoToken? token1 = tokens.FirstOrDefault(t => t.Address == token1Address);
                    if (token1 is null)
                    {
                        throw new InvalidOperationException("Failed to find token1");
                    }

                    tokenPair = new UniswapV3TokenPool()
                    {
                        ContractAddress = pairTokenContractInfo.Value.Address,
                        Dex = this,
                        Network = Provider.Network,
                        Token0 = token0,
                        Token1 = token1,
                        FeePercentage = (decimal)pairTokenContractInfo.Value.Fee / 10000,
                        FeeInHundredthsOfBip = pairTokenContractInfo.Value.Fee,
                    };

                    db.AddPool(this,
                        tokenPair,
                        new Dictionary<string, string>()
                        {
                            { "feePercentage", tokenPair.FeePercentage.ToString(CultureInfo.InvariantCulture) },
                            { "feeInHundredthsOfBip", tokenPair.FeeInHundredthsOfBip.ToString(CultureInfo.InvariantCulture) }
                        }
                    );
                }

                tokenPains.Add(tokenPair);
                _logger.LogInformation("[{DexName,-15}] Pair [{Token0,-8}-{Token1,8}] token address: {PairTokenContractAddress} (Fee: {Fee}%)",
                    Name,
                    tokenPair.Token0.Symbol,
                    tokenPair.Token1.Symbol,
                    tokenPair.ContractAddress,
                    tokenPair.FeePercentage
                );
            }

            return tokenPains;
        }

        protected override Task<bool> OnInitializeAsync()
        {
            return Task.FromResult(true);
        }

        public override async Task<(BigInteger Reserve0, BigInteger Reserve1)> GetReservesAsync(DexTokenPoolBase pool)
        {
            // https://ethereum.stackexchange.com/a/128878/129305
            DexTokenPoolBase? tokenPair = Pools.FirstOrDefault(t => t == pool);
            if (tokenPair is null)
            {
                throw new InvalidOperationException("Token pair not found");
            }

            // TODO: Do some search to see if there a better way to do this
            //       https://www.youtube.com/watch?v=hf0fPW3MkHM

            var token0Contract = new StandardTokenService(Provider.GetNextProvider().Web3Instance, tokenPair.Token0.Address);
            var token1Contract = new StandardTokenService(Provider.GetNextProvider().Web3Instance, tokenPair.Token1.Address);

            Task<BigInteger> token0Reserves = token0Contract.BalanceOfQueryAsync(pool.ContractAddress);
            Task<BigInteger> token1Reserves = token1Contract.BalanceOfQueryAsync(pool.ContractAddress);

            return (await token0Reserves.ConfigureAwait(false), await token1Reserves.ConfigureAwait(false));
        }

        public override async Task<BigInteger> GetAmountsInAsync(BigInteger amount, CryptoToken tokenIn, CryptoToken tokenOut)
        {
            UniswapV3TokenPool? tokenPair = GetTokenPair(tokenIn, tokenOut);
            if (tokenPair is null)
            {
                throw new InvalidOperationException("Token pair not found");
            }

            ContractHandler quoterContractHandler = Provider.GetNextProvider().Web3Instance.Eth.GetContractHandler(_quoterContract);

            var func = new QuoterV2.QuoteExactOutputSingleFunction()
            {
                Params = new QuoterV2.QuoteExactOutputSingleParams()
                {
                    TokenIn = tokenIn.Address,
                    TokenOut = tokenOut.Address,
                    Fee = tokenPair.FeeInHundredthsOfBip,
                    Amount = amount,
                    SqrtPriceLimitX96 = 0
                }
            };

            QuoterV2.QuoteExactOutputSingleOutputDTO x = await quoterContractHandler.QueryAsync<QuoterV2.QuoteExactOutputSingleFunction, QuoterV2.QuoteExactOutputSingleOutputDTO>(func);
            return x.AmountIn;
        }

        public override async Task<BigInteger> GetAmountsOutAsync(BigInteger amountIn, CryptoToken tokenIn, CryptoToken tokenOut)
        {
            return (await GetAmountsOutImplAsync(amountIn, tokenIn, tokenOut).ConfigureAwait(false)).AmountOut;
        }

        public override BigInteger GetAmountOutByCustomReserves(BigInteger amountIn, BigInteger reserveIn, BigInteger reserveOut)
        {
            throw new NotImplementedException();
        }

        public override async Task<decimal> GetPriceImpactPercentageAsync(BigInteger amount, CryptoToken tokenIn, DexTokenPoolBase pool)
        {
            UniswapV3TokenPool? tokenPair = GetTokenPair(pool.ContractAddress);
            if (tokenPair is null)
            {
                throw new InvalidOperationException("Token pair not found");
            }

            bool token0IsInput = tokenPair.Token0 == tokenIn;
            CryptoToken tokenOut = token0IsInput ? tokenPair.Token1 : tokenPair.Token0;

            ContractHandler poolHandler = Provider.GetNextProvider().Web3Instance.Eth.GetContractHandler(tokenPair.ContractAddress);

            Pool.Slot0OutputDTO slot0 = await poolHandler.QueryAsync<Pool.Slot0Function, Pool.Slot0OutputDTO>(new Pool.Slot0Function());
            BigInteger sqrtPriceX96 = slot0.SqrtPriceX96;

            QuoterV2.QuoteExactInputSingleOutputDTO quote = await GetAmountsOutImplAsync(amount, tokenIn, tokenOut).ConfigureAwait(false);
            BigInteger sqrtPriceX96After = quote.SqrtPriceX96After;

            BigRational price = SqrtToPrice(sqrtPriceX96, tokenIn.Decimals, tokenOut.Decimals, token0IsInput);
            BigRational priceAfter = SqrtToPrice(sqrtPriceX96After, tokenIn.Decimals, tokenOut.Decimals, token0IsInput);
            BigRational pImpact = ((price - priceAfter) / price) * 100;
            decimal priceImpact = decimal.Round((decimal)pImpact, 3);

            return priceImpact;

            static BigRational SqrtToPrice(BigInteger sqrt, byte decimals0, byte decimals1, bool token0IsInput)
            {
                BigRational numerator = BigRational.Pow(sqrt, 2);
                BigRational denominator = BigRational.Pow(2, 192);
                BigRational ratio = numerator / denominator;

                BigRational shiftDecimals = BigRational.Pow(10, decimals0 - decimals1);
                ratio *= shiftDecimals;

                if (!token0IsInput)
                {
                    ratio = 1 / ratio;
                }

                return ratio;
            }
        }

        public override Task<BigInteger> GetMaxAmountOfPriceImpactPercentageAsync(decimal priceImpact, CryptoToken tokenIn, DexTokenPoolBase pool)
        {
            UniswapV3TokenPool? tokenPair = GetTokenPair(pool.ContractAddress);
            if (tokenPair is null)
            {
                throw new InvalidOperationException("Token pair not found");
            }

            throw new NotImplementedException();
        }

        public override decimal GetSwapFeePercentage(CryptoToken tokenA, CryptoToken tokenB)
        {
            UniswapV3TokenPool? tokenPair = GetTokenPair(tokenA, tokenB);
            if (tokenPair is null)
            {
                throw new InvalidOperationException("Token pair not found");
            }

            return tokenPair.FeePercentage;
        }

        public override (int Numerator, int Denominator) GetSwapFeeNumeratorAndDenominator(DexTokenPoolBase pool)
        {
            throw new NotImplementedException();
        }

        public override OneSwapInfo MakeSwapInfo(DexTokenPathItem[] path, BigInteger amountIn, BigInteger amountOut)
        {
            (CryptoToken gg, uint FeeInHundredthsOfBip)[] path2 = path
                .Select(p =>
                    {
                        var pool = (UniswapV3TokenPool)p.Pool;
                        return (p.ZeroAreInput ? pool.Token0 : pool.Token1, pool.FeeInHundredthsOfBip);
                    }
                )
                .ToArray();
            return SolidityBridge.MakeUniswapV3ProtocolSwapInfo(
                _routerContract,
                path2,
                amountIn,
                amountOut,
                DateTime.Now.AddSeconds(1200)
            );
        }

        public override async Task UpdatePoolsAsync(CancellationToken cancellationToken = default)
        {
            await Pools.ParallelForEachAsync(
                async pair =>
                {
                    (BigInteger reserve0, BigInteger reserve1) = await GetReservesAsync(pair).ConfigureAwait(false);
                    pair.UpdateReserve(reserve0, reserve1);
                },
                Provider.ProvidersCount,
                cancellationToken
            ).ConfigureAwait(false);
        }
    }
}
