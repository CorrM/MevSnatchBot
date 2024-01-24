using System.Collections.Concurrent;
using ArbitrageSniper.Arbitrage;
using ArbitrageSniper.Cache;
using ArbitrageSniper.Dexes;
using ArbitrageSniper.Strategies;
using ArbitrageSniper.Token;
using Dasync.Collections;
using Microsoft.Extensions.Logging;

namespace ArbitrageSniper;

public sealed class ArbitrageManager : IAsyncDisposable
{
    private readonly ILogger _logger;
    private readonly DatabaseManager _database;
    private readonly TokensManager _tokensManager;
    private readonly IReadOnlyList<IDexProtocol> _dexes;
    private readonly List<IDisposable> _dexesEventsSubscriptions;
    private readonly ConcurrentQueue<ArbitragePossibleOpportunity> _possibleOpportunities;
    private readonly ConcurrentQueue<ArbitrageOpportunityData> _arbitrages;
    private bool _init;
    private bool _running;

    public ArbitrageManager(ILogger<ArbitrageManager> logger, DatabaseManager db, TokensManager tokensManager, IReadOnlyList<IDexProtocol> dexes)
    {
        _logger = logger;
        _database = db;
        _tokensManager = tokensManager;
        _dexes = dexes;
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

    private Task SubscribeToDexesEventsAsync()
    {
        foreach (IDexProtocol dex in _dexes)
        {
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
        foreach (CryptoToken startToken in _tokensManager.StartTokens)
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

    private async Task<bool> InitDexes(IReadOnlyList<CryptoToken> tokens, CancellationToken cancellationToken)
    {
        var result = new ConcurrentBag<bool>();
        await _dexes.ParallelForEachAsync(async dex =>
            {
                try
                {
                    if (!await dex.InitializeAsync(_database, tokens).ConfigureAwait(false))
                    {
                        _logger.LogError("[{DexName,-15}] Failed to initialize", dex.Name);
                        result.Add(false);
                        return;
                    }

                    _logger.LogInformation("[{DexName,-15}] Update pools", dex.Name);
                    await dex.UpdatePoolsAsync(cancellationToken).ConfigureAwait(false);

                    if (!await dex.StartAsync().ConfigureAwait(false))
                    {
                        _logger.LogError("[{DexName,-15}] Failed to start dex", dex.Name);
                        result.Add(false);
                        return;
                    }

                    result.Add(true);
                }
                catch (Exception e)
                {
                    _logger.LogError(e, "{DexName,-15}: Error", dex.Name);
                    result.Add(false);
                }
            },
            2,
            cancellationToken
        ).ConfigureAwait(false);

        return result.All(r => r);
    }

    public async Task<bool> InitializeAsync(CancellationToken cancellationToken = default)
    {
        if (_init)
        {
            throw new InvalidOperationException("Arbitrage manager is already initialized");
        }

        _init = true;

        if (_tokensManager.Tokens.Count == 0)
        {
            _logger.LogError("No tokens provided");
            return false;
        }

        _logger.LogInformation("Initializing {DexesCount} dexes", _dexes.Count);
        bool initDexes = await InitDexes(_tokensManager.Tokens, cancellationToken).ConfigureAwait(false);
        if (!initDexes)
        {
            return false;
        }

        _logger.LogInformation("Subscribing to dexes events");
        await SubscribeToDexesEventsAsync().ConfigureAwait(false);

        _database.Save();
        return true;
    }

    public async Task<bool> RunAsync(IStrategy strategy, CancellationToken cancellationToken = default)
    {
        if (!_init)
        {
            throw new InvalidOperationException("Arbitrage manager is not initialized");
        }

        if (_running)
        {
            throw new InvalidOperationException("Arbitrage manager is already running");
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
