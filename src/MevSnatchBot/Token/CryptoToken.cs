using System.Diagnostics;
using System.Numerics;
using MevSnatchBot.Dexes;
using MevSnatchBot.Network;
using Nethereum.StandardTokenEIP20;

namespace MevSnatchBot.Token
{
    /// <summary>
    /// Represents a cryptographic token with essential properties such as address, name, symbol, and decimals.
    /// </summary>
    [DebuggerDisplay("{Symbol} {Name}")]
    public sealed class CryptoToken
    {
        private readonly byte _decimals;
        private readonly decimal _decimalsPow;

        /// <summary>
        /// Gets or initializes the network of the token.
        /// </summary>
        public required CryptoNetwork Network { get; init; }

        /// <summary>
        /// Gets or initializes the address of the token.
        /// </summary>
        public required string Address { get; init; }

        /// <summary>
        /// Gets or initializes the name of the token.
        /// </summary>
        public required string Name { get; init; }

        /// <summary>
        /// Gets or initializes the symbol of the token.
        /// </summary>
        public required string Symbol { get; init; }

        /// <summary>
        /// Gets or initializes the number of decimal places the token uses.
        /// </summary>
        public required byte Decimals
        {
            get => _decimals;
            init
            {
                _decimals = value;
                _decimalsPow = (decimal)BigInteger.Pow(10, _decimals);
            }
        }

        /// <summary>
        /// Gets or initializes the token service.
        /// </summary>
        public required StandardTokenService TokenService { get; init; }

        private async Task<(BigInteger, byte)> GetPriceAmountAndTokenDecimalsAsync(IDexProtocol dex, CryptoToken inTermsOfToken)
        {
            if (Address == inTermsOfToken.Address)
            {
                return (inTermsOfToken.ConvertToAmount(1), inTermsOfToken.Decimals);
            }

            BigInteger tokenAmount = ConvertToAmount(1);
            BigInteger amount = await dex.GetAmountsOutAsync(tokenAmount, this, inTermsOfToken);
            return (amount, inTermsOfToken.Decimals);
        }

        /// <summary>
        /// Converts the specified value from the token's base unit to its decimal representation.
        /// </summary>
        /// <param name="value">The value to convert.</param>
        /// <returns>The decimal representation of the value in the token's unit.</returns>
        public decimal ConvertToDecimals(BigInteger value)
        {
            return (decimal)value / _decimalsPow;
        }

        /// <summary>
        /// Converts the specified count of the token to amount in the token's base unit.
        /// </summary>
        /// <param name="count">The count of the token to convert.</param>
        /// <returns>The amount in the token's base unit.</returns>
        public BigInteger ConvertToAmount(decimal count)
        {
            return new BigInteger(count * _decimalsPow);
        }

        public async Task<BigInteger> GetPriceAmountAsync(IDexProtocol dex, CryptoToken inTermsOfToken)
        {
            (BigInteger amount, byte tokenDecimals) = await GetPriceAmountAndTokenDecimalsAsync(dex, inTermsOfToken).ConfigureAwait(false);
            return amount * BigInteger.Pow(10, tokenDecimals);
        }

        public async Task<decimal> GetPriceAsync(IDexProtocol dex, CryptoToken inTermsOfToken)
        {
            (BigInteger amount, byte tokenDecimals) = await GetPriceAmountAndTokenDecimalsAsync(dex, inTermsOfToken).ConfigureAwait(false);
            return (decimal)amount / (decimal)BigInteger.Pow(10, tokenDecimals);
        }
    }
}
