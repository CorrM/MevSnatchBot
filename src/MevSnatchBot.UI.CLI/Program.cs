using System.Diagnostics;
using MevSnatchBot.Database;
using MevSnatchBot.Dexes;
using MevSnatchBot.MEV.Arbitrage;
using MevSnatchBot.MEV.Arbitrage.Strategies;
using MevSnatchBot.Network;
using MevSnatchBot.Protocol.UniswapV2;
using MevSnatchBot.Provider;
using MevSnatchBot.Token;
using Microsoft.Extensions.Logging;
using Serilog;
using Serilog.Core;

namespace MevSnatchBot.UI.CLI
{
    internal static class Program
    {
        // TODO: If internet disconnected while app is running, it will crash.

        private static bool ValidateConfig(Config config, Logger logger)
        {
            if (!Array.TrueForAll(config.Settings.Providers, n => Array.Exists(config.Providers, p => n == p.Name)))
            {
                logger.Error("Provider not found in config");
                return false;
            }

            if (!Array.TrueForAll(config.Settings.Tokens, n => Array.Exists(config.Tokens, t => n == t.Symbol)))
            {
                logger.Error("Token not found in config");
                return false;
            }

            if (!Array.TrueForAll(config.Settings.StartTokens, n => Array.Exists(config.Tokens, t => n == t.Symbol)))
            {
                logger.Error("Token not found in config");
                return false;
            }

            if (!Array.Exists(config.Networks, n => n.Name == config.Settings.Network))
            {
                logger.Error("Network '{Network}' not found", config.Settings.Network);
                return false;
            }

            if (!Enum.TryParse(config.Settings.Network, out CryptoNetwork _))
            {
                logger.Error("Unknown network '{Network}'", config.Settings.Network);
                return false;
            }

            return true;
        }

        private static List<IDexProtocol> GetDexes(Config config, ILoggerFactory loggerFactory, NodeProviderManager nodeProviderManager)
        {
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
                    //dexProtocol = new UniswapV3DexProtocol(
                    //    loggerFactory.CreateLogger<UniswapV3DexProtocol>(),
                    //    configDex,
                    //    nodeProviderManager
                    //);
                    //break;

                    default:
                        throw new UnreachableException("Unknown dex protocol");
                }

                dexList.Add(dexProtocol);
            }

            return dexList;
        }

        private static async Task<bool> InitializeDexesAsync(
            Logger logger,
            DatabaseManager db,
            List<IDexProtocol> dexes,
            TokensManager tokensManager,
            CancellationToken cancellationToken)
        {
            foreach (IDexProtocol dex in dexes)
            {
                try
                {
                    if (!await dex.InitializeAsync(db, tokensManager).ConfigureAwait(false))
                    {
                        logger.Error("[{DexName,-15}] Failed to initialize", dex.Name);
                        return false;
                    }

                    logger.Information("[{DexName,-15}] Update pools", dex.Name);
                    await dex.UpdatePoolsAsync(cancellationToken).ConfigureAwait(false);
                }
                catch (Exception e)
                {
                    logger.Error(e, "{DexName,-15}: Error", dex.Name);
                    return false;
                }
            }

            return true;
        }

        private static (string[] Tokens, string[] StratTokens)? GetTokens(Config config, Logger logger)
        {
            var tokens = new string[config.Settings.Tokens.Length + config.Settings.StartTokens.Length];
            for (int i = 0; i < config.Settings.Tokens.Length; i++)
            {
                string tokenToUse = config.Settings.Tokens[i];

                ConfigToken? cfgToken = Array.Find(config.Tokens, t => t.Symbol == tokenToUse);
                if (cfgToken is null)
                {
                    logger.Error("Token '{Token}' not found", tokenToUse);
                    return null;
                }

                ConfigTokenNetwork? tokenNetwork = Array.Find(cfgToken.TokenNetwork, tn => tn.Network == config.Settings.Network);
                if (tokenNetwork is null)
                {
                    logger.Error(
                        "Token '{Token}' network '{Network}' not found",
                        tokenToUse,
                        config.Settings.Network
                    );
                    return null;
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
                    return null;
                }

                ConfigTokenNetwork? tokenNetwork = Array.Find(cfgToken.TokenNetwork, tn => tn.Network == config.Settings.Network);
                if (tokenNetwork is null)
                {
                    logger.Error(
                        "Token '{Token}' network '{Network}' not found",
                        tokenToUse,
                        config.Settings.Network
                    );
                    return null;
                }

                int idx = config.Settings.Tokens.Length + i;
                tokens[idx] = tokenNetwork.Address;
                startTokensAddresses[i] = tokenNetwork.Address;
            }

            return (tokens, startTokensAddresses);
        }

        private static async Task<int> Main(string[] args)
        {
            // HexBigInteger sendRequest = await provider.Web3Instance.Eth.GasPrice.SendRequestAsync();
            // decimal gasPriceInEth = Web3.Convert.FromWei(sendRequest, UnitConversion.EthUnit.Ether);

            if (args.Length == 0)
            {
                Console.WriteLine("Usage:");
                Console.WriteLine("  MevSnatchBot.UI.CLI.exe wallet_privateKey");
                return 0;
            }

            using var cancellationTokenSource = new CancellationTokenSource();
            await using Logger logger = new LoggerConfiguration()
                .WriteTo.Console()
#if DEBUG
                .MinimumLevel.Debug()
#endif
                .CreateLogger();
            using ILoggerFactory loggerFactory = new LoggerFactory().AddSerilog(logger);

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
            if (!ValidateConfig(config, logger))
            {
                return 1;
            }

            // Database
            using var db = new DatabaseManager(Path.Combine(Environment.CurrentDirectory, "cache.json"));
            db.Load();

            // Provider
            var provider = new NodeProviderManager(config, args[0]);
            logger.Information(
                "Connect to '{NetworkName}' network using '{ProviderCount}' providers",
                config.Settings.Network,
                provider.ProvidersCount
            );

            if (!await provider.StartAsync().ConfigureAwait(false))
            {
                logger.Error("Failed to start provider manager");
                return 1;
            }

            // Tokens
            (string[] Tokens, string[] StratTokens)? tokens = GetTokens(config, logger);
            if (tokens is null)
            {
                logger.Error("Failed to get tokens");
                return 1;
            }

            var tokensManager = new TokensManager(loggerFactory.CreateLogger<TokensManager>(), db, provider);
            if (!await tokensManager.InitializeAsync(tokens.Value.Tokens, config, cancellationTokenSource.Token).ConfigureAwait(false))
            {
                logger.Error("Failed to initialize tokens manager");
                return 1;
            }

            if (tokensManager.Tokens.Count == 0)
            {
                logger.Error("No tokens provided");
                return 1;
            }

            // Dexes
            List<IDexProtocol> dexList = GetDexes(config, loggerFactory, provider);
            if (dexList.Count == 0)
            {
                logger.Error("No dexes found for network '{Network}'", provider.Network);
                return 1;
            }

            logger.Information("Initializing {DexesCount} dexes", dexList.Count);
            if (!await InitializeDexesAsync(logger, db, dexList, tokensManager, cancellationTokenSource.Token).ConfigureAwait(false))
            {
                logger.Error("Failed to initialize dexes");
                return 1;
            }

            // Save database before start
            db.Save();

            // Arbitrage
            CryptoToken[] startTokens = tokens.Value.StratTokens.Select(t =>
                {
                    CryptoToken? token = tokensManager.GetByAddress(t);
                    if (token is null)
                    {
                        throw new Exception($"Token '{t}' not found");
                    }

                    return token;
                }
            ).ToArray();

            // TODO: Events will not work with fork network
            // 0x35571C8E26A3B9810190D602f8C29fcFcd90F5D0
            var solidityBridge = new SolidityBridge(provider, "0x0a5f918adaee440080859703615343c257c9115e");
            var strategy = new TriangularStrategy(
                loggerFactory.CreateLogger<MultiPathStrategyBase>(),
                provider,
                tokensManager,
                solidityBridge,
                startTokens,
                0.01m
            );

            await using var arbitrage = new ArbitrageMev(
                loggerFactory.CreateLogger<ArbitrageMev>(),
                provider,
                strategy,
                dexList.ToArray()
            );
            if (!await arbitrage.InitializeAsync(cancellationTokenSource.Token).ConfigureAwait(false))
            {
                logger.Error("Failed to initialize arbitrage manager");
                return 1;
            }

            if (!await arbitrage.StartAsync(cancellationTokenSource.Token).ConfigureAwait(false))
            {
                logger.Error("Failed to run arbitrage manager");
                return 1;
            }

            return 0;
        }
    }
}
