using MevSnatchBot.Dexes;
using MevSnatchBot.MEV.Arbitrage.Strategies;
using MevSnatchBot.Provider;
using MevSnatchBot.Token;
using Microsoft.Extensions.Logging;

namespace MevSnatchBot.MEV.Arbitrage
{
    public sealed class ArbitrageMev : IAsyncDisposable
    {
        private readonly ILogger _logger;
        private readonly NodeProviderManager _provider;
        private readonly StrategyBase _strategy;
        private readonly IDexProtocol[] _dexes;
        private readonly List<IDisposable> _dexesEventsSubscriptions;
        private bool _init;
        private bool _running;

        public ArbitrageMev(ILogger<ArbitrageMev> logger, NodeProviderManager provider, StrategyBase strategy, IDexProtocol[] dexes)
        {
            _logger = logger;
            _provider = provider;
            _strategy = strategy;
            _dexes = dexes;
            _dexesEventsSubscriptions = new List<IDisposable>();
        }

        private void OnSwap(CryptoTokenSwapEvent swapEvent)
        {
            //bool exists = _possibleOpportunities.Select(po => po)
            //    .Any(po =>
            //        (po.TokenA.Address == swapEvent.Pool.Token0.Address && po.TokenB.Address == swapEvent.Pool.Token1.Address)
            //        || (po.TokenA.Address == swapEvent.Pool.Token1.Address && po.TokenB.Address == swapEvent.Pool.Token0.Address)
            //    );
            //if (exists)
            //{
            //    return;
            //}

            //var opportunity = new ArbitragePossibleOpportunity()
            //{
            //    Dex = swapEvent.Pool.Dex,
            //    TokenA = swapEvent.Pool.Token0,
            //    TokenB = swapEvent.Pool.Token1,
            //};
            //_possibleOpportunities.Enqueue(opportunity);
        }

        private Task SubscribeToDexesEventsAsync(CancellationToken cancellationToken = default)
        {
            foreach (IDexProtocol dex in _dexes)
            {
                cancellationToken.ThrowIfCancellationRequested();

                Action<CryptoTokenSwapEvent> onNext = s =>
                {
                    try
                    {
                        OnSwap(s);
                    }
                    catch (Exception e)
                    {
                        _logger.LogError(e, "[{DexName,-15}] Error on OnSwap", dex.Name);
                    }
                };

                IDisposable subscribe = dex.GetOnSwapObservable().Subscribe(onNext);
                _dexesEventsSubscriptions.Add(subscribe);
            }

            return Task.CompletedTask;
        }

        public async Task<bool> InitializeAsync(CancellationToken cancellationToken = default)
        {
            if (_init)
            {
                throw new InvalidOperationException("ArbitrageMev is already initialized");
            }

            _init = true;

            _logger.LogInformation("Subscribing to dexes events");
            await SubscribeToDexesEventsAsync(cancellationToken).ConfigureAwait(false);

            return true;
        }

        public async Task<bool> StartAsync(CancellationToken cancellationToken = default)
        {
            if (!_init)
            {
                throw new InvalidOperationException("ArbitrageMev is not initialized");
            }

            if (_running)
            {
                throw new InvalidOperationException("ArbitrageMev is already running");
            }

            _running = true;
            _logger.LogInformation("Arbitrage started");

            Task tk1 = Task.Factory.StartNew(async () =>
                {
                    while (!cancellationToken.IsCancellationRequested && _running)
                    {
                        await _provider.UpdateGasPriceAsync().ConfigureAwait(false);
                        await Task.Delay(7_000, cancellationToken);
                    }
                },
                cancellationToken,
                TaskCreationOptions.LongRunning,
                TaskScheduler.Default
            );

            await _strategy.RunAsync(_dexes, cancellationToken).ConfigureAwait(false);
            await tk1.ConfigureAwait(false);

            _running = false;
            return true;
        }

        public async ValueTask DisposeAsync()
        {
            foreach (IDisposable subscription in _dexesEventsSubscriptions)
            {
                subscription.Dispose();
            }

            foreach (IDexProtocol dex in _dexes)
            {
                await dex.DisposeAsync().ConfigureAwait(false);
            }
        }
    }
}
