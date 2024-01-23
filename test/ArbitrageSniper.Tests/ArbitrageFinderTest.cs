using ArbitrageSniper.Arbitrage;
using ArbitrageSniper.Dexes;
using ArbitrageSniper.Network;
using ArbitrageSniper.Protocol.UniswapV2;
using ArbitrageSniper.Token;
using JetBrains.Annotations;
using Xunit.Abstractions;

namespace ArbitrageSniper.Tests;

public class Trade
{
    public List<CryptoToken> Path { get; set; }
    public List<DexTokenPoolBase> Route { get; set; }
}

[TestSubject(typeof(ArbitrageFinder))]
public class ArbitrageFinderTest
{
    private readonly ITestOutputHelper _testOutputHelper;

    public ArbitrageFinderTest(ITestOutputHelper testOutputHelper)
    {
        _testOutputHelper = testOutputHelper;
    }

    [Fact]
    public async Task METHOD()
    {
        var tokenA = new CryptoToken
        {
            Name = "TokenA",
            Symbol = "TA",
            Address = "0x1",
            Decimals = 18,
            Network = CryptoNetwork.Arbitrum,
            TokenService = null
        };
        var tokenB = new CryptoToken
        {
            Name = "TokenB",
            Symbol = "TB",
            Address = "0x2",
            Decimals = 18,
            Network = CryptoNetwork.Arbitrum,
            TokenService = null
        };
        var tokenC = new CryptoToken
        {
            Name = "TokenC",
            Symbol = "TC",
            Address = "0x3",
            Decimals = 18,
            Network = CryptoNetwork.Arbitrum,
            TokenService = null
        };

        var tokenPools = new List<DexTokenPoolBase>
        {
            new UniswapV2TokenPair()
            {
                Token0 = tokenA,
                Token1 = tokenB,
                Dex = null,
                Network = CryptoNetwork.Arbitrum,
                ContractAddress = "0x1"
            },
            new UniswapV2TokenPair()
            {
                Token0 = tokenA,
                Token1 = tokenB,
                Dex = null,
                Network = CryptoNetwork.Arbitrum,
                ContractAddress = "0x2"
            },
            new UniswapV2TokenPair()
            {
                Token0 = tokenB,
                Token1 = tokenC,
                Dex = null,
                Network = CryptoNetwork.Arbitrum,
                ContractAddress = "0x3"
            },
            new UniswapV2TokenPair()
            {
                Token0 = tokenC,
                Token1 = tokenA,
                Dex = null,
                Network = CryptoNetwork.Arbitrum,
                ContractAddress = "0x4"
            }
        };

        CreateTradeDlg<Trade> tradeCreator = async (path, route) => new Trade()
        {
            Path = path,
            Route = route
        };

        var arbitrageFinder = new ArbitrageFinder(tokenPools);
        List<Trade> arbitrageTrades = await arbitrageFinder.FindArbitrageAsync(tokenA, tokenA, tradeCreator, 1);
        Assert.Equal(2, arbitrageTrades.Count);

        if (arbitrageTrades.Count > 0)
        {
            _testOutputHelper.WriteLine("Arbitrage Found!");
            foreach (Trade trade in arbitrageTrades)
            {
                _testOutputHelper.WriteLine("Path: " + string.Join(" -> ", trade.Path.Select(token => token.Name)));
                _testOutputHelper.WriteLine("Route: " + string.Join(" -> ", trade.Route.Select(pool => $"{pool.Token0.Name}-{pool.Token1.Name}({pool.ContractAddress})")));
                _testOutputHelper.WriteLine("---------------");
            }
        }
        else
        {
            _testOutputHelper.WriteLine("No Arbitrage Found");
        }

        arbitrageTrades = await arbitrageFinder.FindArbitrageAsync(tokenA, tokenA, tradeCreator, 2);
        Assert.Equal(6, arbitrageTrades.Count);
    }
}
