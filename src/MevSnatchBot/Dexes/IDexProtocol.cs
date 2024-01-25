using System.Numerics;
using MevSnatchBot.Contracts.BalancerFlashLoanRecipient.ContractDefinition;
using MevSnatchBot.Database;
using MevSnatchBot.Token;

namespace MevSnatchBot.Dexes
{
    public interface IDexProtocol : IAsyncDisposable
    {
        string Name { get; }
        DexProtocolType Protocol { get; }
        IReadOnlyList<DexTokenPoolBase> Pools { get; }

        /// <summary>
        /// Initialize the protocol
        /// </summary>
        /// <param name="db">the database manager</param>
        /// <param name="tokensManager">the tokens manager</param>
        /// <returns>true if the protocol was initialized</returns>
        Task<bool> InitializeAsync(DatabaseManager db, TokensManager tokensManager);

        /// <summary>
        /// Retrieves the token pool for the given pair of crypto tokens.
        /// </summary>
        /// <param name="tokenA">The first crypto token.</param>
        /// <param name="tokenB">The second crypto token.</param>
        /// <returns>Token pair/pool if found. Otherwise null</returns>
        DexTokenPoolBase? GetPool(CryptoToken tokenA, CryptoToken tokenB);

        /// <summary>
        /// Retrieves the token pool for the given pair of crypto tokens.
        /// </summary>
        /// <param name="pool">The pool whose reserves are to be retrieved</param>
        /// <returns>Reserves of the pool</returns>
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
        /// Gets swap fee for given pool
        /// </summary>
        /// <param name="pool">The pool for which to retrieve the swap fee.</param>
        /// <returns>The swap fee for the given `pool`.</returns>
        DexProtocolFee GetSwapFee(DexTokenPoolBase pool);

        /// <summary>
        /// Updates the pools
        /// </summary>
        /// <param name="cancellationToken">Cancellation token</param>
        Task UpdatePoolsAsync(CancellationToken cancellationToken = default);

        OneSwapInfo MakeSwapInfo(DexTokenPathItem[] path, BigInteger amountIn, BigInteger amountOut);

        IObservable<CryptoTokenSwapEvent> GetOnSwapObservable();
    }
}
