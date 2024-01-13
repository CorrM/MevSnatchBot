using System.Numerics;
using ArbitrageSniper.Cache;
using ArbitrageSniper.Contracts.BalancerFlashLoanRecipient.ContractDefinition;
using ArbitrageSniper.Network;
using ArbitrageSniper.Provider;
using ArbitrageSniper.Token;

namespace ArbitrageSniper.Dexes;

public interface IDexProtocol
{
    string Name { get; }
    CryptoNetwork[] SupportedNetworks { get; }
    DexProtocolType ProtocolType { get; }
    NodeProviderManager Provider { get; }
    IReadOnlyList<DexTokenPoolBase> TokenPools { get; }

    Task<(BigInteger Reserve0, BigInteger Reserve1)> GetReservesAsync(DexTokenPoolBase pool);

    /// <summary>
    /// Get the amount of <paramref name="tokenOut"/> you have to pay to get the given <paramref name="amount"/> of <paramref name="tokenIn"/>
    /// After calculating the fees
    /// </summary>
    /// <param name="amount">Amount of <paramref name="tokenIn"/></param>
    /// <param name="tokenIn">Token to receive</param>
    /// <param name="tokenOut">Token to pay with</param>
    /// <returns>Amount of <paramref name="tokenOut"/> you have to pay</returns>
    /// <remarks>
    /// Use it when you know the amount of <paramref name="tokenIn"/> you want to receive.
    /// </remarks>
    Task<BigInteger> GetAmountsInAsync(BigInteger amount, CryptoToken tokenIn, CryptoToken tokenOut);

    /// <summary>
    /// Get the amount of <paramref name="tokenOut"/> you will get for the given <paramref name="amountIn"/> of <paramref name="tokenIn"/>
    /// After calculating the fees
    /// </summary>
    /// <param name="amountIn">Amount of <paramref name="tokenIn"/></param>
    /// <param name="tokenIn">Token to pay with</param>
    /// <param name="tokenOut">Token to receive</param>
    /// <returns>Amount of <paramref name="tokenOut"/> you will get</returns>
    /// <remarks>
    /// Use it when you know the amount of <paramref name="tokenIn"/> you want to pay.
    /// </remarks>
    Task<BigInteger> GetAmountsOutAsync(BigInteger amountIn, CryptoToken tokenIn, CryptoToken tokenOut);

    /// <summary>
    /// Get the amount of <paramref name="reserveIn"/> you will get for the given <paramref name="amountIn"/> of <paramref name="reserveOut"/>
    /// After calculating the fees
    /// </summary>
    /// <param name="amountIn"></param>
    /// <param name="reserveIn"></param>
    /// <param name="reserveOut"></param>
    /// <returns></returns>
    BigInteger GetAmountOutByCustomReserves(BigInteger amountIn, BigInteger reserveIn, BigInteger reserveOut);

    /// <summary>
    /// Get price impact percentage
    /// </summary>
    /// <param name="amount">Amount you will add to the pool</param>
    /// <param name="tokenIn">Token you will add</param>
    /// <param name="pool">Pool where you will add</param>
    /// <returns>Price impact</returns>
    Task<decimal> GetPriceImpactPercentageAsync(BigInteger amount, CryptoToken tokenIn, DexTokenPoolBase pool);

    /// <summary>
    /// Get price impact percentage
    /// </summary>
    /// <param name="count">Count you will add to the pool</param>
    /// <param name="tokenIn">Token you will add</param>
    /// <param name="pool">Pool where you will add</param>
    /// <returns>Price impact</returns>
    Task<decimal> GetPriceImpactPercentageAsync(decimal count, CryptoToken tokenIn, DexTokenPoolBase pool);

    Task<BigInteger> GetMaxAmountOfPriceImpactPercentageAsync(decimal priceImpact, CryptoToken tokenIn, DexTokenPoolBase pool);

    /// <summary>
    /// Gets swap fee percentage for given <paramref name="tokenA"/> and <paramref name="tokenB"/> pair/pool
    /// </summary>
    /// <returns>Swap fee percentage</returns>
    decimal GetSwapFeePercentage(CryptoToken tokenA, CryptoToken tokenB);

    /// <summary>
    /// Gets swap fee denominator and numerator for given pool
    /// </summary>
    /// <returns>Swap fee denominator and numerator</returns>
    (int Numerator, int Denominator) GetSwapFeeNumeratorAndDenominator(DexTokenPoolBase pool);

    /// <summary>
    /// Gets swap fee in hundredths of bip for given <paramref name="tokenA"/> and <paramref name="tokenB"/> pair/pool
    /// </summary>
    /// <returns>Swap fee in hundredths of bip</returns>
    uint GetSwapFeeInHundredthsOfBip(CryptoToken tokenA, CryptoToken tokenB);

    decimal CalculateSwapFees(decimal count, CryptoToken amountToken, CryptoToken tokenToGetPairOrPool);

    BigInteger CalculateSwapFees(BigInteger amount, CryptoToken amountToken, CryptoToken tokenToGetPairOrPool);

    OneSwapInfo MakeSwapInfo(IReadOnlyList<DexTokenPathItem> path, BigInteger amountIn, BigInteger amountOut);

    Task<bool> InitializeAsync(CacheManager cache, IReadOnlyList<CryptoToken> tokens);

    Task<bool> StartAsync();

    Task UpdatePoolsAsync(CancellationToken cancellationToken = default);

    /// <summary>
    /// Gets token pair/pool
    /// </summary>
    /// <returns>Token pair/pool if found. Otherwise null</returns>
    DexTokenPoolBase? GetTokenPool(string pairTokenContract);

    /// <summary>
    /// Gets token pair/pool
    /// </summary>
    /// <returns>Token pair/pool if found. Otherwise null</returns>
    DexTokenPoolBase? GetTokenPool(CryptoToken tokenA, CryptoToken tokenB);

    IObservable<CryptoTokenSwapEvent> GetOnSwapObservable();

    ValueTask DisposeAsync();
}
