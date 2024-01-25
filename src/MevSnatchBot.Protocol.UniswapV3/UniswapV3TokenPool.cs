using MevSnatchBot.Dexes;
using MevSnatchBot.Network;
using MevSnatchBot.Token;
using Newtonsoft.Json.Linq;

namespace MevSnatchBot.Protocol.UniswapV3
{
    public sealed class UniswapV3TokenPool : DexTokenPoolBase
    {
        public required decimal FeePercentage { get; init; }
        public required uint FeeInHundredthsOfBip { get; init; }

        public static UniswapV3TokenPool FromJson(UniswapV3DexProtocol dex, CryptoNetwork network, CryptoToken tokenA, CryptoToken tokenB, JObject jObject)
        {
            string token0Address = jObject[CacheManagerConstants.POOL_TOKEN0_ADDRESS_KEY].Value<string>();
            string token1Address = jObject[CacheManagerConstants.POOL_TOKEN1_ADDRESS_KEY].Value<string>();

            CryptoToken token0 = tokenA.Address == token0Address ? tokenA : tokenB;
            CryptoToken token1 = tokenA.Address == token1Address ? tokenA : tokenB;

            if (token0 is null || token1 is null)
            {
                throw new InvalidOperationException("Failed to find token0 or token1");
            }

            return new UniswapV3TokenPool()
            {
                Dex = dex,
                Network = network,
                ContractAddress = jObject[CacheManagerConstants.POOL_ADDRESS_KEY].Value<string>(),
                Token0 = token0,
                Token1 = token1,
                FeePercentage = jObject["feePercentage"].Value<decimal>(),
                FeeInHundredthsOfBip = jObject["feeInHundredthsOfBip"].Value<uint>()
            };
        }
    }
}
