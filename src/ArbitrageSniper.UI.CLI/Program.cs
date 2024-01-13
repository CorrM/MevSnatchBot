using System.Diagnostics;
using ArbitrageSniper.Cache;
using ArbitrageSniper.Dexes;
using ArbitrageSniper.Network;
using ArbitrageSniper.Protocol.UniswapV2;
using ArbitrageSniper.Protocol.UniswapV3;
using ArbitrageSniper.Provider;
using ArbitrageSniper.Strategies;
using ArbitrageSniper.Token;
using Microsoft.Extensions.Logging;
using Serilog;
using Serilog.Core;

namespace ArbitrageSniper.UI.CLI;

internal static class Program
{
    // TODO: If internet disconnected while app is running, it will crash.

    private static async Task<int> Main(string[] args)
    {
        // HexBigInteger sendRequest = await provider.Web3Instance.Eth.GasPrice.SendRequestAsync();
        // decimal gasPriceInEth = Web3.Convert.FromWei(sendRequest, UnitConversion.EthUnit.Ether);

        if (args.Length == 0)
        {
            Console.WriteLine("Usage:");
            Console.WriteLine("  ArbitrageSniper.UI.CLI.exe wallet privateKey");
            return 0;
        }
        
        using var cancellationTokenSource = new CancellationTokenSource();
        await using Logger logger = new LoggerConfiguration()
            .WriteTo.Console()
#if DEBUG
            .MinimumLevel.Debug()
#endif
            .CreateLogger();

        Console.CancelKeyPress += (_, _) =>
        {
            // ReSharper disable once AccessToDisposedClosure
            logger.Warning("Cancel requested. Closing...");

            // ReSharper disable once AccessToDisposedClosure
            cancellationTokenSource.Cancel();
        };

        // Configuration
        logger.Information("Read configuration");
        var config = Config.Instance;

        if (!Array.TrueForAll(config.Settings.Providers, n => Array.Exists(config.Providers, p => n == p.Name)))
        {
            logger.Error("Provider not found in config");
            return 1;
        }

        if (!Array.TrueForAll(config.Settings.Tokens, n => Array.Exists(config.Tokens, t => n == t.Symbol)))
        {
            logger.Error("Token not found in config");
            return 1;
        }

        if (!Array.TrueForAll(config.Settings.StartTokens, n => Array.Exists(config.Tokens, t => n == t.Symbol)))
        {
            logger.Error("Token not found in config");
            return 1;
        }

        if (!Array.Exists(config.Networks, n => n.Name == config.Settings.Network))
        {
            logger.Error("Network '{Network}' not found", config.Settings.Network);
            return 1;
        }

        if (!Enum.TryParse(config.Settings.Network, out CryptoNetwork _))
        {
            logger.Error("Unknown network '{Network}'", config.Settings.Network);
            return 1;
        }

        var tokens = new string[config.Settings.Tokens.Length + config.Settings.StartTokens.Length];
        for (int i = 0; i < config.Settings.Tokens.Length; i++)
        {
            string tokenToUse = config.Settings.Tokens[i];

            ConfigToken? cfgToken = Array.Find(config.Tokens, t => t.Symbol == tokenToUse);
            if (cfgToken is null)
            {
                logger.Error("Token '{Token}' not found", tokenToUse);
                return 1;
            }

            ConfigTokenNetwork? tokenNetwork = Array.Find(cfgToken.TokenNetwork, tn => tn.Network == config.Settings.Network);
            if (tokenNetwork is null)
            {
                logger.Error(
                    "Token '{Token}' network '{Network}' not found",
                    tokenToUse,
                    config.Settings.Network
                );
                return 1;
            }

            tokens[i] = tokenNetwork.Address;
        }

        var startTokensAddresses = new string[config.Settings.StartTokens.Length];
        for (int i = 0; i < config.Settings.StartTokens.Length; i++)
        {
            string tokenToUse = config.Settings.StartTokens[i];

            ConfigToken? cfgToken = Array.Find(config.Tokens, t => t.Symbol == tokenToUse);
            if (cfgToken is null)
            {
                logger.Error("Token '{Token}' not found", tokenToUse);
                return 1;
            }

            ConfigTokenNetwork? tokenNetwork = Array.Find(cfgToken.TokenNetwork, tn => tn.Network == config.Settings.Network);
            if (tokenNetwork is null)
            {
                logger.Error(
                    "Token '{Token}' network '{Network}' not found",
                    tokenToUse,
                    config.Settings.Network
                );
                return 1;
            }

            int idx = config.Settings.Tokens.Length + i;
            tokens[idx] = tokenNetwork.Address;
            startTokensAddresses[i] = tokenNetwork.Address;
        }

        var nodeProviderManager = new NodeProviderManager(config, args[0]);

        logger.Information(
            "Connect to '{NetworkName}' network using '{ProviderCount}' providers",
            config.Settings.Network,
            nodeProviderManager.ProvidersCount
        );

        if (!await nodeProviderManager.StartAsync().ConfigureAwait(false))
        {
            logger.Error("Failed to start provider manager");
            return 1;
        }

        using ILoggerFactory loggerFactory = new LoggerFactory().AddSerilog(logger);

        // Dexes
        var dexList = new List<IDexProtocol>();
        foreach (ConfigDex configDex in config.Dexes)
        {
            if (!Array.Exists(configDex.Networks, n => n.Name == config.Settings.Network))
            {
                continue;
            }

            var dexProtocolType = Enum.Parse<DexProtocolType>(configDex.Protocol);

            IDexProtocol dexProtocol;
            switch (dexProtocolType)
            {
                case DexProtocolType.UniswapV2:
                    if (configDex.FeesPercentage == 0.0m)
                    {
                        throw new InvalidOperationException("Fees percentage cannot be zero for UniswapV2 protocol");
                    }

                    dexProtocol = new UniswapV2DexProtocol(
                        loggerFactory.CreateLogger<UniswapV2DexProtocol>(),
                        configDex,
                        nodeProviderManager,
                        configDex.FeesPercentage
                    );
                    break;

                case DexProtocolType.UniswapV3:
                    dexProtocol = new UniswapV3DexProtocol(
                        loggerFactory.CreateLogger<UniswapV3DexProtocol>(),
                        configDex,
                        nodeProviderManager
                    );
                    break;

                default:
                    throw new UnreachableException("Unknown dex protocol");
            }

            dexList.Add(dexProtocol);
        }

        if (dexList.Count == 0)
        {
            logger.Error("No dexes found for network '{Network}'", nodeProviderManager.Network);
            return 1;
        }

        using var cache = new CacheManager(Path.Combine(Environment.CurrentDirectory, "cache.json"));
        cache.Load();

        /*
        cache.AddToken(new CryptoToken()
        {
            Address = "0x01",
            Decimals = 18,
            Name = "Token0",
            Network = provider.Network,
            Symbol = "Token0",
            TokenService = null!
        });

        cache.AddDex(dexList[0]);
        cache.GetDex(dexList[0].Name);

        var gg = new UniswapV2TokenPair()
        {
            Dex = dexList[0],
            Network = provider.Network,
            ContractAddress = "0x00",
            Token0 = new CryptoToken()
            {
                Address = "0x01",
                Decimals = 18,
                Name = "Token0",
                Network = provider.Network,
                Symbol = "Token0",
            },
            Token1 = new CryptoToken()
            {
                Address = "0x02",
                Decimals = 18,
                Name = "Token1",
                Network = provider.Network,
                Symbol = "Token1",
            }
        };
        cache.AddPool(dexList[0], gg, null);
        JObject? jObject = cache.GetPool(dexList[0].Name, provider.Network, "0x02", "0x01");
        */

        var tokensManager = new TokensManager(loggerFactory.CreateLogger<TokensManager>(), cache, nodeProviderManager);
        if (!await tokensManager.InitializeAsync(tokens, startTokensAddresses, cancellationTokenSource.Token).ConfigureAwait(false))
        {
            logger.Error("Failed to initialize tokens manager");
            return 1;
        }

        await using var arbitrage = new ArbitrageManager(loggerFactory.CreateLogger<ArbitrageManager>(), cache, tokensManager, dexList.ToArray());
        if (!await arbitrage.InitializeAsync(cancellationTokenSource.Token).ConfigureAwait(false))
        {
            logger.Error("Failed to initialize arbitrage manager");
            return 1;
        }

        // => TEST
        /*
        CryptoToken matic = arbitrage.GetTokens().First(t => t.Symbol == "USDC");
        CryptoToken link = arbitrage.GetTokens().First(t => t.Symbol == "USDT");

        IDex dex = dexList.First(d => d.Name == "UniswapV3");
        DexTokenPool? dexTokenPool = dex.GetTokenPair(matic, link);
        decimal priceImpact = await dex
            .GetPriceImpactPercentageAsync(100m, matic, dexTokenPool!).ConfigureAwait(false);

        BigInteger maxAmount = await dex
            .GetMaxAmountOfPriceImpactPercentageAsync(priceImpact, matic, dexTokenPool!).ConfigureAwait(false);

        decimal convertToDecimals = matic.ConvertToDecimals(maxAmount);
        */
        // => TEST

        // TODO: Events will not work with fork network
        // 0x35571C8E26A3B9810190D602f8C29fcFcd90F5D0
        var solidityBridge = new SolidityBridge(nodeProviderManager, "0x0a5f918adaee440080859703615343c257c9115e");

        //var strategy = new InputToOutputReverseStrategy(
        //    loggerFactory.CreateLogger<InputToOutputReverseStrategy>(),
        //    tokensManager,
        //    solidityBridge,
        //    0.01
        //);

        var strategy = new TriangularStrategy(loggerFactory.CreateLogger<MultiPathStrategyBase>(), tokensManager, solidityBridge, 0.01m);
        if (!await arbitrage.RunAsync(strategy, cancellationTokenSource.Token).ConfigureAwait(false))
        {
            logger.Error("Failed to run arbitrage manager");
            return 1;
        }

        return 0;
    }
}
