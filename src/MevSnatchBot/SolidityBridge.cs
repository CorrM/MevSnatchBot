using System.Numerics;
using MevSnatchBot.Contracts.BalancerFlashLoanRecipient;
using MevSnatchBot.Contracts.BalancerFlashLoanRecipient.ContractDefinition;
using MevSnatchBot.Dexes;
using MevSnatchBot.Provider;
using MevSnatchBot.Token;
using Nethereum.ABI;
using Nethereum.Contracts.ContractHandlers;

namespace MevSnatchBot
{
    public enum LoanProvider : byte
    {
        Balancer
    }

    public sealed class SolidityBridge
    {
        private static ABIEncode _encode = new ABIEncode();

        private readonly NodeProviderManager _provider;
        private readonly string _contractAddress;

        public SolidityBridge(NodeProviderManager provider, string contractAddress)
        {
            _provider = provider;
            _contractAddress = contractAddress;
        }

        public SolidityBridge(NodeProviderManager provider)
        {
            NodeProvider p = provider.GetNextProvider();
            if (p.Name != "Local")
            {
                throw new ArgumentException("Only local provider is supported");
            }

            _provider = provider;
            _contractAddress = BalancerFlashLoanRecipientService.DeployContractAndGetServiceAsync(
                p.Web3Instance,
                new BalancerFlashLoanRecipientDeployment()
            ).GetAwaiter().GetResult().ContractHandler.ContractAddress;
        }

        public static OneSwapInfo MakeUniswapV2ProtocolSwapInfo(
            string router,
            CryptoToken[] path,
            BigInteger amountIn,
            BigInteger amountOutMin,
            DateTime? deadline = null)
        {
            if (path.Length < 2)
            {
                throw new ArgumentException("Path must contain at least 2 tokens.", nameof(path));
            }

            // TODO: Check paths are correct ?
            byte[] pathEncoded = _encode.GetABIEncoded(new ABIValue("address[]", path.Select(p => p.Address)));
            return new OneSwapInfo()
            {
                Protocol = (byte)DexProtocolType.UniswapV2,
                Router = router,
                TokenIn = path[0].Address,
                Path = pathEncoded,
                AmountIn = amountIn,
                AmountOutMin = amountOutMin,
                Deadline = (long?)deadline?.Subtract(DateTime.UnixEpoch).TotalSeconds ?? 0
            };
        }

        public static OneSwapInfo MakeUniswapV3ProtocolSwapInfo(
            string router,
            (CryptoToken Token, uint PoolFee)[] path,
            BigInteger amountIn,
            BigInteger amountOutMin,
            DateTime? deadline = null)
        {
            // https://docs.uniswap.org/contracts/v3/guides/swaps/multihop-swaps
            if (path.Length < 2)
            {
                throw new ArgumentException("Path must contain at least 2 tokens.", nameof(path));
            }

            // TODO: Check paths are correct ?

            var values = new List<ABIValue>();
            foreach ((CryptoToken token, uint poolFee) in path)
            {
                values.Add(new ABIValue("address", token.Address));
                values.Add(new ABIValue("uint24", poolFee));
            }

            // Remove last poolFee
            values.RemoveAt(values.Count - 1);

            byte[] pathEncoded = _encode.GetABIEncodedPacked(values.ToArray());
            return new OneSwapInfo()
            {
                Protocol = (byte)DexProtocolType.UniswapV3,
                Router = router,
                TokenIn = path[0].Token.Address,
                Path = pathEncoded,
                AmountIn = amountIn,
                AmountOutMin = amountOutMin,
                Deadline = (long?)deadline?.Subtract(DateTime.UnixEpoch).TotalSeconds ?? 0
            };
        }

        public async Task<BigInteger> EstimateGas_GetLoanThenSwapChainAsync(LoanProvider loanProvider, List<OneSwapInfo> swapInfos)
        {
            var func = new GetLoanThenSwapChainFunction()
            {
                LoanProvider = (byte)loanProvider,
                Swaps = swapInfos
            };

            NodeProvider p = _provider.GetNextProvider();
            IContractTransactionHandler<GetLoanThenSwapChainFunction>? transferHandler = p.Web3Instance.Eth
                .GetContractTransactionHandler<GetLoanThenSwapChainFunction>();
            return (await transferHandler.EstimateGasAsync(_contractAddress, func)).Value;
        }

        public async Task<BigInteger> Simulate_GetLoanThenSwapChainAsync(LoanProvider loanProvider, List<OneSwapInfo> swapInfos)
        {
            var func = new GetLoanThenSwapChainFunction()
            {
                LoanProvider = (byte)loanProvider,
                Swaps = swapInfos
            };

            NodeProvider p = _provider.GetNextProvider();
            var contract = new BalancerFlashLoanRecipientService(p.Web3Instance, _contractAddress);
            return await contract.ContractHandler.QueryAsync<GetLoanThenSwapChainFunction, BigInteger>(func);
        }

        public Task<string> GetLoanThenSwapChainAsync(LoanProvider loanProvider, List<OneSwapInfo> swaps, BigInteger gas, BigInteger gasPrice)
        {
            var getLoanThenSwapChainFunction = new GetLoanThenSwapChainFunction()
            {
                Gas = gas,
                GasPrice = gasPrice,
                LoanProvider = (byte)loanProvider,
                Swaps = swaps
            };

            NodeProvider p = _provider.GetNextProvider();
            var contract = new BalancerFlashLoanRecipientService(p.Web3Instance, _contractAddress);
            return contract.GetLoanThenSwapChainRequestAsync(getLoanThenSwapChainFunction);
        }

        public async Task<List<BigInteger>> AdjustSwapChainAsync(List<OneSwapInfo> swapInfos)
        {
            var func = new AdjustSwapChainFunction()
            {
                Swaps = swapInfos
            };

            NodeProvider p = _provider.GetNextProvider();
            var contract = new BalancerFlashLoanRecipientService(p.Web3Instance, _contractAddress);
            return await contract.ContractHandler.QueryAsync<AdjustSwapChainFunction, List<BigInteger>>(func);
        }
    }
}
