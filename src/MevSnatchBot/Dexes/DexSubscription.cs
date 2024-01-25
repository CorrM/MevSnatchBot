using Nethereum.RPC.Eth.DTOs;
using Nethereum.RPC.Reactive.RpcStreaming;

namespace MevSnatchBot.Dexes
{
    public sealed class DexSubscription
    {
        public required string Id { get; set; }
        public required DexTokenPoolBase Pool { get; init; }
        public required RpcStreamingSubscriptionObservableHandler<FilterLog> Subscription { get; init; }
    }
}
