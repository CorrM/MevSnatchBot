using System.Diagnostics;
using System.Numerics;
using System.Reactive.Linq;
using System.Reactive.Subjects;
using MevSnatchBot.Contracts.BalancerFlashLoanRecipient.ContractDefinition;
using MevSnatchBot.Database;
using MevSnatchBot.Provider;
using MevSnatchBot.Token;
using Nethereum.ABI.FunctionEncoding.Attributes;
using Nethereum.Contracts;
using Nethereum.Contracts.CQS;
using Nethereum.Contracts.MessageEncodingServices;
using Nethereum.JsonRpc.Client;
using Nethereum.RPC.Eth.DTOs;
using Nethereum.RPC.Eth.Transactions;
using Nethereum.RPC.Reactive.Eth.Subscriptions;

namespace MevSnatchBot.Dexes
{
    [DebuggerDisplay("{Name}")]
    public abstract class DexProtocolBase<TPool> : IDexProtocol
        where TPool : DexTokenPoolBase
    {
        private readonly List<TPool> _pools;
        private bool _initialized;
        private List<DexSubscription> _eventsSubscriptions;

        protected NodeProviderManager Provider { get; }
        protected Subject<CryptoTokenSwapEvent> OnSwap { get; }

        public string Name { get; }
        public DexProtocolType Protocol { get; }
        public IReadOnlyList<TPool> Pools => _pools;

        protected DexProtocolBase(string name, DexProtocolType protocol, NodeProviderManager provider)
        {
            _eventsSubscriptions = new List<DexSubscription>();
            _pools = new List<TPool>();

            Provider = provider;
            OnSwap = new Subject<CryptoTokenSwapEvent>();

            Name = name;
            Protocol = protocol;
        }

        private static List<(T, T)> GeneratePairs<T>(IReadOnlyList<T> list)
        {
            return list.SelectMany((fst, i) => list.Skip(i + 1).Select(snd => (fst, snd))).ToList();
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


        protected async Task<Dictionary<DexTokenPoolBase, TReserveOutput>> UpdatePoolsBatchAsync<TReserveFunc, TReserveOutput>()
            where TReserveFunc : ContractMessageBase, new()
            where TReserveOutput : IFunctionOutputDTO
        {
            NodeProvider p = Provider.GetNextProvider();

            var rpc = new RpcRequestResponseBatch();
            var funcEncodingService = new FunctionMessageEncodingService<TReserveFunc>();
            var ethCall = new EthCall(p.Web3Instance.Client);

            var resultDir = new Dictionary<IRpcRequestResponseBatchItem, DexTokenPoolBase>();
            for (int i = 0; i < Pools.Count; i++)
            {
                DexTokenPoolBase pair = Pools[i];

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

        protected async Task SubscribeAsync<T>(List<DexSubscription> subscriptions, TPool pool, Action<T, FilterLog, TPool> onSwapEvent)
            where T : IEventDTO, new()
        {
            DexSubscription dexSubscription = null!;
            EthLogsObservableSubscription subscription = await SubscribeToEventAsync(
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

        protected abstract Task<List<DexSubscription>> SubscribeToEventAsync();

        protected abstract Task<List<TPool>> InitTokenPools(DatabaseManager db, TokensManager tokensManager, (CryptoToken, CryptoToken)[] pairs);

        public abstract Task<(BigInteger Reserve0, BigInteger Reserve1)> GetReservesAsync(TPool pool);

        public abstract Task<BigInteger> GetAmountsInAsync(BigInteger amount, CryptoToken tokenIn, CryptoToken tokenOut);

        public abstract Task<BigInteger> GetAmountsOutAsync(BigInteger amountIn, CryptoToken tokenIn, CryptoToken tokenOut);

        public abstract BigInteger GetAmountOutByCustomReserves(BigInteger amountIn, BigInteger reserveIn, BigInteger reserveOut);

        public abstract DexProtocolFee GetSwapFee(TPool pool);

        public abstract OneSwapInfo MakeSwapInfo(DexTokenPathItem[] path, BigInteger amountIn, BigInteger amountOut);

        public async Task<bool> InitializeAsync(DatabaseManager db, TokensManager tokensManager)
        {
            if (_initialized)
            {
                return false;
            }

            _initialized = true;

            if (!Provider.IsConnected())
            {
                return false;
            }

            (CryptoToken, CryptoToken)[] pairs = GeneratePairs(tokensManager.Tokens).ToArray();
            List<TPool> tokenPairs = await InitTokenPools(db, tokensManager, pairs).ConfigureAwait(false);
            _pools.AddRange(tokenPairs);

            // Subscribe to events
            _eventsSubscriptions = await SubscribeToEventAsync().ConfigureAwait(false);

            return true;
        }

        public TPool? GetPool(CryptoToken tokenA, CryptoToken tokenB)
        {
            if (tokenA == tokenB)
            {
                return null;
            }

            foreach (TPool p in _pools)
            {
                if ((p.Token0 == tokenA && p.Token1 == tokenB) || (p.Token0 == tokenB && p.Token1 == tokenA))
                {
                    return p;
                }
            }

            return null;
        }

        public async Task UpdatePoolsAsync(CancellationToken cancellationToken = default)
        {
            /* Batch update will make node provider to spam http 449 too many requests */
            //Dictionary<DexTokenPool, Pair.GetReservesOutputDTO> result = await UpdatePoolsAsync<Pair.GetReservesFunction, Pair.GetReservesOutputDTO>().ConfigureAwait(false);
            //foreach ((DexTokenPool pool, Pair.GetReservesOutputDTO reserve) in result)
            //{
            //    pool.UpdateReserve(reserve.Reserve0, reserve.Reserve1);
            //}

            foreach (TPool pool in _pools)
            {
                // Don't update pools in batch, provider will throw exception
                (BigInteger reserve0, BigInteger reserve1) = await GetReservesAsync(pool).ConfigureAwait(false);
                pool.UpdateReserve(reserve0, reserve1);
            }
        }

        public IObservable<CryptoTokenSwapEvent> GetOnSwapObservable()
        {
            return OnSwap.AsObservable();
        }

        IReadOnlyList<DexTokenPoolBase> IDexProtocol.Pools => _pools;

        Task<(BigInteger Reserve0, BigInteger Reserve1)> IDexProtocol.GetReservesAsync(DexTokenPoolBase pool)
        {
            return GetReservesAsync((TPool)pool);
        }

        DexTokenPoolBase? IDexProtocol.GetPool(CryptoToken tokenA, CryptoToken tokenB)
        {
            return GetPool(tokenA, tokenB);
        }

        DexProtocolFee IDexProtocol.GetSwapFee(DexTokenPoolBase pool)
        {
            return GetSwapFee((TPool)pool);
        }

        public async ValueTask DisposeAsync()
        {
            if (_eventsSubscriptions.Count != 0)
            {
                var unsubTasks = new List<Task>(_eventsSubscriptions.Count);
                foreach (DexSubscription sub in _eventsSubscriptions)
                {
                    unsubTasks.Add(sub.Subscription.UnsubscribeAsync());
                }

                await Task.WhenAll(unsubTasks);
            }

            GC.SuppressFinalize(this);
        }
    }
}
