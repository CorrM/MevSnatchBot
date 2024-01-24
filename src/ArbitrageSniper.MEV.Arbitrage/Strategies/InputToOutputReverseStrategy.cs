/*
using System.Diagnostics;
using System.Numerics;
using ArbitrageSniper.Arbitrage;
using ArbitrageSniper.Contracts.BalancerFlashLoanRecipient.ContractDefinition;
using ArbitrageSniper.Dexes;
using ArbitrageSniper.Token;
using Microsoft.Extensions.Logging;

namespace ArbitrageSniper.MEV.Arbitrage.Strategies;

public enum LiquidityState
{
    Available,
    NoInput,
    NoOutput
}

/// <summary>
/// TokenA in -> TokenB out => TokenB in => TokenA out -> TokenA profit
/// </summary>
public sealed class InputToOutputReverseStrategy : StrategyBase
{
    private const decimal MAX_PRICE_IMPACT_PERCENT = 0.1m;

    private readonly ILogger<InputToOutputReverseStrategy> _logger;
    private readonly decimal _minProfitPercent;


    public InputToOutputReverseStrategy(ILogger<InputToOutputReverseStrategy> logger, TokensManager tokensManager, SolidityBridge bridge, double minProfitPercent)
        : base(logger, tokensManager, bridge)
    {
        if (minProfitPercent < 0.01)
        {
            throw new ArgumentException("Minimum profit rate must be greater than 0.01.", nameof(minProfitPercent));
        }

        _logger = logger;
        _minProfitPercent = (decimal)minProfitPercent;
    }

    private async Task<BigInteger> GetArbitrageInputCountAsync(ArbitrageOpportunityData data)
    {
        const string balancerV2Vault = "0xBA12222222228d8Ba445958a75a0704d566BF2C8";
        OneSwapInfo swapInfo = data.Swaps[0].Swap;

        CryptoToken inputToken = TokenManager.Tokens.First(t => t.Address == swapInfo.TokenIn);
        BigInteger maxVaultBalance = await inputToken.TokenService.BalanceOfQueryAsync(balancerV2Vault);

        // decimal priceImpact = await data.InputToTOutputDex.GetPriceImpactPercentageAsync(maxVaultBalance, data.Input, inToOutPool).ConfigureAwait(false);
        return swapInfo.AmountIn > maxVaultBalance ? 0 : swapInfo.AmountIn;
    }

    private async ValueTask<ArbitrageOpportunityData?> TradeCreator(List<CryptoToken> path, List<DexTokenPoolBase> route, CryptoToken outputToken)
    {
        CryptoToken inOutToken = path[0];
        CryptoToken midToken = path[1];

        DexTokenPoolBase dexAPool = route[0];
        DexTokenPoolBase dexBPool = route[1];

        decimal dexAReserve = inOutToken.ConvertToDecimals(dexAPool.Token0 == inOutToken ? dexAPool.Reserve0 : dexAPool.Reserve1);
        decimal dexBReserve = inOutToken.ConvertToDecimals(dexBPool.Token0 == inOutToken ? dexBPool.Reserve0 : dexBPool.Reserve1);
        if (dexAReserve < 1 || dexBReserve < 1)
        {
            return null;
        }

        decimal dexAFeePercent = dexAPool.Dex.GetSwapFeePercentage(inOutToken, midToken);
        decimal dexBFeePercent = dexBPool.Dex.GetSwapFeePercentage(inOutToken, midToken);

        decimal startTokenCount = CalcTradeVolume(dexAReserve,
            dexAFeePercent,
            dexBReserve,
            dexBFeePercent,
            MAX_PRICE_IMPACT_PERCENT
        );

        BigInteger startTokenAmount = inOutToken.ConvertToAmount(startTokenCount);
        if (startTokenAmount == 0)
        {
            // One of dexAPool or dexBPool is low liquidity pool
            return null;
        }

        BigInteger amountsOutB = await dexAPool.Dex.GetAmountsOutAsync(startTokenAmount, inOutToken, midToken).ConfigureAwait(false);
        if (amountsOutB == 0)
        {
            // Very low startTokenAmount
            return null;
        }

        BigInteger finalAmountOfTokenA = await dexBPool.Dex.GetAmountsOutAsync(amountsOutB, midToken, inOutToken).ConfigureAwait(false);
        if (finalAmountOfTokenA == 0)
        {
            return null;
        }

        decimal finalCountOfTokenA = inOutToken.ConvertToDecimals(finalAmountOfTokenA);
        if (startTokenCount > finalCountOfTokenA)
        {
            return null;
        }

        BigInteger gas = Math.Max(route.Count * 180_000, 550_000);
        // I know that the first time the gas is used, it is not cached and its zero but after first ExecuteAsync it is cached.
        (decimal profitInNative, decimal networkCostInNative) = await GetProfitAndNetworkCostInNaiveTokenAsync(
            dexAPool.Dex,
            gas,
            dexAPool.Dex.Provider.GasPrice,
            finalAmountOfTokenA - startTokenAmount,
            inOutToken
        ).ConfigureAwait(false);
        if (networkCostInNative >= profitInNative)
        {
            return null;
        }

        decimal profitPercentage = (profitInNative / (profitInNative + networkCostInNative)) * 100m;
        if (profitPercentage <= 0 || profitPercentage < _minProfitPercent)
        {
            return null;
        }

        decimal midTokenCount = midToken.ConvertToDecimals(amountsOutB);
        if (_logger.IsEnabled(LogLevel.Debug))
        {
            _logger.LogDebug(
                "Path: {Path}",
                string.Join(" -> ", path.Select(token => token.Symbol))
            );
            _logger.LogDebug(
                "Route: {Route}",
                string.Join(" -> ", route.Select(pool => $"({pool.Dex.Name}) {pool.Token0.Symbol}-{pool.Token1.Symbol}"))
            );
            _logger.LogDebug(
                "[Strategy] {ProfitPercent}% {BuyDex} (1 {TokenA} = {TokenBCount} {TokenB}) -> {SellDex} (1 {TokenBSymbol} = {TokenACount} {TokenASymbol})",
                Math.Round(profitPercentage, 3),
                dexAPool.Dex.Name,
                inOutToken.Symbol,
                midTokenCount / startTokenCount,
                midToken.Symbol,
                dexBPool.Dex.Name,
                midToken.Symbol,
                startTokenCount / midTokenCount,
                inOutToken.Symbol
            );
        }

        throw new NotImplementedException();
        //return new ArbitrageOpportunityData()
        //{
        //    Strategy = this,
        //    ProfitPercent = profitPercentage,
        //    Gas = CachedGas,
        //    GasPrice = dexAPool.Dex.Provider.GasPrice,
        //    AmountIn = startTokenCount,
        //    AmountOut = finalCountOfTokenA,
        //    AmountOutB = midTokenCount,
        //    InputToTOutputDex = dexAPool.Dex,
        //    OutputToInputDex = dexBPool.Dex,
        //    Input = inOutToken,
        //    Output = midToken,
        //};
    }


    public override async Task<List<ArbitrageOpportunityData>?> CheckAsync(
        IReadOnlyList<IDexProtocol> dexes,
        ArbitragePossibleOpportunity opportunity)
    {
        IDexProtocol[] dexToCheck = dexes /*.Where(d => opportunity.Dex != d)#1# // Don't exclude the opportunity dex
            // Check if the dex has the pair, that's important as the dex may not support the token pair, that will case GetAmountsOutAsync to throw
            .Where(d => d.GetPool(opportunity.TokenA, opportunity.TokenB) is not null)
            .ToArray();

        if (dexToCheck.Length == 0)
        {
            return null;
        }

        List<DexTokenPoolBase> pools = dexToCheck.SelectMany(d => d.Pools).ToList();
        var arbitrageFinder = new ArbitrageFinder(pools);
        var ret = new List<ArbitrageOpportunityData>();

        var sw = Stopwatch.StartNew();
        List<ArbitrageOpportunityData> trades1 = await arbitrageFinder.FindArbitrageAsync(
            opportunity.TokenA,
            opportunity.TokenA,
            TradeCreator,
            1
        ).ConfigureAwait(false);
        sw.Stop();

        ret.AddRange(trades1);
        _logger.LogInformation(
            "[Strategy] Found {Count} opportunities for {Token0Symbol} in {Time}ms",
            ret.Count,
            opportunity.TokenA.Symbol,
            sw.ElapsedMilliseconds
        );

        sw.Restart();
        List<ArbitrageOpportunityData> trades2 = await arbitrageFinder.FindArbitrageAsync(
            opportunity.TokenB,
            opportunity.TokenB,
            TradeCreator,
            1
        ).ConfigureAwait(false);
        sw.Stop();

        ret.AddRange(trades2);
        _logger.LogInformation(
            "[Strategy] Found {Count} opportunities for {Token1Symbol} in {Time}ms",
            ret.Count,
            opportunity.TokenB.Symbol,
            sw.ElapsedMilliseconds
        );

        if (ret.Count == 0)
        {
            return null;
        }

        ret.Sort((x, y) => y.ProfitPercent.CompareTo(x.ProfitPercent));
        return ret;
    }
}
*/


