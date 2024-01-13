using System.Numerics;
using ArbitrageSniper.Contracts.BalancerFlashLoanRecipient.ContractDefinition;
using ArbitrageSniper.Dexes;
using ArbitrageSniper.Provider;
using Nethereum.ABI;
using Nethereum.Contracts;

namespace ArbitrageSniper.Tests;

public class SolidityBridgeTest
{
    private const string UNISWAP_V2_ROUTER = "0x1b02dA8Cb0d097eB8D57A175b88c7D8b47997506"; // SushiSwapV2 Polygon
    private const string UNISWAP_V3_ROUTER = "0xE592427A0AEce92De3Edee1F18E0157C05861564"; // UniswapV3 Polygon
    private const string POLYGON_TOKEN_USDT = "0xc2132D05D31c914a87C6611C10748AEb04B58e8F";
    private const string POLYGON_TOKEN_USDC = "0x2791Bca1f2de4661ED88A30C99A7a9449Aa84174";

    private readonly SolidityBridge _bridge;

    public SolidityBridgeTest()
    {
        var provider = new NodeProviderManager();
        _bridge = new SolidityBridge(provider);
    }

    [Fact]
    public async Task Test1()
    {
        var swaps = new OneSwapInfo[2];
        swaps[0] = new OneSwapInfo()
        {
            Protocol = (byte)DexProtocolType.UniswapV2,
            Router = UNISWAP_V2_ROUTER,
            TokenIn = POLYGON_TOKEN_USDT,
            TokenOut = POLYGON_TOKEN_USDC,
            AmountIn = 20 * BigInteger.Pow(10, 6),
            AmountOutMin = 19 * BigInteger.Pow(10, 6),
            Deadline = 0,
            Data = Array.Empty<byte>()
        };

        swaps[1] = new OneSwapInfo()
        {
            Protocol = (byte)DexProtocolType.UniswapV3,
            Router = UNISWAP_V3_ROUTER,
            TokenIn = POLYGON_TOKEN_USDC,
            TokenOut = POLYGON_TOKEN_USDT,
            AmountIn = 19 * BigInteger.Pow(10, 6),
            AmountOutMin = 18 * BigInteger.Pow(10, 6),
            Deadline = 0,
            Data = new ABIEncode().GetABIEncoded(new ABIValue("uint24", 100)) // Fee
        };

        var ex = await Assert.ThrowsAsync<SmartContractCustomErrorRevertException>(async () => { await _bridge.GetLoanThenSwapChainAsync(LoanProvider.Balancer, [..swaps]).ConfigureAwait(false); });

        Assert.True(ex.IsCustomErrorFor<InsufficientFundsToRepayLoanError>());
    }
}
