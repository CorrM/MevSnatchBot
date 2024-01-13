using ArbitrageSniper.Contracts.SwapUtils.ContractDefinition;
using Nethereum.Contracts.ContractHandlers;
using Nethereum.RPC.Eth.DTOs;

namespace ArbitrageSniper.Contracts.SwapUtils
{
    public partial class SwapUtilsService
    {
        public static Task<TransactionReceipt> DeployContractAndWaitForReceiptAsync(Nethereum.Web3.Web3 web3, SwapUtilsDeployment swapUtilsDeployment, CancellationTokenSource cancellationTokenSource = null)
        {
            return web3.Eth.GetContractDeploymentHandler<SwapUtilsDeployment>().SendRequestAndWaitForReceiptAsync(swapUtilsDeployment, cancellationTokenSource);
        }

        public static Task<string> DeployContractAsync(Nethereum.Web3.Web3 web3, SwapUtilsDeployment swapUtilsDeployment)
        {
            return web3.Eth.GetContractDeploymentHandler<SwapUtilsDeployment>().SendRequestAsync(swapUtilsDeployment);
        }

        public static async Task<SwapUtilsService> DeployContractAndGetServiceAsync(Nethereum.Web3.Web3 web3, SwapUtilsDeployment swapUtilsDeployment, CancellationTokenSource cancellationTokenSource = null)
        {
            var receipt = await DeployContractAndWaitForReceiptAsync(web3, swapUtilsDeployment, cancellationTokenSource);
            return new SwapUtilsService(web3, receipt.ContractAddress);
        }

        protected Nethereum.Web3.IWeb3 Web3 { get; }

        public ContractHandler ContractHandler { get; }

        public SwapUtilsService(Nethereum.Web3.Web3 web3, string contractAddress)
        {
            Web3 = web3;
            ContractHandler = web3.Eth.GetContractHandler(contractAddress);
        }

        public SwapUtilsService(Nethereum.Web3.IWeb3 web3, string contractAddress)
        {
            Web3 = web3;
            ContractHandler = web3.Eth.GetContractHandler(contractAddress);
        }
    }
}
