using MevSnatchBot.Dexes;
using MevSnatchBot.Network;
using MevSnatchBot.Token;
using Nethereum.Util;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace MevSnatchBot.Database
{
    public static class CacheManagerConstants
    {
        public const string TOKENS_KEY = "tokens";
        public const string TOKEN_ADDRESS_KEY = "address";
        public const string TOKEN_NAME_KEY = "name";
        public const string TOKEN_DECIMALS_KEY = "decimals";

        public const string DEXES_KEY = "dexes";
        public const string DEXES_POOLS_KEY = "pools";

        public const string POOL_ADDRESS_KEY = "address";
        public const string POOL_NETWORK_KEY = "network";
        public const string POOL_TOKEN0_SYMBOL_KEY = "token0Symbol";
        public const string POOL_TOKEN0_ADDRESS_KEY = "token0";
        public const string POOL_TOKEN1_SYMBOL_KEY = "token1Symbol";
        public const string POOL_TOKEN1_ADDRESS_KEY = "token1";
    }

    public sealed class DatabaseManager : IDisposable
    {
        private readonly object _lock;
        private readonly string _filePath;
        private JObject _cacheObject;

        public DatabaseManager(string filePath)
        {
            _lock = new object();
            _filePath = filePath;
            _cacheObject = new JObject()
            {
                { CacheManagerConstants.TOKENS_KEY, new JObject() },
                { CacheManagerConstants.DEXES_KEY, new JObject() }
            };
        }

        private JObject? GetTokenAllNetworks(string tokenName)
        {
            lock (_lock)
            {
                return (JObject?)((JObject)_cacheObject[CacheManagerConstants.TOKENS_KEY]).GetValue(tokenName);
            }
        }

        private JObject AddTokenAllNetworks(string tokenName)
        {
            lock (_lock)
            {
                JObject? tokenAllNetworks = GetTokenAllNetworks(tokenName);
                if (tokenAllNetworks is not null)
                {
                    return tokenAllNetworks;
                }

                var tokenAllNetworksBody = new JObject()
                {
                };
                ((JObject)_cacheObject[CacheManagerConstants.TOKENS_KEY]).Add(tokenName, tokenAllNetworksBody);

                return tokenAllNetworksBody;
            }
        }

        private JObject? GetTokenNetwork(string tokenName, CryptoNetwork network)
        {
            lock (_lock)
            {
                JObject? tokenAllNetworks = GetTokenAllNetworks(tokenName);
                return (JObject?)tokenAllNetworks?.GetValue(network.ToString("G"));
            }
        }

        private JObject AddTokenNetwork(string tokenName, CryptoNetwork network)
        {
            lock (_lock)
            {
                JObject tokenAllNetworks = AddTokenAllNetworks(tokenName);
                JObject? tokenNetwork = GetTokenNetwork(tokenName, network);
                if (tokenNetwork is not null)
                {
                    return tokenNetwork;
                }

                tokenNetwork = new JObject();
                tokenAllNetworks.Add(network.ToString("G"), tokenNetwork);
                return tokenNetwork;
            }
        }

        public JObject? GetDex(string dexName)
        {
            lock (_lock)
            {
                return ((JObject)_cacheObject[CacheManagerConstants.DEXES_KEY]).Property(dexName)?.Value as JObject;
            }
        }

        public JObject AddDex(IDexProtocol dex)
        {
            lock (_lock)
            {
                JObject? dexObj = GetDex(dex.Name);
                if (dexObj is not null)
                {
                    return dexObj;
                }

                var dexBody = new JObject()
                {
                    { CacheManagerConstants.DEXES_POOLS_KEY, new JArray() }
                };
                ((JObject)_cacheObject[CacheManagerConstants.DEXES_KEY]).Add(dex.Name, dexBody);

                return dexBody;
            }
        }

        public JObject? GetPool(string dexName, CryptoNetwork network, string tokenA, string tokenB)
        {
            lock (_lock)
            {
                JObject? dexBody = GetDex(dexName);
                if (dexBody is null)
                {
                    return null;
                }

                var pools = (JArray)dexBody.GetValue(CacheManagerConstants.DEXES_POOLS_KEY);
                return pools.Cast<JObject>().FirstOrDefault(j =>
                    {
                        if (j[CacheManagerConstants.POOL_NETWORK_KEY].Value<string>() != network.ToString("G"))
                        {
                            return false;
                        }

                        string t0 = j[CacheManagerConstants.POOL_TOKEN0_ADDRESS_KEY].Value<string>();
                        string t1 = j[CacheManagerConstants.POOL_TOKEN1_ADDRESS_KEY].Value<string>();

                        return (t0 == tokenA && t1 == tokenB) || (t0 == tokenB && t1 == tokenA);
                    }
                );
            }
        }

        public JObject AddPool(IDexProtocol dex, DexTokenPoolBase pool, Dictionary<string, string>? moreData)
        {
            lock (_lock)
            {
                JObject dexBody = GetDex(dex.Name) ?? AddDex(dex);
                var pools = (JArray)dexBody.GetValue(CacheManagerConstants.DEXES_POOLS_KEY);

                var jPool = new JObject()
                {
                    { CacheManagerConstants.POOL_ADDRESS_KEY, pool.ContractAddress },
                    { CacheManagerConstants.POOL_NETWORK_KEY, pool.Network.ToString("G") },
                    { CacheManagerConstants.POOL_TOKEN0_SYMBOL_KEY, pool.Token0.Symbol },
                    { CacheManagerConstants.POOL_TOKEN0_ADDRESS_KEY, pool.Token0.Address },
                    { CacheManagerConstants.POOL_TOKEN1_SYMBOL_KEY, pool.Token1.Symbol },
                    { CacheManagerConstants.POOL_TOKEN1_ADDRESS_KEY, pool.Token1.Address },
                };

                if (moreData is not null)
                {
                    foreach ((string key, string value) in moreData)
                    {
                        jPool.Add(key, value);
                    }
                }

                pools.Add(jPool);
                return jPool;
            }
        }

        public JObject AddNotfoundPool(IDexProtocol dex, CryptoNetwork network, CryptoToken tokenA, CryptoToken tokenB)
        {
            lock (_lock)
            {
                JObject dexBody = GetDex(dex.Name) ?? AddDex(dex);
                var pools = (JArray)dexBody.GetValue(CacheManagerConstants.DEXES_POOLS_KEY);

                var jPool = new JObject()
                {
                    { CacheManagerConstants.POOL_ADDRESS_KEY, AddressUtil.ZERO_ADDRESS },
                    { CacheManagerConstants.POOL_NETWORK_KEY, network.ToString("G") },
                    { CacheManagerConstants.POOL_TOKEN0_SYMBOL_KEY, tokenA.Symbol },
                    { CacheManagerConstants.POOL_TOKEN0_ADDRESS_KEY, tokenA.Address },
                    { CacheManagerConstants.POOL_TOKEN1_SYMBOL_KEY, tokenB.Symbol },
                    { CacheManagerConstants.POOL_TOKEN1_ADDRESS_KEY, tokenB.Address },
                };

                pools.Add(jPool);
                return jPool;
            }
        }

        public JObject? GetToken(string tokenSymbol, CryptoNetwork network)
        {
            lock (_lock)
            {
                JObject? tokenNetworks = GetTokenAllNetworks(tokenSymbol);
                return (JObject?)tokenNetworks?.GetValue(network.ToString("G"));
            }
        }

        public (string, JObject)? GetTokenByAddress(string tokenAddress, CryptoNetwork network)
        {
            lock (_lock)
            {
                foreach ((string tokenSymbol, JToken tokenValue) in (JObject)_cacheObject[CacheManagerConstants.TOKENS_KEY])
                {
                    foreach ((string? networkName, JToken? tokenNetwork) in (JObject)tokenValue)
                    {
                        if (networkName != network.ToString("G") || tokenNetwork is null)
                        {
                            continue;
                        }

                        if (((JObject)tokenNetwork).GetValue(CacheManagerConstants.TOKEN_ADDRESS_KEY).Value<string>() != tokenAddress)
                        {
                            continue;
                        }

                        return (tokenSymbol, (JObject)tokenNetwork);
                    }
                }

                return null;
            }
        }

        public JObject AddToken(CryptoToken token)
        {
            lock (_lock)
            {
                JObject tokenNetwork = AddTokenNetwork(token.Symbol, token.Network);
                tokenNetwork.Add(CacheManagerConstants.TOKEN_ADDRESS_KEY, token.Address);
                tokenNetwork.Add(CacheManagerConstants.TOKEN_NAME_KEY, token.Name);
                tokenNetwork.Add(CacheManagerConstants.TOKEN_DECIMALS_KEY, token.Decimals);

                return tokenNetwork;
            }
        }

        public void Save()
        {
            File.WriteAllText(_filePath, JsonConvert.SerializeObject(_cacheObject, Formatting.Indented));
        }

        public void Load()
        {
            if (!File.Exists(_filePath))
            {
                throw new FileNotFoundException(_filePath);
            }

            string readAllText = File.ReadAllText(_filePath);
            if (string.IsNullOrWhiteSpace(readAllText))
            {
                return;
            }

            _cacheObject = JObject.Parse(readAllText);
        }

        public void Dispose()
        {
            Save();
        }
    }
}
