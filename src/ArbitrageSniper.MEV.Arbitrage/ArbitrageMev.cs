using System.Collections.Concurrent;
using ArbitrageSniper.Arbitrage;
using ArbitrageSniper.Cache;
using ArbitrageSniper.Dexes;
using ArbitrageSniper.MEV.Arbitrage.Strategies;
using ArbitrageSniper.Provider;
using ArbitrageSniper.Token;
using Microsoft.Extensions.Logging;

namespace ArbitrageSniper.MEV.Arbitrage;

public sealed class ArbitrageMev : IAsyncDisposable
{
    private readonly ILogger _logger;
    private readonly DatabaseManager _database;
    private readonly TokensManager _tokensManager;
    private readonly NodeProviderManager _provider;
    private readonly IDexProtocol[] _dexes;
    private readonly CryptoToken[] _startTokens;
    private readonly List<IDisposable> _dexesEventsSubscriptions;
    private readonly ConcurrentQueue<ArbitragePossibleOpportunity> _possibleOpportunities;
    private readonly ConcurrentQueue<ArbitrageOpportunityData> _arbitrages;
    private bool _init;
    private bool _running;

    public ArbitrageMev(
        ILogger<ArbitrageMev> logger,
        DatabaseManager db,
        TokensManager tokensManager,
        NodeProviderManager provider,
        IDexProtocol[] dexes,
        CryptoToken[] startTokens)
    {
        _logger = logger;
        _database = db;
        _tokensManager = tokensManager;
        _provider = provider;
        _dexes = dexes;
        _startTokens = startTokens;
        _dexesEventsSubscriptions = new List<IDisposable>();
        _possibleOpportunities = new ConcurrentQueue<ArbitragePossibleOpportunity>();
        _arbitrages = new ConcurrentQueue<ArbitrageOpportunityData>();
    }

    private void OnSwap(CryptoTokenSwapEvent swapEvent)
    {
        bool exists = _possibleOpportunities.Select(po => po)
            .Any(po =>
                (po.TokenA.Address == swapEvent.Pool.Token0.Address && po.TokenB.Address == swapEvent.Pool.Token1.Address)
                || (po.TokenA.Address == swapEvent.Pool.Token1.Address && po.TokenB.Address == swapEvent.Pool.Token0.Address)
            );
        if (exists)
        {
            return;
        }

        var opportunity = new ArbitragePossibleOpportunity()
        {
            Dex = swapEvent.Pool.Dex,
            TokenA = swapEvent.Pool.Token0,
            TokenB = swapEvent.Pool.Token1,
        };
        _possibleOpportunities.Enqueue(opportunity);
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

    private async Task CheckPossibleOpportunitiesAndEnqueueForProcessAsync(IStrategy strategy, ArbitragePossibleOpportunity opportunity)
    {
        List<ArbitrageOpportunityData>? arbitrages = await strategy.CheckAsync(_dexes, opportunity).ConfigureAwait(false);
        if (arbitrages is null)
        {
            return;
        }

        foreach (ArbitrageOpportunityData arbitrage in arbitrages)
        {
            _arbitrages.Enqueue(arbitrage);
        }
    }

    private async Task MonitorTokensForOpportunitiesAsync(IStrategy strategy)
    {
        foreach (CryptoToken startToken in _startTokens)
        {
            if (!_arbitrages.IsEmpty)
            {
                break;
            }

            bool exists = _possibleOpportunities.Select(po => po)
                .Any(po => po.TokenA == startToken || po.TokenB == startToken);
            if (exists)
            {
                continue;
            }

            var opportunity = new ArbitragePossibleOpportunity()
            {
                Dex = null,
                TokenA = startToken,
                TokenB = startToken
            };
            await CheckPossibleOpportunitiesAndEnqueueForProcessAsync(strategy, opportunity).ConfigureAwait(false);
            await Task.Delay(100).ConfigureAwait(false);
        }
    }

    private async Task ExecuteArbitrageAsync(ArbitrageOpportunityData arbitrage)
    {
        (string Transaction, decimal NetProfitInNativeToken)? execute = await arbitrage.Strategy.ExecuteAsync(arbitrage).ConfigureAwait(false);
        if (execute is null)
        {
            return;
        }

        _logger.LogInformation(
            "[Arbitrage] Profit: {NetProfitInNativeToken} Transaction: {Transaction}",
            execute.Value.NetProfitInNativeToken,
            execute.Value.Transaction
        );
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

    public async Task<bool> RunAsync(IStrategy strategy, CancellationToken cancellationToken = default)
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

        Task tk1 = Task.Run(async () =>
            {
                while (!cancellationToken.IsCancellationRequested && _running)
                {
                    await Task.Delay(100, cancellationToken).ConfigureAwait(false);

                    if (_possibleOpportunities.IsEmpty)
                    {
                        continue;
                    }

                    _possibleOpportunities.TryDequeue(out ArbitragePossibleOpportunity? opportunity);
                    if (opportunity is null)
                    {
                        continue;
                    }

                    await CheckPossibleOpportunitiesAndEnqueueForProcessAsync(strategy, opportunity).ConfigureAwait(false);
                }
            },
            cancellationToken
        );

        Task tk2 = Task.Run(async () =>
            {
                while (!cancellationToken.IsCancellationRequested && _running)
                {
                    await Task.Delay(100, cancellationToken).ConfigureAwait(false);

                    if (_arbitrages.IsEmpty)
                    {
                        continue;
                    }

                    _arbitrages.TryDequeue(out ArbitrageOpportunityData? arbitrage);
                    if (arbitrage is null)
                    {
                        continue;
                    }

                    await ExecuteArbitrageAsync(arbitrage).ConfigureAwait(false);
                }
            },
            cancellationToken
        );

        Task tk3 = Task.Run(async () =>
            {
                while (!cancellationToken.IsCancellationRequested && _running)
                {
                    await Task.Delay(100, cancellationToken).ConfigureAwait(false);

                    await MonitorTokensForOpportunitiesAsync(strategy).ConfigureAwait(false);
                }
            },
            cancellationToken
        );

        Task tk4 = Task.Run(async () =>
            {
                while (!cancellationToken.IsCancellationRequested && _running)
                {
                    await _dexes[0].Provider.UpdateGasPriceAsync().ConfigureAwait(false);

                    await Task.Delay(7_000, cancellationToken);
                }
            },
            cancellationToken
        );

        try
        {
            await tk1.ConfigureAwait(false);
            await tk2.ConfigureAwait(false);
            await tk3.ConfigureAwait(false);
            await tk4.ConfigureAwait(false);
        }
        catch (TaskCanceledException)
        {
            // Nothing to do
        }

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
