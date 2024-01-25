using System.Numerics;
using MevSnatchBot.Contracts.BalancerFlashLoanRecipient.ContractDefinition;
using MevSnatchBot.Database;
using MevSnatchBot.Dexes;
using MevSnatchBot.Provider;
using MevSnatchBot.Token;
using Microsoft.Extensions.Logging;
using Nethereum.Contracts.ContractHandlers;
using Nethereum.RPC.Eth.DTOs;
using Nethereum.Util;
using Newtonsoft.Json.Linq;

namespace MevSnatchBot.Protocol.UniswapV2
{
    public sealed class UniswapV2DexProtocol : DexProtocolBase<UniswapV2TokenPair>
    {
        private readonly ILogger _logger;
        private readonly DexProtocolFee _protocolFee;
        private readonly string _factoryContract;
        private readonly string _routerContract;

        public UniswapV2DexProtocol(ILogger logger, ConfigDex configDex, NodeProviderManager provider, decimal swapFeePercentage)
            : base(configDex.Name, DexProtocolType.UniswapV2, provider)
        {
            _logger = logger;

            switch (swapFeePercentage)
            {
                case <= 0:
                    throw new ArgumentOutOfRangeException(nameof(swapFeePercentage), "Swap fee percentage must be greater than 0%");

                case >= 100:
                    throw new ArgumentOutOfRangeException(nameof(swapFeePercentage), "Swap fee percentage must be less than 100%");
            }

            decimal swapFee = swapFeePercentage / 100m;
            decimal x = 1 - swapFee;
            int decimalPlaces = BitConverter.GetBytes(decimal.GetBits(x)[3])[2];
            int feeDenominator = (int)Math.Pow(10, decimalPlaces);
            int feeNumerator = (int)(x * feeDenominator);

            _protocolFee = new DexProtocolFee()
            {
                Percentage = swapFeePercentage,
                Bips = (int)(swapFeePercentage * 10_000),
                Denominator = feeDenominator,
                Numerator = feeNumerator,
            };

            ConfigDexNetwork configDexNetwork = configDex.Networks.First(n => n.Name == provider.Network.ToString("G"));
            _factoryContract = configDexNetwork.Options["factory"];
            _routerContract = configDexNetwork.Options["router"];
        }

        private void LogSwapEvent(CryptoTokenSwapEvent swapEvent, BigInteger amount0In, BigInteger amount0Out, BigInteger amount1In, BigInteger amount1Out)
        {
            _logger.LogInformation("[{DexName,-15}] ===============================", swapEvent.Pool.Dex.Name);
            _logger.LogInformation("[{DexName,-15}] OnSwap", swapEvent.Pool.Dex.Name);
            _logger.LogInformation("[{DexName,-15}] Tx: {TransactionHash}", swapEvent.Pool.Dex.Name, swapEvent.TransactionHash);
            _logger.LogInformation("[{DexName,-15}] Sender: {Sender}", swapEvent.Pool.Dex.Name, swapEvent.Sender);
            _logger.LogInformation("[{DexName,-15}] To: {To}", swapEvent.Pool.Dex.Name, swapEvent.To);

            switch (swapEvent.Direction)
            {
                case TokenSwapDirection.ZeroInputOneOutput:
                    _logger.LogInformation(
                        "[{DexName,-15}] {AmountIn} {Token0} -> {AmountOut} {Token1}",
                        swapEvent.Pool.Dex.Name,
                        swapEvent.Pool.Token0.ConvertToDecimals(amount0In),
                        swapEvent.Pool.Token0.Symbol,
                        swapEvent.Pool.Token1.ConvertToDecimals(amount1Out),
                        swapEvent.Pool.Token1.Symbol
                    );
                    break;

                case TokenSwapDirection.OneInputZeroOutput:
                    _logger.LogInformation(
                        "[{DexName,-15}] {AmountIn} {Token1} -> {AmountOut} {Token0}",
                        swapEvent.Pool.Dex.Name,
                        swapEvent.Pool.Token1.ConvertToDecimals(amount1In),
                        swapEvent.Pool.Token1.Symbol,
                        swapEvent.Pool.Token0.ConvertToDecimals(amount0Out),
                        swapEvent.Pool.Token0.Symbol
                    );
                    break;

                case TokenSwapDirection.Multi:
                    _logger.LogInformation(
                        "[{DexName,-15}] {Amount0In} {Token00}, {Amount1In} {Token01} -> {Amount0Out} {Token10}, {Amount1Out} {Token11}",
                        swapEvent.Pool.Dex.Name,
                        swapEvent.Pool.Token0.ConvertToDecimals(amount0In),
                        swapEvent.Pool.Token0.Symbol,
                        swapEvent.Pool.Token1.ConvertToDecimals(amount1In),
                        swapEvent.Pool.Token1.Symbol,
                        swapEvent.Pool.Token0.ConvertToDecimals(amount0Out),
                        swapEvent.Pool.Token0.Symbol,
                        swapEvent.Pool.Token1.ConvertToDecimals(amount1Out),
                        swapEvent.Pool.Token1.Symbol
                    );
                    break;

                default:
                    throw new IndexOutOfRangeException("Unexpected token swap direction");
            }
        }

        private async Task UpdatePoolFromEvent(UniswapV2TokenPair pool)
        {
            (BigInteger reserve0, BigInteger reserve1) = await GetReservesAsync(pool);
            pool.UpdateReserve(reserve0, reserve1);
        }

        private void OnSwapEvent(Pair.SwapEventDTO ev, FilterLog log, UniswapV2TokenPair pool)
        {
            // Update pool
            _ = UpdatePoolFromEvent(pool).ConfigureAwait(false);

            TokenSwapDirection direction;
            if (ev.Amount0In != 0 && ev.Amount1In == 0)
            {
                direction = TokenSwapDirection.ZeroInputOneOutput;
            }
            else if (ev.Amount1In != 0 && ev.Amount0In == 0)
            {
                direction = TokenSwapDirection.OneInputZeroOutput;
            }
            else
            {
                direction = TokenSwapDirection.Multi;
                /*
                // https://ethereum.stackexchange.com/questions/151948/how-to-calculate-swap-price-from-a-uniswap-v2-swap-event-when-both-amount0in-and
                Token input;
                Token output;

                if (swapEvent.Amount0Out == 0 && swapEvent.Amount1Out != 0)
                {
                    input = swapEvent.Pair.Token0;
                    output = swapEvent.Pair.Token1;
                }
                else if (swapEvent.Amount1Out == 0 && swapEvent.Amount0Out != 0)
                {
                    input = swapEvent.Pair.Token1;
                    output = swapEvent.Pair.Token0;
                }
                else
                {
                    // TODO: IDK what to do here
                    break;
                }
                */
            }

            var tokenSwapEvent = new CryptoTokenSwapEvent()
            {
                TransactionHash = log.TransactionHash,
                Sender = ev.Sender,
                To = ev.To,
                Pool = pool,
                Direction = direction,
            };

            OnSwap.OnNext(tokenSwapEvent);
        }

        private void OnSyncEvent(Pair.SyncEventDTO ev, FilterLog log, UniswapV2TokenPair pool)
        {
            // Update pool
            _ = UpdatePoolFromEvent(pool).ConfigureAwait(false);
        }

        private void OnMintEvent(Pair.MintEventDTO ev, FilterLog log, UniswapV2TokenPair pool)
        {
            // Update pool
            _ = UpdatePoolFromEvent(pool).ConfigureAwait(false);
        }

        private void OnBurnEvent(Pair.BurnEventDTO ev, FilterLog log, UniswapV2TokenPair pool)
        {
            // Update pool
            _ = UpdatePoolFromEvent(pool).ConfigureAwait(false);
        }

        private async Task<string> GetToken0Async(string poolAddress)
        {
            NodeProvider p = Provider.GetNextProvider();

            ContractHandler tokenPairContractHandler = p.Web3Instance.Eth.GetContractHandler(poolAddress);
            return await tokenPairContractHandler.QueryAsync<Pair.Token0Function, string>(new Pair.Token0Function());
        }

        private async Task<string> GetToken1Async(string poolAddress)
        {
            NodeProvider p = Provider.GetNextProvider();

            ContractHandler tokenPairContractHandler = p.Web3Instance.Eth.GetContractHandler(poolAddress);
            return await tokenPairContractHandler.QueryAsync<Pair.Token1Function, string>(new Pair.Token1Function());
        }

        private async Task<string?> GetTokenPairContractAsync(CryptoToken tokenA, CryptoToken tokenB)
        {
            NodeProvider p = Provider.GetNextProvider();
            ContractHandler factoryContractHandler = p.Web3Instance.Eth.GetContractHandler(_factoryContract);

            var getPairFunction = new Factory.GetPairFunction()
            {
                TokenA = tokenA.Address,
                TokenB = tokenB.Address
            };

            return await factoryContractHandler.QueryAsync<Factory.GetPairFunction, string>(getPairFunction);
        }

        protected override async Task<List<DexSubscription>> SubscribeToEventAsync()
        {
            var subscriptions = new List<DexSubscription>();

            foreach (UniswapV2TokenPair pool in Pools)
            {
                await SubscribeAsync<Pair.SwapEventDTO>(subscriptions, pool, OnSwapEvent).ConfigureAwait(false);
                await SubscribeAsync<Pair.SyncEventDTO>(subscriptions, pool, OnSyncEvent).ConfigureAwait(false);
                await SubscribeAsync<Pair.MintEventDTO>(subscriptions, pool, OnMintEvent).ConfigureAwait(false);
                await SubscribeAsync<Pair.BurnEventDTO>(subscriptions, pool, OnBurnEvent).ConfigureAwait(false);
            }

            return subscriptions;
        }

        protected override async Task<List<UniswapV2TokenPair>> InitTokenPools(DatabaseManager db, TokensManager tokensManager, (CryptoToken, CryptoToken)[] pairs)
        {
            var tokenPains = new List<UniswapV2TokenPair>(pairs.Length);
            foreach ((CryptoToken tokenA, CryptoToken tokenB) in pairs)
            {
                UniswapV2TokenPair tokenPair;
                JObject? jObject = db.GetPool(Name, Provider.Network, tokenA.Address, tokenB.Address);
                if (jObject is not null)
                {
                    if (jObject[CacheManagerConstants.POOL_ADDRESS_KEY].Value<string>() == AddressUtil.ZERO_ADDRESS)
                    {
                        _logger.LogWarning("[{DexName,-15}] Pool [{Token0,-8}-{Token1,8}]: not found",
                            Name,
                            tokenA.Symbol,
                            tokenB.Symbol
                        );

                        continue;
                    }

                    tokenPair = UniswapV2TokenPair.FromJson(this, Provider.Network, tokenA, tokenB, jObject);
                }
                else
                {
                    string? pairTokenContract = await GetTokenPairContractAsync(tokenA, tokenB).ConfigureAwait(false);
                    if (pairTokenContract is null or AddressUtil.ZERO_ADDRESS)
                    {
                        _logger.LogWarning("[{DexName,-15}] Pool [{Token0,-8}-{Token1,8}]: not found",
                            Name,
                            tokenA.Symbol,
                            tokenB.Symbol
                        );

                        db.AddNotfoundPool(this, Provider.Network, tokenA, tokenB);
                        continue;
                    }

                    string token0Address = await GetToken0Async(pairTokenContract);
                    tokenPair = new UniswapV2TokenPair()
                    {
                        ContractAddress = pairTokenContract,
                        Dex = this,
                        Network = Provider.Network,
                        Token0 = tokenA.Address == token0Address ? tokenA : tokenB,
                        Token1 = tokenA.Address == token0Address ? tokenB : tokenA
                    };

                    db.AddPool(this, tokenPair, null);
                }

                tokenPains.Add(tokenPair);
                _logger.LogInformation("[{DexName,-15}] Pool [{Token0,-8}-{Token1,8}]: {PairTokenContractAddress}",
                    Name,
                    tokenPair.Token0.Symbol,
                    tokenPair.Token1.Symbol,
                    tokenPair.ContractAddress
                );
            }

            return tokenPains;
        }

        public override async Task<(BigInteger Reserve0, BigInteger Reserve1)> GetReservesAsync(UniswapV2TokenPair pool)
        {
            NodeProvider p = Provider.GetNextProvider();

            ContractHandler tokenPairContractHandler = p.Web3Instance.Eth.GetContractHandler(pool.ContractAddress);
            Pair.GetReservesOutputDTO reserves =
                await tokenPairContractHandler.QueryAsync<Pair.GetReservesFunction, Pair.GetReservesOutputDTO>(new Pair.GetReservesFunction());

            return (reserves.Reserve0, reserves.Reserve1);
        }

        public override async Task<BigInteger> GetAmountsInAsync(BigInteger amount, CryptoToken tokenIn, CryptoToken tokenOut)
        {
            NodeProvider p = Provider.GetNextProvider();
            ContractHandler routerContractHandler = p.Web3Instance.Eth.GetContractHandler(_routerContract);

            var func = new Router02.GetAmountsInFunction()
            {
                AmountOut = amount,
                Path = [tokenIn.Address, tokenOut.Address]
            };

            List<BigInteger> amounts = await routerContractHandler.QueryAsync<Router02.GetAmountsInFunction, List<BigInteger>>(func);
            return amounts[1];
        }

        public override Task<BigInteger> GetAmountsOutAsync(BigInteger amountIn, CryptoToken tokenIn, CryptoToken tokenOut)
        {
            if (amountIn == 0)
            {
                throw new ArgumentException("AmountIn must be greater than 0", nameof(amountIn));
            }

            UniswapV2TokenPair? tokenPair = GetPool(tokenIn, tokenOut);
            if (tokenPair is null)
            {
                throw new InvalidOperationException($"Token pair not found for tokenIn: {tokenIn.Symbol} tokenOut: {tokenOut.Symbol}");
            }

            BigRational reserveIn = tokenPair.Token0 == tokenIn ? tokenPair.Reserve0 : tokenPair.Reserve1;
            BigRational reserveOut = tokenPair.Token0 == tokenOut ? tokenPair.Reserve0 : tokenPair.Reserve1;
            BigRational amountOut = reserveOut * amountIn * _protocolFee.Numerator / (reserveIn * _protocolFee.Denominator + amountIn * _protocolFee.Numerator);

            if (amountOut == 0)
            {
                throw new InvalidOperationException("Amount out is zero, Use BigRational instead maybe fix the problem");
            }

            return Task.FromResult((BigInteger)amountOut);

            /*
            NodeProvider p = Provider.GetNextProvider();
            ContractHandler routerContractHandler = p.Web3Instance.Eth.GetContractHandler(_routerContract);

            var func = new Router02.GetAmountsOutFunction()
            {
                AmountIn = amountIn,
                Path = [tokenIn.Address, tokenOut.Address]
            };

            List<BigInteger> amounts = await routerContractHandler.QueryAsync<Router02.GetAmountsOutFunction, List<BigInteger>>(func);
            return amounts[1];
            */
        }

        public override BigInteger GetAmountOutByCustomReserves(BigInteger amountIn, BigInteger reserveIn, BigInteger reserveOut)
        {
            if (amountIn <= 0 || reserveIn <= 0 || reserveOut <= 0)
            {
                throw new ArgumentException("Invalid amountIn or reserveIn or reserveOut");
            }

            return _protocolFee.Numerator
                   * amountIn
                   * reserveOut
                   / (_protocolFee.Denominator * reserveIn + _protocolFee.Numerator * amountIn);
        }

        public override DexProtocolFee GetSwapFee(UniswapV2TokenPair pool)
        {
            return _protocolFee;
        }

        public override OneSwapInfo MakeSwapInfo(DexTokenPathItem[] path, BigInteger amountIn, BigInteger amountOut)
        {
            // https://ethereum.stackexchange.com/questions/102221/uniswap-v2-insufficient-input-amount
            if (path.Length > 1 && path[0] == path[^1])
            {
                throw new ArgumentException("Path must not contain the same token as the first and last token", nameof(path));
            }

            var v2Path = new CryptoToken[path.Length + 1];
            for (int i = 0; i < path.Length; i++)
            {
                DexTokenPathItem p = path[i];
                v2Path[i] = p.ZeroAreInput ? p.Pool.Token0 : p.Pool.Token1;
            }

            // Add Output token
            DexTokenPathItem lastPathItem = path[^1];
            v2Path[path.Length] = lastPathItem.ZeroAreInput ? lastPathItem.Pool.Token1 : lastPathItem.Pool.Token0;

            return SolidityBridge.MakeUniswapV2ProtocolSwapInfo(
                _routerContract,
                v2Path,
                amountIn,
                amountOut,
                DateTime.Now.AddSeconds(1200)
            );
        }
    }
}

/*
    public override async Task<decimal> GetPriceImpactPercentageAsync(BigInteger amount, CryptoToken tokenIn, UniswapV2TokenPair pool)
    {
        // https://ethereum.stackexchange.com/questions/102063/understand-price-impact-and-liquidity-in-pancakeswap
        (BigInteger reserve0, BigInteger reserve1) = await GetReservesAsync(pool).ConfigureAwait(false);
        BigInteger reserve = pool.Token0 == tokenIn ? reserve0 : reserve1;

        decimal fee = GetSwapFeePercentage(pool.Token0, pool.Token1) / 100;
        decimal amountIn = (decimal)amount * (1 - fee);
        decimal priceImpactTrade = amountIn / ((decimal)reserve + amountIn);

        return decimal.Round(priceImpactTrade * 100, 3);
    }

    public override async Task<BigInteger> GetMaxAmountOfPriceImpactPercentageAsync(decimal priceImpact, CryptoToken tokenIn, DexTokenPoolBase pool)
    {
        UniswapV2TokenPair? tokenPair = GetTokenPair(pool.ContractAddress);
        if (tokenPair is null)
        {
            throw new InvalidOperationException("Token pair not found");
        }

        (BigInteger reserve0, BigInteger reserve1) = await GetReservesAsync(tokenPair).ConfigureAwait(false);
        BigInteger reserve = tokenPair.Token0 == tokenIn ? reserve0 : reserve1;

        decimal fee = GetSwapFeePercentage(tokenPair.Token0, tokenPair.Token1) / 100;
        decimal maxPriceImpact = priceImpact / 100;

        return new BigInteger((decimal)reserve * maxPriceImpact / ((1 - maxPriceImpact) * (1 - fee)));
    }
 */
