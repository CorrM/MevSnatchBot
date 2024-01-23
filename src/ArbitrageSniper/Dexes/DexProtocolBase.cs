using System.Diagnostics;
using System.Numerics;
using System.Reactive.Linq;
using System.Reactive.Subjects;
using ArbitrageSniper.Cache;
using ArbitrageSniper.Contracts.BalancerFlashLoanRecipient.ContractDefinition;
using ArbitrageSniper.Network;
using ArbitrageSniper.Provider;
using ArbitrageSniper.Token;
using Microsoft.Extensions.Logging;
using Nethereum.ABI.FunctionEncoding.Attributes;
using Nethereum.Contracts;
using Nethereum.Contracts.CQS;
using Nethereum.Contracts.MessageEncodingServices;
using Nethereum.JsonRpc.Client;
using Nethereum.RPC.Eth.DTOs;
using Nethereum.RPC.Eth.Transactions;
using Nethereum.RPC.Reactive.Eth.Subscriptions;

namespace ArbitrageSniper.Dexes;

[DebuggerDisplay("{Name}")]
public abstract class DexProtocolBase<TPool> : IDexProtocol, IAsyncDisposable
    where TPool : DexTokenPoolBase
{
    private readonly List<TPool> _tokenPools;
    private bool _initialized;
    private DexSubscription[] _eventsSubscriptions;

    protected Subject<CryptoTokenSwapEvent> OnSwap { get; }

    public abstract DexProtocolType ProtocolType { get; }

    public string Name { get; }
    public CryptoNetwork[] SupportedNetworks { get; }
    public NodeProviderManager Provider { get; }
    public IReadOnlyList<TPool> TokenPools => _tokenPools;
    IReadOnlyList<DexTokenPoolBase> IDexProtocol.TokenPools => _tokenPools;

    protected DexProtocolBase(ILogger logger, ConfigDex configDex, NodeProviderManager provider)
    {
        _eventsSubscriptions = Array.Empty<DexSubscription>();
        _tokenPools = new List<TPool>();

        OnSwap = new Subject<CryptoTokenSwapEvent>();

        Name = configDex.Name;
        SupportedNetworks = configDex.Networks.Select(n => Enum.Parse<CryptoNetwork>(n.Name)).ToArray();
        Provider = provider;
    }

    private static IEnumerable<(T, T)> GeneratePairs<T>(IEnumerable<T> list)
    {
        IEnumerable<T> enumerable = list as T[] ?? list.ToArray();
        return enumerable.SelectMany((fst, i) => enumerable.Skip(i + 1).Select(snd => (fst, snd)));
    }

    protected async Task<Dictionary<DexTokenPoolBase, TReserveOutput>> UpdatePoolsBatchAsync<TReserveFunc, TReserveOutput>()
        where TReserveFunc : ContractMessageBase, new()
        where TReserveOutput : IFunctionOutputDTO
    {
        NodeProvider p = Provider.GetNextProvider();

        var rpc = new RpcRequestResponseBatch();
        var funcEncodingService = new FunctionMessageEncodingService<TReserveFunc>();
        var ethCall = new EthCall(p.Web3Instance.Client);

        var resultDir = new Dictionary<IRpcRequestResponseBatchItem, DexTokenPoolBase>();
        for (int i = 0; i < TokenPools.Count; i++)
        {
            DexTokenPoolBase pair = TokenPools[i];

            funcEncodingService.SetContractAddress(pair.ContractAddress);

            CallInput callInput = funcEncodingService.CreateCallInput(new TReserveFunc());
            RpcRequestResponseBatchItem<EthCall, string> batchItem = ethCall.CreateBatchItem(callInput, i);

            resultDir.Add(batchItem, pair);
            rpc.BatchItems.Add(batchItem);
        }

        RpcRequestResponseBatch rpcRequestResponseBatch = await p.Web3Instance.Client.SendBatchRequestAsync(rpc).ConfigureAwait(false);
        IRpcRequestResponseBatchItem? errorItem = rpcRequestResponseBatch.BatchItems.Find(item => item.HasError);
        if (errorItem is not null)
        {
            throw new RpcResponseException(errorItem.RpcError);
        }

        var ret = new Dictionary<DexTokenPoolBase, TReserveOutput>();
        foreach (IRpcRequestResponseBatchItem rpcReqRes in rpcRequestResponseBatch.BatchItems)
        {
            if (rpcReqRes.HasError)
            {
                throw new RpcResponseException(rpcReqRes.RpcError);
            }

            DexTokenPoolBase pair = resultDir[rpcReqRes];
            var result = funcEncodingService.DecodeSimpleTypeOutput<TReserveOutput>(rpcReqRes.RawResponse as string);

            ret.Add(pair, result);
        }

        return ret;
    }

    private async Task<EthLogsObservableSubscription> SubscribeToEventAsync<T>(
        TPool tokenPool,
        Action<string>? onSubscribe,
        Action<T, FilterLog, TPool> onEvent,
        Action<FilterLog>? onError) where T : IEventDTO, new()
    {
        NodeProvider p = Provider.GetNextProvider();

        Event<T> swapEventHandler = p.Web3Instance.Eth.GetEvent<T>(tokenPool.ContractAddress);
        NewFilterInput filter = swapEventHandler.CreateFilterInput(); // Filter by pairTokenContractAddress and event signature hashed by Keccak-256

        var subscription = new EthLogsObservableSubscription(p.WebSocketClient);
        subscription.GetSubscriptionDataResponsesAsObservable().Subscribe(log =>
            {
                EventLog<T>? decoded = Event<T>.DecodeEvent(log);
                if (decoded is not null)
                {
                    onEvent.Invoke(decoded.Event, log, tokenPool);
                }
                else
                {
                    onError?.Invoke(log);
                }
            }
        );

        if (onSubscribe is not null)
        {
            subscription.GetSubscribeResponseAsObservable().Subscribe(onSubscribe);
        }

        await subscription.SubscribeAsync(filter);
        return subscription;
    }

    protected async Task SubscribeAsync<T>(List<DexSubscription> subscriptions, TPool pool, Action<T, FilterLog, TPool> onSwapEvent)
        where T : IEventDTO, new()
    {
        DexSubscription dexSubscription = null!;
        EthLogsObservableSubscription subscription = await SubscribeToEventAsync<T>(
            pool,
            id => dexSubscription.Id = id,
            onSwapEvent,
            null
        );

        dexSubscription = new DexSubscription()
        {
            Id = "",
            Pool = pool,
            Subscription = subscription
        };

        subscriptions.Add(dexSubscription);
    }

    protected abstract Task<IEnumerable<DexSubscription>> SubscribeToEventAsync();

    protected abstract Task<List<TPool>> InitTokenPools(CacheManager cache, (string, string)[] pairs, IReadOnlyList<CryptoToken> tokens);

    protected abstract Task<bool> OnInitializeAsync();

    public abstract Task<(BigInteger Reserve0, BigInteger Reserve1)> GetReservesAsync(DexTokenPoolBase pool);

    /// <inheritdoc />
    public abstract Task<BigInteger> GetAmountsInAsync(BigInteger amount, CryptoToken tokenIn, CryptoToken tokenOut);

    /// <inheritdoc />
    public abstract Task<BigInteger> GetAmountsOutAsync(BigInteger amountIn, CryptoToken tokenIn, CryptoToken tokenOut);

    /// <inheritdoc />
    public abstract BigInteger GetAmountOutByCustomReserves(BigInteger amountIn, BigInteger reserveIn, BigInteger reserveOut);

    /// <inheritdoc />
    public abstract Task<decimal> GetPriceImpactPercentageAsync(BigInteger amount, CryptoToken tokenIn, DexTokenPoolBase pool);

    /// <inheritdoc />
    public abstract Task<BigInteger> GetMaxAmountOfPriceImpactPercentageAsync(decimal priceImpact, CryptoToken tokenIn, DexTokenPoolBase pool);

    /// <inheritdoc />
    public abstract decimal GetSwapFeePercentage(CryptoToken tokenA, CryptoToken tokenB);

    /// <inheritdoc />
    public abstract (int Numerator, int Denominator) GetSwapFeeNumeratorAndDenominator(DexTokenPoolBase pool);

    /// <inheritdoc />
    public abstract decimal CalculateSwapFees(decimal count, CryptoToken amountToken, CryptoToken tokenToGetPairOrPool);

    public abstract OneSwapInfo MakeSwapInfo(DexTokenPathItem[] path, BigInteger amountIn, BigInteger amountOut);

    /// <inheritdoc />
    public uint GetSwapFeeInHundredthsOfBip(CryptoToken tokenA, CryptoToken tokenB)
    {
        return (uint)(GetSwapFeePercentage(tokenA, tokenB) * 10000); // 0.01 => 100, 0.05 => 500
    }

    public BigInteger CalculateSwapFees(BigInteger amount, CryptoToken amountToken, CryptoToken tokenToGetPairOrPool)
    {
        decimal fee = CalculateSwapFees(
            amountToken.ConvertToDecimals(amount),
            amountToken,
            tokenToGetPairOrPool
        );
        return amountToken.ConvertToAmount(fee);
    }

    public async Task<decimal> GetPriceImpactPercentageAsync(decimal count, CryptoToken tokenIn, DexTokenPoolBase pool)
    {
        return await GetPriceImpactPercentageAsync(tokenIn.ConvertToAmount(count), tokenIn, pool).ConfigureAwait(false);
    }

    public async Task<bool> InitializeAsync(CacheManager cache, IReadOnlyList<CryptoToken> tokens)
    {
        if (_initialized)
        {
            return false;
        }

        _initialized = await OnInitializeAsync().ConfigureAwait(false);
        if (!_initialized)
        {
            return false;
        }

        (string, string)[] pairs = GeneratePairs(tokens.Select(t => t.Address)).ToArray();
        List<TPool> tokenPairs = await InitTokenPools(cache, pairs, tokens).ConfigureAwait(false);

        _tokenPools.AddRange(tokenPairs);

        return true;
    }

    public async Task<bool> StartAsync()
    {
        if (!_initialized)
        {
            throw new InvalidOperationException("Not initialized");
        }

        if (!Provider.IsConnected())
        {
            return false;
        }

        _eventsSubscriptions = (await SubscribeToEventAsync().ConfigureAwait(false)).ToArray();
        return true;
    }

    public abstract Task UpdatePoolsAsync(CancellationToken cancellationToken = default);

    /// <summary>
    /// Gets token pair/pool
    /// </summary>
    /// <returns>Token pair/pool if found. Otherwise null</returns>
    public TPool? GetTokenPair(string pairTokenContract)
    {
        return string.IsNullOrWhiteSpace(pairTokenContract) ? null : _tokenPools.Find(p => p.ContractAddress == pairTokenContract);
    }

    /// <summary>
    /// Gets token pair/pool
    /// </summary>
    /// <returns>Token pair/pool if found. Otherwise null</returns>
    public TPool? GetTokenPair(CryptoToken tokenA, CryptoToken tokenB)
    {
        if (tokenA == tokenB)
        {
            return null;
        }

        foreach (TPool p in _tokenPools)
        {
            if ((p.Token0 == tokenA && p.Token1 == tokenB) || (p.Token0 == tokenB && p.Token1 == tokenA))
            {
                return p;
            }
        }

        return null;
    }

    public IObservable<CryptoTokenSwapEvent> GetOnSwapObservable()
    {
        return OnSwap.AsObservable();
    }

    public async ValueTask DisposeAsync()
    {
        if (_eventsSubscriptions.Length != 0)
        {
            var unsubTasks = new List<Task>(_eventsSubscriptions.Length);
            foreach (DexSubscription sub in _eventsSubscriptions)
            {
                unsubTasks.Add(sub.Subscription.UnsubscribeAsync());
            }

            await Task.WhenAll(unsubTasks);
        }

        GC.SuppressFinalize(this);
    }

    /// <inheritdoc />
    DexTokenPoolBase? IDexProtocol.GetTokenPool(string pairTokenContract)
    {
        return GetTokenPair(pairTokenContract);
    }

    /// <inheritdoc />
    DexTokenPoolBase? IDexProtocol.GetTokenPool(CryptoToken tokenA, CryptoToken tokenB)
    {
        return GetTokenPair(tokenA, tokenB);
    }
}
