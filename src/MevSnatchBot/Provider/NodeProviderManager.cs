using System.Net.WebSockets;
using System.Numerics;
using MevSnatchBot.Network;
using Nethereum.Util;
using Nethereum.Web3;
using Nethereum.Web3.Accounts;

namespace MevSnatchBot.Provider
{
    public sealed class NodeProviderManager : IDisposable
    {
        private readonly object _lock;
        private readonly NodeProvider[] _providers;
        private int _curProviderIdx;

        public int ProvidersCount { get; }
        public CryptoNetwork Network { get; }
        public BigInteger GasPrice { get; private set; }

        public NodeProviderManager(Config config, string? walletPrivateKey)
        {
            _lock = new object();
            _providers = new NodeProvider[config.Settings.Providers.Length];
            _curProviderIdx = 0;

            ProvidersCount = _providers.Length;
            Network = Enum.Parse<CryptoNetwork>(config.Settings.Network);

            int idx = 0;
            foreach (ConfigProvider pInfo in config.Providers)
            {
                if (!Array.Exists(config.Settings.Providers, p => pInfo.Name == p))
                {
                    continue;
                }

                ConfigProviderNetwork pNetwork = pInfo.SupportedNetworks.First(p => p.Name == Network.ToString("G"));

                var providerNetwork = new ProviderNetwork()
                {
                    Network = Network,
                    SubDomain = pNetwork.SubDomain,
                    HttpApiKey = pNetwork.HttpApiKey,
                    WsApiKey = pNetwork.WsApiKey
                };

                _providers[idx] = walletPrivateKey is null
                    ? new NodeProvider(pInfo.Name, pInfo.Http, pInfo.Ws, providerNetwork)
                    : new NodeProvider(pInfo.Name, pInfo.Http, pInfo.Ws, new Account(walletPrivateKey), providerNetwork);
                ++idx;
            }
        }

        public bool IsConnected()
        {
            return Array.TrueForAll(_providers, p => p.WebSocketClient.WebSocketState == WebSocketState.Open);
        }

        public async Task<bool> StartAsync()
        {
            await Task.WhenAll(_providers.Select(p => p.StartAsync())).ConfigureAwait(false);

            bool isConnected = IsConnected();
            if (!isConnected)
            {
                return false;
            }

            await UpdateGasPriceAsync().ConfigureAwait(false);
            return true;
        }

        public NodeProvider GetNextProvider()
        {
            lock (_lock)
            {
                NodeProvider ret = _providers[_curProviderIdx];
                if (_curProviderIdx == _providers.Length - 1)
                {
                    _curProviderIdx = 0;
                }
                else
                {
                    _curProviderIdx++;
                }

                return ret;
            }
        }

        public async Task UpdateGasPriceAsync()
        {
            //GasPrice = Web3.Convert.ToWei(10, UnitConversion.EthUnit.Gwei);
            //return;
            NodeProvider p = GetNextProvider();
            BigInteger gasPrice = (await p.Web3Instance.Eth.GasPrice.SendRequestAsync().ConfigureAwait(false)).Value;

            // TODO: Depend on current network
            BigInteger minGasPrice = Web3.Convert.ToWei(30, UnitConversion.EthUnit.Gwei);
            GasPrice = gasPrice < minGasPrice ? minGasPrice : gasPrice;
        }

        public void Dispose()
        {
            foreach (NodeProvider provider in _providers)
            {
                provider.Dispose();
            }
        }
    }
}
