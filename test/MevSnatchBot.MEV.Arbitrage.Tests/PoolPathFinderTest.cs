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
    private readonly List<DexTokenPoolBase> _tokenPools;
    private readonly CryptoToken _tokenA;
    private readonly CryptoToken _tokenB;
    private readonly CryptoToken _tokenC;

    public PoolPathFinderTest(ITestOutputHelper testOutputHelper)
    {
        _testOutputHelper = testOutputHelper;

        var dex = new UniswapV2DexProtocolMock();
        _tokenA = new CryptoToken()
        {
            Name = "TokenA",
            Symbol = "TA",
            Address = "0x1",
            Decimals = 18,
            Network = CryptoNetwork.Ethereum,
            TokenService = null
        };

        _tokenB = new CryptoToken
        {
            Name = "TokenB",
            Symbol = "TB",
            Address = "0x2",
            Decimals = 18,
            Network = CryptoNetwork.Ethereum,
            TokenService = null
        };
        _tokenC = new CryptoToken
        {
            Name = "TokenC",
            Symbol = "TC",
            Address = "0x3",
            Decimals = 18,
            Network = CryptoNetwork.Ethereum,
            TokenService = null
        };

        _tokenPools = new List<DexTokenPoolBase>
        {
            new UniswapV2TokenPair()
            {
                Token0 = _tokenA,
                Token1 = _tokenB,
                Dex = dex,
                Network = CryptoNetwork.Ethereum,
                ContractAddress = "0x1"
            },
            new UniswapV2TokenPair()
            {
                Token0 = _tokenB,
                Token1 = _tokenA,
                Dex = dex,
                Network = CryptoNetwork.Ethereum,
                ContractAddress = "0x2"
            },
            new UniswapV2TokenPair()
            {
                Token0 = _tokenB,
                Token1 = _tokenC,
                Dex = dex,
                Network = CryptoNetwork.Ethereum,
                ContractAddress = "0x3"
            },
            new UniswapV2TokenPair()
            {
                Token0 = _tokenC,
                Token1 = _tokenA,
                Dex = dex,
                Network = CryptoNetwork.Ethereum,
                ContractAddress = "0x4"
            }
        };
    }

    [Fact]
    public void METHOD()
    {
        var poolPathFinder = new PoolPathFinder(_tokenPools);
        List<DexTokenPathItem[]> arbitrageTrades = poolPathFinder.GenerateRoute(_tokenA, _tokenA, 1);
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

        arbitrageTrades = poolPathFinder.GenerateRoute(_tokenA, _tokenA, 2);
        Assert.Equal(6, arbitrageTrades.Count);
    }
}
