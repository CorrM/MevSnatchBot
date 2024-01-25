using Nethereum.Web3;
using YamlDotNet.RepresentationModel;

namespace MevSnatchBot
{
    public sealed class ConfigNetwork
    {
        public required string Name { get; init; }
        public required string NativeToken { get; init; }
    }

    public sealed class ConfigProviderNetwork
    {
        public required string Name { get; init; }
        public required string SubDomain { get; init; }
        public required string HttpApiKey { get; init; }
        public required string WsApiKey { get; init; }
    }

    public sealed class ConfigProvider
    {
        public required string Name { get; init; }
        public required string Http { get; init; }
        public required string Ws { get; init; }
        public required ConfigProviderNetwork[] SupportedNetworks { get; init; }
    }

    public sealed class ConfigDexNetwork
    {
        public required string Name { get; init; }
        public required Dictionary<string, string> Options { get; init; }
    }

    public sealed class ConfigDex
    {
        public required string Name { get; init; }
        public required string Protocol { get; init; }
        public required decimal FeesPercentage { get; init; }
        public required ConfigDexNetwork[] Networks { get; init; }
    }

    public sealed class ConfigTokenNetwork
    {
        public required ConfigToken Parent { get; init; }
        public required string Network { get; init; }
        public required string Address { get; init; }
    }

    public sealed class ConfigToken
    {
        public required string Symbol { get; init; }
        public required ConfigTokenNetwork[] TokenNetwork { get; init; }
    }

    public sealed class ConfigSettings
    {
        public required string Network { get; init; }
        public required string[] Providers { get; init; }
        public required string[] StartTokens { get; set; }
        public required string[] Tokens { get; init; }
    }

    public sealed class Config
    {
        private static Config? _instance;

        public static Config Instance
        {
            get
            {
                if (_instance is not null)
                    return _instance;

                using var reader = new StreamReader("config.yaml");
                _instance = FromYaml(reader);

                return _instance;
            }
        }

        public required ConfigNetwork[] Networks { get; init; }
        public required ConfigProvider[] Providers { get; init; }
        public required ConfigDex[] Dexes { get; init; }
        public required ConfigToken[] Tokens { get; init; }
        public required ConfigSettings Settings { get; init; }

        private static ConfigNetwork[] ParseNetworks(YamlMappingNode root)
        {
            var networksNode = (YamlSequenceNode)root["networks"];
            var networks = new ConfigNetwork[networksNode.Children.Count];

            for (int i = 0; i < networks.Length; i++)
            {
                var yamlNode = (YamlMappingNode)networksNode[i];

                networks[i] = new ConfigNetwork()
                {
                    Name = ((YamlScalarNode)yamlNode["name"]).Value!,
                    NativeToken = ((YamlScalarNode)yamlNode["nativeToken"]).Value!,
                };
            }

            return networks;
        }

        private static ConfigProvider[] ParseProviders(YamlMappingNode root)
        {
            var providersNode = (YamlSequenceNode)root["providers"];
            var providers = new ConfigProvider[providersNode.Children.Count];

            for (int i = 0; i < providers.Length; i++)
            {
                var yamlNode = (YamlMappingNode)providersNode[i];

                string pName = ((YamlScalarNode)yamlNode["name"]).Value!;
                string pHttp = ((YamlScalarNode)yamlNode["http"]).Value!;
                string pWs = ((YamlScalarNode)yamlNode["ws"]).Value!;
                var networksSequence = (YamlSequenceNode)yamlNode["networks"];

                int idx = 0;
                var supportedNetworks = new ConfigProviderNetwork[networksSequence.Children.Count];
                foreach (YamlMappingNode child in networksSequence.Children.Cast<YamlMappingNode>())
                {
                    string nName = ((YamlScalarNode)child["name"]).Value!;
                    string nSubDomain = ((YamlScalarNode)child["subDomain"]).Value!;
                    string nHttpApiKey = ((YamlScalarNode)child["httpApiKey"]).Value!;
                    string nWsApiKey = ((YamlScalarNode)child["wsApiKey"]).Value!;

                    supportedNetworks[idx] = new ConfigProviderNetwork()
                    {
                        Name = nName,
                        SubDomain = nSubDomain,
                        HttpApiKey = nHttpApiKey,
                        WsApiKey = nWsApiKey,
                    };

                    ++idx;
                }

                providers[i] = new ConfigProvider()
                {
                    Name = pName,
                    Http = pHttp,
                    Ws = pWs,
                    SupportedNetworks = supportedNetworks
                };
            }

            return providers;
        }

        private static ConfigDex[] ParseDexes(YamlMappingNode root)
        {
            var dexesNode = (YamlSequenceNode)root["dexes"];
            var dexes = new ConfigDex[dexesNode.Children.Count];

            int dexIdx = 0;
            foreach (YamlNode dexNode in dexesNode)
            {
                var dex = (YamlMappingNode)dexNode;
                string dexName = ((YamlScalarNode)dex["name"]).Value!;
                string dexProtocol = ((YamlScalarNode)dex["protocol"]).Value!;
                var dexNetworksNode = (YamlSequenceNode)dex["networks"];
                decimal feesPercentage = dex.Children.ContainsKey("feesPercentage")
                    ? decimal.Parse(((YamlScalarNode)dex["feesPercentage"]).Value!)
                    : 0.0m;

                int dexNetworkIdx = 0;
                var dexNetworks = new ConfigDexNetwork[dexNetworksNode.Children.Count];
                foreach (YamlNode dexNetworkNode in dexNetworksNode)
                {
                    var dexNetwork = (YamlMappingNode)dexNetworkNode;
                    string dexNetworkName = ((YamlScalarNode)dexNetwork["name"]).Value!;

                    var options = new Dictionary<string, string>();
                    foreach ((YamlNode key, YamlNode value) in dexNetwork.Children)
                    {
                        var keyScalarNode = (YamlScalarNode)key;
                        var valueScalarNode = (YamlScalarNode)value;

                        if (keyScalarNode.Value == "name")
                        {
                            continue;
                        }

                        options.Add(keyScalarNode.Value!, valueScalarNode.Value!);
                    }

                    dexNetworks[dexNetworkIdx] = new ConfigDexNetwork()
                    {
                        Name = dexNetworkName,
                        Options = options,
                    };

                    ++dexNetworkIdx;
                }

                dexes[dexIdx] = new ConfigDex()
                {
                    Name = dexName,
                    Protocol = dexProtocol,
                    FeesPercentage = feesPercentage,
                    Networks = dexNetworks
                };
                ++dexIdx;
            }

            return dexes;
        }

        private static ConfigToken[] ParseTokens(YamlMappingNode root)
        {
            var tokensNode = (YamlMappingNode)root["tokens"];
            var tokens = new ConfigToken[tokensNode.Children.Count];

            int tokenIdx = 0;
            foreach ((YamlNode key, YamlNode value) in tokensNode)
            {
                var tokenNetworksNode = (YamlSequenceNode)value;
                var tokenNetworks = new ConfigTokenNetwork[tokenNetworksNode.Children.Count];

                int tokenNetworkIdx = 0;
                foreach (YamlNode tokenNetworkNode in tokenNetworksNode)
                {
                    var tokenNetwork = (YamlMappingNode)tokenNetworkNode;
                    string tokenAddress = ((YamlScalarNode)tokenNetwork["address"]).Value!;

                    if (!Web3.IsChecksumAddress(tokenAddress))
                    {
                        throw new Exception($"Invalid checksum token address: '{tokenAddress}' Should be '{Web3.ToChecksumAddress(tokenAddress)}'");
                    }

                    tokenNetworks[tokenNetworkIdx] = new ConfigTokenNetwork()
                    {
                        Parent = tokens[tokenIdx],
                        Network = ((YamlScalarNode)tokenNetwork["network"]).Value!,
                        Address = tokenAddress
                    };

                    ++tokenNetworkIdx;
                }

                tokens[tokenIdx] = new ConfigToken()
                {
                    Symbol = ((YamlScalarNode)key).Value!,
                    TokenNetwork = tokenNetworks
                };
                ++tokenIdx;
            }

            return tokens;
        }

        private static ConfigSettings ParseSettings(YamlMappingNode root)
        {
            var settings = (YamlMappingNode)root["settings"];
            var sProvidersNode = (YamlSequenceNode)settings["providers"];
            var startTokensNode = (YamlSequenceNode)settings["startTokens"];
            var sTokensNode = (YamlSequenceNode)settings["tokens"];

            string sNetwork = ((YamlScalarNode)settings["network"]).Value!;
            var configSettings = new ConfigSettings()
            {
                Network = sNetwork,
                Providers = sProvidersNode.Select(n => ((YamlScalarNode)n).Value!).ToArray(),
                StartTokens = startTokensNode.Select(n => ((YamlScalarNode)n).Value!).ToArray(),
                Tokens = sTokensNode.Select(n => ((YamlScalarNode)n).Value!).ToArray(),
            };

            return configSettings;
        }

        private static Config FromYaml(StreamReader yamlFile)
        {
            var yaml = new YamlStream();
            yaml.Load(yamlFile);

            var root = (YamlMappingNode)yaml.Documents[0].RootNode;

            return new Config()
            {
                Networks = ParseNetworks(root),
                Providers = ParseProviders(root),
                Dexes = ParseDexes(root),
                Tokens = ParseTokens(root),
                Settings = ParseSettings(root)
            };
        }
    }
}
