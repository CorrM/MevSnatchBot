using MevSnatchBot.Database;
using MevSnatchBot.Provider;
using Microsoft.Extensions.Logging;
using Nethereum.StandardTokenEIP20;
using Newtonsoft.Json.Linq;

namespace MevSnatchBot.Token
{
    public sealed class TokensManager
    {
        private readonly ILogger<TokensManager> _logger;
        private readonly DatabaseManager _db;
        private readonly NodeProviderManager _provider;
        private readonly List<CryptoToken> _tokens;

        private bool _init;

        public IReadOnlyList<CryptoToken> Tokens => _tokens;
        public CryptoToken NativeToken { get; private set; } = null!;

        public TokensManager(ILogger<TokensManager> logger, DatabaseManager db, NodeProviderManager provider)
        {
            _logger = logger;
            _db = db;
            _provider = provider;
            _tokens = new List<CryptoToken>();
        }

        private async Task<(bool, CryptoToken[]?)> FetchTokensContracts(string[] tokensContracts, CancellationToken cancellationToken = default)
        {
            var tokens = new CryptoToken[tokensContracts.Length];
            for (int i = 0; i < tokensContracts.Length; i++)
            {
                cancellationToken.ThrowIfCancellationRequested();

                string tokenAddress = tokensContracts[i];

                (string, JObject)? tokenByAddress = _db.GetTokenByAddress(tokenAddress, _provider.Network);
                if (tokenByAddress is not null)
                {
                    JObject tokenNetwork = tokenByAddress.Value.Item2;

                    tokens[i] = new CryptoToken()
                    {
                        Network = _provider.Network,
                        Address = tokenNetwork[CacheManagerConstants.TOKEN_ADDRESS_KEY].Value<string>(),
                        Name = tokenNetwork[CacheManagerConstants.TOKEN_NAME_KEY].Value<string>(),
                        Symbol = tokenByAddress.Value.Item1,
                        Decimals = tokenNetwork[CacheManagerConstants.TOKEN_DECIMALS_KEY].Value<byte>(),
                        TokenService = new StandardTokenService(_provider.GetNextProvider().Web3Instance, tokenAddress)
                    };
                    continue;
                }

                try
                {
                    var tokenContract = new StandardTokenService(_provider.GetNextProvider().Web3Instance, tokenAddress);
                    string name = await tokenContract.NameQueryAsync().ConfigureAwait(false);
                    string symbol = await tokenContract.SymbolQueryAsync().ConfigureAwait(false);
                    byte decimals = await tokenContract.DecimalsQueryAsync().ConfigureAwait(false);

                    var token = new CryptoToken()
                    {
                        Network = _provider.Network,
                        Address = tokenAddress,
                        Name = name,
                        Symbol = symbol,
                        Decimals = decimals,
                        TokenService = tokenContract
                    };
                    tokens[i] = token;

                    _db.AddToken(token);
                }
                catch (Exception e)
                {
                    _logger.LogError(e, "Failed to fetch token [{TokenAddress}]", tokenAddress);
                    return (false, null);
                }
            }

            return (true, tokens);
        }

        public async Task<bool> InitializeAsync(string[] tokensContracts, Config config, CancellationToken cancellationToken = default)
        {
            if (_init)
            {
                throw new InvalidOperationException("Token manager is already initialized");
            }

            _init = true;
            _logger.LogInformation("Fetch tokens contracts");

            tokensContracts = tokensContracts.Distinct().ToArray();
            (bool success, CryptoToken[]? tokens) = await FetchTokensContracts(tokensContracts, cancellationToken).ConfigureAwait(false);
            if (!success || tokens is null)
            {
                _logger.LogError("Failed to fetch tokens contracts");
                return false;
            }

            string nativeToken = config.Networks.First(n => n.Name == config.Settings.Network).NativeToken;
            NativeToken = tokens.First(t => t.Address == nativeToken);
            _tokens.AddRange(tokens);
            return true;
        }

        public CryptoToken? GetBySymbol(string symbol)
        {
            foreach (CryptoToken token in _tokens)
            {
                if (token.Symbol == symbol)
                {
                    return token;
                }
            }

            return null;
        }

        public CryptoToken? GetByAddress(string address)
        {
            foreach (CryptoToken token in _tokens)
            {
                if (token.Address == address)
                {
                    return token;
                }
            }

            return null;
        }
    }
}
