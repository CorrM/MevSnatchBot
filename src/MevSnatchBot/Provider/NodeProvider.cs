using System.Diagnostics;
using System.Numerics;
using MevSnatchBot.Network;
using Nethereum.Hex.HexTypes;
using Nethereum.JsonRpc.WebSocketStreamingClient;
using Nethereum.RPC.Accounts;
using Nethereum.Web3;

namespace MevSnatchBot.Provider
{
    [DebuggerDisplay("{Name}")]
    public sealed class NodeProvider : IDisposable
    {
        public string Name { get; }
        public CryptoNetwork Network { get; }
        public Web3 Web3Instance { get; }
        public StreamingWebSocketClient WebSocketClient { get; }

        private NodeProvider(string name, string httpUrl, string wsUrl, ProviderNetwork networkInfo, IAccount? account)
        {
            string finalHttpUrl = httpUrl.Replace("{SUB_DOMAIN}", networkInfo.SubDomain)
                .Replace("{API_KEY}", networkInfo.HttpApiKey);

            string finalWsUrl = wsUrl.Replace("{SUB_DOMAIN}", networkInfo.SubDomain)
                .Replace("{API_KEY}", networkInfo.WsApiKey);

            Name = name;
            Network = networkInfo.Network;
            Web3Instance = account is null ? new Web3(finalHttpUrl) : new Web3(account, finalHttpUrl);
            WebSocketClient = new StreamingWebSocketClient(finalWsUrl);
        }

        public NodeProvider(string name, string httpUrl, string wsUrl, ProviderNetwork networkInfo)
            : this(name, httpUrl, wsUrl, networkInfo, null)
        {
        }

        public NodeProvider(string name, string httpUrl, string wsUrl, IAccount account, ProviderNetwork networkInfo)
            : this(name, httpUrl, wsUrl, networkInfo, account)
        {
        }

        public async Task<BigInteger> GetAccountBalanceAsync(string address)
        {
            HexBigInteger balance = await Web3Instance.Eth.GetBalance.SendRequestAsync(address);
            return balance.Value;
        }

        public async Task StartAsync()
        {
            await WebSocketClient.StartAsync();
        }

        public void Dispose()
        {
            // TODO: Issue https://github.com/Nethereum/Nethereum/issues/998, need 20seconds to close while eating CPU
            //WebSocketClient.Dispose();
        }
    }
}
