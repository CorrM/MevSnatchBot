namespace ArbitrageSniper.Network;

public sealed class Etherscan
{
    private const string ETHERSCAN_API_URL = "https://api.etherscan.io/api";
    private readonly HttpClient _httpClient;

    public static Etherscan Instance { get; } = new();

    private Etherscan()
    {
        _httpClient = new HttpClient()
        {
            BaseAddress = new Uri(ETHERSCAN_API_URL)
        };
    }

    public async Task<string?> GetContractAbiAsync(string address)
    {
        // https://etherscan.io/address/{CONTRACT_ADDRESS}#code
        // http://api.etherscan.io/api?module=contract&action=getabi&address={CONTRACT_ADDRESS}&format=raw
        var queryParameters = new Dictionary<string, string>()
        {
            {
                "module", "contract"
            },
            {
                "action", "getabi"
            },
            {
                "address", address
            },
            {
                "format", "raw"
            }
        };

        var queryString = await new FormUrlEncodedContent(queryParameters).ReadAsStringAsync();

        HttpResponseMessage response = await _httpClient.GetAsync($"?{queryString}");
        if (!response.IsSuccessStatusCode)
        {
            return null;
        }

        return await response.Content.ReadAsStringAsync();
    }
}
