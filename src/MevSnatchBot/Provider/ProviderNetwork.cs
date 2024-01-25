using MevSnatchBot.Network;

namespace MevSnatchBot.Provider
{
    public sealed class ProviderNetwork
    {
        public required CryptoNetwork Network { get; init; }
        public required string SubDomain { get; init; }
        public required string HttpApiKey { get; init; }
        public required string WsApiKey { get; init; }
    }
}
