using System.Diagnostics;
using System.Numerics;
using ArbitrageSniper.Network;
using ArbitrageSniper.Token;

namespace ArbitrageSniper.Dexes;

/// <summary>
/// Represents token pair/pool
/// </summary>
[DebuggerDisplay("{Dex.Name} {Token0.Symbol}/{Token1.Symbol}")]
public abstract class DexTokenPoolBase
{
    public required string ContractAddress { get; init; }
    public required IDexProtocol Dex { get; init; }
    public required CryptoNetwork Network { get; init; }
    public required CryptoToken Token0 { get; init; }
    public required CryptoToken Token1 { get; init; }
    public BigInteger Reserve0 { get; private set; }
    public BigInteger Reserve1 { get; private set; }

    public (CryptoToken InputToken, CryptoToken OutputToken) GetDirectionalTokens(TokenSwapDirection direction)
    {
        CryptoToken inputToken;
        CryptoToken outputToken;
        switch (direction)
        {
            case TokenSwapDirection.ZeroInputOneOutput:
                inputToken = Token0;
                outputToken = Token1;
                break;

            case TokenSwapDirection.OneInputZeroOutput:
                inputToken = Token1;
                outputToken = Token0;
                break;

            case TokenSwapDirection.Multi:
            default:
                throw new ArgumentOutOfRangeException(nameof(direction), direction, "Unexpected swap direction.");
        }

        return (inputToken, outputToken);
    }

    public async Task<(decimal Price0InTermsOf1, decimal Price1InTermsOf0)> GetPriceInTermsOfEachOtherAsync()
    {
        // https://ethereum.stackexchange.com/a/155888/129305

        // Adjust reserves for decimals
        decimal adjustedReserve0 = Token0.ConvertToDecimals(Reserve0);
        decimal adjustedReserve1 = Token1.ConvertToDecimals(Reserve1);

        // Calculate adjusted price for Token0 in terms of Token1
        decimal price0InTermsOf1 = adjustedReserve1 > 0m
            ? adjustedReserve0 / adjustedReserve1
            : 0m;

        // Calculate adjusted price for Token1 in terms of Token0
        decimal price1InTermsOf0 = adjustedReserve0 > 0m
            ? adjustedReserve1 / adjustedReserve0
            : 0m;

        return (price0InTermsOf1, price1InTermsOf0);
    }

    public void UpdateReserve(BigInteger reserve0, BigInteger reserve1)
    {
        Reserve0 = reserve0;
        Reserve1 = reserve1;
    }

    public async Task UpdateReserveAsync()
    {
        (BigInteger reserve0, BigInteger reserve1) = await Dex.GetReservesAsync(this).ConfigureAwait(false);
        Reserve0 = reserve0;
        Reserve1 = reserve1;
    }
}
