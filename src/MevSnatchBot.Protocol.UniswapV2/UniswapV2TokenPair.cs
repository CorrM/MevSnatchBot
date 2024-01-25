using MevSnatchBot.Database;
using MevSnatchBot.Dexes;
using MevSnatchBot.Network;
using MevSnatchBot.Token;
using Newtonsoft.Json.Linq;

namespace MevSnatchBot.Protocol.UniswapV2
{
    public sealed class UniswapV2TokenPair : DexTokenPoolBase
    {
        public static UniswapV2TokenPair FromJson(UniswapV2DexProtocol dex, CryptoNetwork network, CryptoToken tokenA, CryptoToken tokenB, JObject jObject)
        {
            string token0Address = jObject[CacheManagerConstants.POOL_TOKEN0_ADDRESS_KEY].Value<string>();
            string token1Address = jObject[CacheManagerConstants.POOL_TOKEN1_ADDRESS_KEY].Value<string>();

            CryptoToken token0 = tokenA.Address == token0Address ? tokenA : tokenB;
            CryptoToken token1 = tokenA.Address == token1Address ? tokenA : tokenB;

            if (token0 is null || token1 is null)
            {
                throw new InvalidOperationException("Failed to find token0 or token1");
            }

            return new UniswapV2TokenPair()
            {
                Dex = dex,
                Network = network,
                ContractAddress = jObject[CacheManagerConstants.POOL_ADDRESS_KEY].Value<string>(),
                Token0 = token0,
                Token1 = token1,
            };
        }
    }
}
