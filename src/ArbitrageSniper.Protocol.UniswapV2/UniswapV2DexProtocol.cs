using System.Numerics;
using ArbitrageSniper.Cache;
using ArbitrageSniper.Contracts.BalancerFlashLoanRecipient.ContractDefinition;
using ArbitrageSniper.Dexes;
using ArbitrageSniper.Provider;
using ArbitrageSniper.Token;
using Dasync.Collections;
using Microsoft.Extensions.Logging;
using Nethereum.Contracts.ContractHandlers;
using Nethereum.RPC.Eth.DTOs;
using Nethereum.Util;
using Newtonsoft.Json.Linq;

namespace ArbitrageSniper.Protocol.UniswapV2;

public sealed class UniswapV2DexProtocol : DexProtocolBase<UniswapV2TokenPair>
{
    private readonly ILogger _logger;
    private readonly decimal _swapFeePercentage;
    private readonly decimal _swapFee;
    private readonly int _feeDenominator;
    private readonly int _feeNumerator;
    private readonly string _factoryContract;
    private readonly string _routerContract;

    public override DexProtocolType ProtocolType { get; }

    public UniswapV2DexProtocol(ILogger logger, ConfigDex configDex, NodeProviderManager provider, decimal swapFeePercentage)
        : base(logger, configDex, provider)
    {
        _logger = logger;
        _swapFeePercentage = swapFeePercentage;
        _swapFee = swapFeePercentage / 100m;

        if (_swapFee > 1m)
        {
            throw new ArgumentOutOfRangeException(nameof(swapFeePercentage), "Swap fee percentage must be less than 100%");
        }

        decimal x = 1 - _swapFee;
        int decimalPlaces = BitConverter.GetBytes(decimal.GetBits(x)[3])[2];
        _feeDenominator = (int)Math.Pow(10, decimalPlaces);
        _feeNumerator = (int)(x * _feeDenominator);

        ConfigDexNetwork configDexNetwork = configDex.Networks.First(n => n.Name == provider.Network.ToString("G"));
        _factoryContract = configDexNetwork.Options["factory"];
        _routerContract = configDexNetwork.Options["router"];

        ProtocolType = DexProtocolType.UniswapV2;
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

    private void OnSwapEvent(Pair.SwapEventDTO ev, FilterLog log, DexTokenPoolBase pool)
    {
        // Update reserves
        _ = GetReservesAsync(pool).ContinueWith(async r =>
            {
                (BigInteger reserve0, BigInteger reserve1) = await r.ConfigureAwait(false);
                pool.UpdateReserve(reserve0, reserve1);
            }
        );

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

    private void OnSyncEvent(Pair.SyncEventDTO ev, FilterLog log, DexTokenPoolBase pool)
    {
        // Update reserves
        _ = GetReservesAsync(pool).ContinueWith(async r =>
            {
                (BigInteger reserve0, BigInteger reserve1) = await r.ConfigureAwait(false);
                pool.UpdateReserve(reserve0, reserve1);
            }
        );
    }

    private void OnMintEvent(Pair.MintEventDTO ev, FilterLog log, DexTokenPoolBase pool)
    {
        // Update reserves
        _ = GetReservesAsync(pool).ContinueWith(async r =>
            {
                (BigInteger reserve0, BigInteger reserve1) = await r.ConfigureAwait(false);
                pool.UpdateReserve(reserve0, reserve1);
            }
        );
    }

    private void OnBurnEvent(Pair.BurnEventDTO ev, FilterLog log, DexTokenPoolBase pool)
    {
        // Update reserves
        _ = GetReservesAsync(pool).ContinueWith(async r =>
            {
                (BigInteger reserve0, BigInteger reserve1) = await r.ConfigureAwait(false);
                pool.UpdateReserve(reserve0, reserve1);
            }
        );
    }

    private async Task<string?> GetTokenPairContractAsync(string tokenA, string tokenB)
    {
        NodeProvider p = Provider.GetNextProvider();
        ContractHandler factoryContractHandler = p.Web3Instance.Eth.GetContractHandler(_factoryContract);

        var getPairFunction = new Factory.GetPairFunction()
        {
            TokenA = tokenA,
            TokenB = tokenB
        };

        return await factoryContractHandler.QueryAsync<Factory.GetPairFunction, string>(getPairFunction);
    }

    private async Task<string?> GetToken0Async(string tokenPairAddress)
    {
        NodeProvider p = Provider.GetNextProvider();

        ContractHandler tokenPairContractHandler = p.Web3Instance.Eth.GetContractHandler(tokenPairAddress);
        return await tokenPairContractHandler.QueryAsync<Pair.Token0Function, string>(new Pair.Token0Function());
    }

    private async Task<string?> GetToken1Async(string tokenPairAddress)
    {
        NodeProvider p = Provider.GetNextProvider();

        ContractHandler tokenPairContractHandler = p.Web3Instance.Eth.GetContractHandler(tokenPairAddress);
        return await tokenPairContractHandler.QueryAsync<Pair.Token1Function, string>(new Pair.Token1Function());
    }

    protected override async Task<IEnumerable<DexSubscription>> SubscribeToEventAsync()
    {
        var subscriptions = new List<DexSubscription>();

        foreach (UniswapV2TokenPair pool in TokenPools)
        {
            await SubscribeAsync<Pair.SwapEventDTO>(subscriptions, pool, OnSwapEvent).ConfigureAwait(false);
            await SubscribeAsync<Pair.SyncEventDTO>(subscriptions, pool, OnSyncEvent).ConfigureAwait(false);
            await SubscribeAsync<Pair.MintEventDTO>(subscriptions, pool, OnMintEvent).ConfigureAwait(false);
            await SubscribeAsync<Pair.BurnEventDTO>(subscriptions, pool, OnBurnEvent).ConfigureAwait(false);
        }

        return subscriptions;
    }

    protected override Task<bool> OnInitializeAsync()
    {
        return Task.FromResult(true);
    }

    protected override async Task<List<UniswapV2TokenPair>> InitTokenPools(CacheManager cache, (string, string)[] pairs, IReadOnlyList<CryptoToken> tokens)
    {
        var tokenPains = new List<UniswapV2TokenPair>(pairs.Length);
        foreach ((string tokenAAddress, string tokenBAddress) in pairs)
        {
            CryptoToken tokenA = tokens.First(t => t.Address == tokenAAddress);
            CryptoToken tokenB = tokens.First(t => t.Address == tokenBAddress);

            UniswapV2TokenPair tokenPair;
            JObject? jObject = cache.GetPool(Name, Provider.Network, tokenAAddress, tokenBAddress);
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

                tokenPair = UniswapV2TokenPair.FromJson(this, Provider.Network, tokenA, tokenB, jObject);
            }
            else
            {
                string? pairTokenContract = await GetTokenPairContractAsync(tokenAAddress, tokenBAddress).ConfigureAwait(false);
                if (pairTokenContract is null or AddressUtil.ZERO_ADDRESS)
                {
                    _logger.LogWarning("[{DexName,-15}] Pair [{Token0,-8}-{Token1,8}] not found",
                        Name,
                        tokenA.Symbol,
                        tokenB.Symbol
                    );

                    cache.AddNotfoundPool(this, Provider.Network, tokenA, tokenB);
                    continue;
                }

                string? token0Address = await GetToken0Async(pairTokenContract);
                string? token1Address = await GetToken1Async(pairTokenContract);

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

                tokenPair = new UniswapV2TokenPair()
                {
                    ContractAddress = pairTokenContract,
                    Dex = this,
                    Network = Provider.Network,
                    Token0 = token0,
                    Token1 = token1
                };

                cache.AddPool(this, tokenPair, null);
            }

            tokenPains.Add(tokenPair);
            _logger.LogInformation("[{DexName,-15}] Pair [{Token0,-8}-{Token1,8}] token address: {PairTokenContractAddress}",
                Name,
                tokenPair.Token0.Symbol,
                tokenPair.Token1.Symbol,
                tokenPair.ContractAddress
            );
        }

        return tokenPains;
    }

    public override async Task<(BigInteger Reserve0, BigInteger Reserve1)> GetReservesAsync(DexTokenPoolBase pool)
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

    public override async Task<BigInteger> GetAmountsOutAsync(BigInteger amountIn, CryptoToken tokenIn, CryptoToken tokenOut)
    {
        if (amountIn == 0)
        {
            throw new ArgumentException("AmountIn must be greater than 0", nameof(amountIn));
        }

        UniswapV2TokenPair? tokenPair = GetTokenPair(tokenIn, tokenOut);
        if (tokenPair is null)
        {
            throw new InvalidOperationException("Token pair not found");
        }

        BigRational reserveIn = tokenPair.Token0 == tokenIn ? tokenPair.Reserve0 : tokenPair.Reserve1;
        BigRational reserveOut = tokenPair.Token0 == tokenOut ? tokenPair.Reserve0 : tokenPair.Reserve1;
        BigRational amountOut = reserveOut * amountIn * _feeNumerator / (reserveIn * _feeDenominator + amountIn * _feeNumerator);

        if (amountOut == 0)
        {
            throw new InvalidOperationException("Amount out is zero, Use BigRational instead maybe fix the problem");
        }

        return (BigInteger)amountOut;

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

        return _feeNumerator * amountIn * reserveOut / (_feeDenominator * reserveIn + _feeNumerator * amountIn);
    }

    public override async Task<decimal> GetPriceImpactPercentageAsync(BigInteger amount, CryptoToken tokenIn, DexTokenPoolBase pool)
    {
        // https://ethereum.stackexchange.com/questions/102063/understand-price-impact-and-liquidity-in-pancakeswap
        UniswapV2TokenPair? tokenPair = GetTokenPair(pool.ContractAddress);
        if (tokenPair is null)
        {
            throw new InvalidOperationException("Token pair not found");
        }

        (BigInteger reserve0, BigInteger reserve1) = await GetReservesAsync(tokenPair).ConfigureAwait(false);
        BigInteger reserve = tokenPair.Token0 == tokenIn ? reserve0 : reserve1;

        decimal fee = GetSwapFeePercentage(tokenPair.Token0, tokenPair.Token1) / 100;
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

    public override decimal GetSwapFeePercentage(CryptoToken tokenA, CryptoToken tokenB)
    {
        return _swapFeePercentage;
    }

    public override (int Numerator, int Denominator) GetSwapFeeNumeratorAndDenominator(DexTokenPoolBase pool)
    {
        return (_feeNumerator, _feeDenominator);
    }

    public override decimal CalculateSwapFees(decimal count, CryptoToken amountToken, CryptoToken tokenToGetPairOrPool)
    {
        return count * _swapFee;
    }

    public override OneSwapInfo MakeSwapInfo(DexTokenPathItem[] path, BigInteger amountIn, BigInteger amountOut)
    {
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

    public override async Task UpdatePoolsAsync(CancellationToken cancellationToken = default)
    {
        /* Batch update will make node provider to spam http 449 too many requests */
        //Dictionary<DexTokenPool, Pair.GetReservesOutputDTO> result = await UpdatePoolsAsync<Pair.GetReservesFunction, Pair.GetReservesOutputDTO>().ConfigureAwait(false);
        //foreach ((DexTokenPool pool, Pair.GetReservesOutputDTO reserve) in result)
        //{
        //    pool.UpdateReserve(reserve.Reserve0, reserve.Reserve1);
        //}

        await TokenPools.ParallelForEachAsync(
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
