using System.Diagnostics;
using ArbitrageSniper.Network;
using Nethereum.Hex.HexTypes;
using Nethereum.JsonRpc.WebSocketStreamingClient;
using Nethereum.RPC.Accounts;
using Nethereum.Web3;

namespace ArbitrageSniper.Provider;

[DebuggerDisplay("{Name}")]
public sealed class NodeProvider : IDisposable
{
    public string Name { get; }
    public CryptoNetwork Network { get; }
    public Web3 Web3Instance { get; }
    public StreamingWebSocketClient WebSocketClient { get; }

    private NodeProvider(string name, string httpUrl, string wsUrl, ProviderNetwork networkInfo, IAccount? account)
    {
        httpUrl = httpUrl.Replace("{SUB_DOMAIN}", networkInfo.SubDomain)
            .Replace("{API_KEY}", networkInfo.HttpApiKey);

        wsUrl = wsUrl.Replace("{SUB_DOMAIN}", networkInfo.SubDomain)
            .Replace("{API_KEY}", networkInfo.WsApiKey);

        Name = name;
        Network = networkInfo.Network;
        Web3Instance = account is null ? new Web3(httpUrl) : new Web3(account, httpUrl);
        WebSocketClient = new StreamingWebSocketClient(wsUrl);
    }

    public NodeProvider(string name, string httpUrl, string wsUrl, ProviderNetwork networkInfo)
        : this(name, httpUrl, wsUrl, networkInfo, null)
    {
    }

    public NodeProvider(string name, string httpUrl, string wsUrl, IAccount account, ProviderNetwork networkInfo)
        : this(name, httpUrl, wsUrl, networkInfo, account)
    {
    }

    /// <summary>
    /// Retrieves the account balance for a given Ethereum address asynchronously.
    /// </summary>
    /// <param name="address">The Ethereum address for which to retrieve the balance.</param>
    /// <returns>A tuple containing the balance in Wei and the balance in Ether.</returns>
    /// <remarks>
    /// The balance in Wei is of type decimal, while the balance in Ether is also of type decimal.
    /// </remarks>
    public async Task<(decimal, decimal)> GetAccountBalanceAsync(string address)
    {
        HexBigInteger balance = await Web3Instance.Eth.GetBalance.SendRequestAsync(address);
        decimal etherAmount = Web3.Convert.FromWei(balance.Value);

        return ((decimal)balance.Value, etherAmount);
    }

    public async Task StartAsync()
    {
        await WebSocketClient.StartAsync();
    }

    private void Dispose(bool disposing)
    {
        if (disposing)
        {
            // TODO: Issue https://github.com/Nethereum/Nethereum/issues/998, need 20seconds to close while eating CPU
            //WebSocketClient.Dispose();
        }
    }

    public void Dispose()
    {
        Dispose(true);
    }
}
