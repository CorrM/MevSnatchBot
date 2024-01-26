using System.Numerics;
using JetBrains.Annotations;
using MevSnatchBot.Contracts.BalancerFlashLoanRecipient.ContractDefinition;
using MevSnatchBot.Database;
using MevSnatchBot.Dexes;
using MevSnatchBot.Network;
using MevSnatchBot.Protocol.UniswapV2;
using MevSnatchBot.Token;
using Xunit.Abstractions;

namespace MevSnatchBot.MEV.Arbitrage.Tests;

class UniswapV2DexProtocolMock : DexProtocolBase<UniswapV2TokenPair>
{
    public UniswapV2DexProtocolMock() : base("UniswapV2", DexProtocolType.UniswapV2, null!)
    {
    }

    protected override Task<List<DexSubscription>> SubscribeToEventAsync()
    {
        throw new NotImplementedException();
    }

    protected override Task<List<UniswapV2TokenPair>> InitTokenPools(DatabaseManager db, TokensManager tokensManager, (CryptoToken, CryptoToken)[] pairs)
    {
        throw new NotImplementedException();
    }

    public override Task<(BigInteger Reserve0, BigInteger Reserve1)> GetReservesAsync(UniswapV2TokenPair pool)
    {
        throw new NotImplementedException();
    }

    public override Task<BigInteger> GetAmountsInAsync(BigInteger amount, CryptoToken tokenIn, CryptoToken tokenOut)
    {
        throw new NotImplementedException();
    }

    public override Task<BigInteger> GetAmountsOutAsync(BigInteger amountIn, CryptoToken tokenIn, CryptoToken tokenOut)
    {
        throw new NotImplementedException();
    }

    public override BigInteger GetAmountOutByCustomReserves(BigInteger amountIn, BigInteger reserveIn, BigInteger reserveOut)
    {
        throw new NotImplementedException();
    }

    public override DexProtocolFee GetSwapFee(UniswapV2TokenPair pool)
    {
        throw new NotImplementedException();
    }

    public override OneSwapInfo MakeSwapInfo(DexTokenPathItem[] path, BigInteger amountIn, BigInteger amountOut)
    {
        throw new NotImplementedException();
    }
}

[TestSubject(typeof(PoolPathFinder))]
public class PoolPathFinderTest
{
    private readonly ITestOutputHelper _testOutputHelper;

    public PoolPathFinderTest(ITestOutputHelper testOutputHelper)
    {
        _testOutputHelper = testOutputHelper;
    }

    [Fact]
    public void METHOD()
    {
        var dex = new UniswapV2DexProtocolMock();

        var tokenA = new CryptoToken()
        {
            Name = "TokenA",
            Symbol = "TA",
            Address = "0x1",
            Decimals = 18,
            Network = CryptoNetwork.Ethereum,
            TokenService = null
        };
        var tokenB = new CryptoToken
        {
            Name = "TokenB",
            Symbol = "TB",
            Address = "0x2",
            Decimals = 18,
            Network = CryptoNetwork.Ethereum,
            TokenService = null
        };
        var tokenC = new CryptoToken
        {
            Name = "TokenC",
            Symbol = "TC",
            Address = "0x3",
            Decimals = 18,
            Network = CryptoNetwork.Ethereum,
            TokenService = null
        };

        var tokenPools = new List<DexTokenPoolBase>
        {
            new UniswapV2TokenPair()
            {
                Token0 = tokenA,
                Token1 = tokenB,
                Dex = dex,
                Network = CryptoNetwork.Ethereum,
                ContractAddress = "0x1"
            },
            new UniswapV2TokenPair()
            {
                Token0 = tokenB,
                Token1 = tokenA,
                Dex = dex,
                Network = CryptoNetwork.Ethereum,
                ContractAddress = "0x2"
            },
            new UniswapV2TokenPair()
            {
                Token0 = tokenB,
                Token1 = tokenC,
                Dex = dex,
                Network = CryptoNetwork.Ethereum,
                ContractAddress = "0x3"
            },
            new UniswapV2TokenPair()
            {
                Token0 = tokenC,
                Token1 = tokenA,
                Dex = dex,
                Network = CryptoNetwork.Ethereum,
                ContractAddress = "0x4"
            }
        };

        var arbitrageFinder = new PoolPathFinder(tokenPools);
        List<DexTokenPathItem[]> arbitrageTrades = arbitrageFinder.GeneratePaths(tokenA, tokenA, 1);
        Assert.Equal(2, arbitrageTrades.Count);

        if (arbitrageTrades.Count > 0)
        {
            _testOutputHelper.WriteLine("Arbitrage Found!");
            foreach (DexTokenPathItem[] trades in arbitrageTrades)
            {
                _testOutputHelper.WriteLine(string.Join(" -> ", trades.Select(p => p.ToString())));
                _testOutputHelper.WriteLine("---------------");
            }
        }
        else
        {
            _testOutputHelper.WriteLine("No Arbitrage Found");
        }

        arbitrageTrades = arbitrageFinder.GeneratePaths(tokenA, tokenA, 2);
        Assert.Equal(6, arbitrageTrades.Count);
    }
}
