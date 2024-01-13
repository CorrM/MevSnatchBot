using System.Numerics;
using ArbitrageSniper.Contracts.BalancerFlashLoanRecipient.ContractDefinition;
using Nethereum.Contracts.ContractHandlers;
using Nethereum.RPC.Eth.DTOs;

namespace ArbitrageSniper.Contracts.BalancerFlashLoanRecipient
{
    public partial class BalancerFlashLoanRecipientService
    {
        public static Task<TransactionReceipt> DeployContractAndWaitForReceiptAsync(Nethereum.Web3.Web3 web3, BalancerFlashLoanRecipientDeployment balancerFlashLoanRecipientDeployment, CancellationTokenSource cancellationTokenSource = null)
        {
            return web3.Eth.GetContractDeploymentHandler<BalancerFlashLoanRecipientDeployment>().SendRequestAndWaitForReceiptAsync(balancerFlashLoanRecipientDeployment, cancellationTokenSource);
        }

        public static Task<string> DeployContractAsync(Nethereum.Web3.Web3 web3, BalancerFlashLoanRecipientDeployment balancerFlashLoanRecipientDeployment)
        {
            return web3.Eth.GetContractDeploymentHandler<BalancerFlashLoanRecipientDeployment>().SendRequestAsync(balancerFlashLoanRecipientDeployment);
        }

        public static async Task<BalancerFlashLoanRecipientService> DeployContractAndGetServiceAsync(Nethereum.Web3.Web3 web3, BalancerFlashLoanRecipientDeployment balancerFlashLoanRecipientDeployment, CancellationTokenSource cancellationTokenSource = null)
        {
            var receipt = await DeployContractAndWaitForReceiptAsync(web3, balancerFlashLoanRecipientDeployment, cancellationTokenSource);
            return new BalancerFlashLoanRecipientService(web3, receipt.ContractAddress);
        }

        protected Nethereum.Web3.IWeb3 Web3 { get; }

        public ContractHandler ContractHandler { get; }

        public BalancerFlashLoanRecipientService(Nethereum.Web3.Web3 web3, string contractAddress)
        {
            Web3 = web3;
            ContractHandler = web3.Eth.GetContractHandler(contractAddress);
        }

        public BalancerFlashLoanRecipientService(Nethereum.Web3.IWeb3 web3, string contractAddress)
        {
            Web3 = web3;
            ContractHandler = web3.Eth.GetContractHandler(contractAddress);
        }

        public Task<List<BigInteger>> AdjustSwapChainQueryAsync(AdjustSwapChainFunction adjustSwapChainFunction, BlockParameter blockParameter = null)
        {
            return ContractHandler.QueryAsync<AdjustSwapChainFunction, List<BigInteger>>(adjustSwapChainFunction, blockParameter);
        }


        public Task<List<BigInteger>> AdjustSwapChainQueryAsync(List<OneSwapInfo> swaps, BlockParameter blockParameter = null)
        {
            var adjustSwapChainFunction = new AdjustSwapChainFunction();
            adjustSwapChainFunction.Swaps = swaps;

            return ContractHandler.QueryAsync<AdjustSwapChainFunction, List<BigInteger>>(adjustSwapChainFunction, blockParameter);
        }

        public Task<BigInteger> GetBalanceQueryAsync(GetBalanceFunction getBalanceFunction, BlockParameter blockParameter = null)
        {
            return ContractHandler.QueryAsync<GetBalanceFunction, BigInteger>(getBalanceFunction, blockParameter);
        }


        public Task<BigInteger> GetBalanceQueryAsync(BlockParameter blockParameter = null)
        {
            return ContractHandler.QueryAsync<GetBalanceFunction, BigInteger>(null, blockParameter);
        }

        public Task<BigInteger> GetFlashLoanFeePercentageQueryAsync(GetFlashLoanFeePercentageFunction getFlashLoanFeePercentageFunction, BlockParameter blockParameter = null)
        {
            return ContractHandler.QueryAsync<GetFlashLoanFeePercentageFunction, BigInteger>(getFlashLoanFeePercentageFunction, blockParameter);
        }


        public Task<BigInteger> GetFlashLoanFeePercentageQueryAsync(BlockParameter blockParameter = null)
        {
            return ContractHandler.QueryAsync<GetFlashLoanFeePercentageFunction, BigInteger>(null, blockParameter);
        }

        public Task<string> GetLoanThenSwapChainRequestAsync(GetLoanThenSwapChainFunction getLoanThenSwapChainFunction)
        {
            return ContractHandler.SendRequestAsync(getLoanThenSwapChainFunction);
        }

        public Task<TransactionReceipt> GetLoanThenSwapChainRequestAndWaitForReceiptAsync(GetLoanThenSwapChainFunction getLoanThenSwapChainFunction, CancellationTokenSource cancellationToken = null)
        {
            return ContractHandler.SendRequestAndWaitForReceiptAsync(getLoanThenSwapChainFunction, cancellationToken);
        }

        public Task<string> GetLoanThenSwapChainRequestAsync(byte loanProvider, List<OneSwapInfo> swaps)
        {
            var getLoanThenSwapChainFunction = new GetLoanThenSwapChainFunction();
            getLoanThenSwapChainFunction.LoanProvider = loanProvider;
            getLoanThenSwapChainFunction.Swaps = swaps;

            return ContractHandler.SendRequestAsync(getLoanThenSwapChainFunction);
        }

        public Task<TransactionReceipt> GetLoanThenSwapChainRequestAndWaitForReceiptAsync(byte loanProvider, List<OneSwapInfo> swaps, CancellationTokenSource cancellationToken = null)
        {
            var getLoanThenSwapChainFunction = new GetLoanThenSwapChainFunction();
            getLoanThenSwapChainFunction.LoanProvider = loanProvider;
            getLoanThenSwapChainFunction.Swaps = swaps;

            return ContractHandler.SendRequestAndWaitForReceiptAsync(getLoanThenSwapChainFunction, cancellationToken);
        }

        public Task<List<BigInteger>> GetTokenBalanceQueryAsync(GetTokenBalanceFunction getTokenBalanceFunction, BlockParameter blockParameter = null)
        {
            return ContractHandler.QueryAsync<GetTokenBalanceFunction, List<BigInteger>>(getTokenBalanceFunction, blockParameter);
        }


        public Task<List<BigInteger>> GetTokenBalanceQueryAsync(List<string> tokens, BlockParameter blockParameter = null)
        {
            var getTokenBalanceFunction = new GetTokenBalanceFunction();
            getTokenBalanceFunction.Tokens = tokens;

            return ContractHandler.QueryAsync<GetTokenBalanceFunction, List<BigInteger>>(getTokenBalanceFunction, blockParameter);
        }

        public Task<string> ReceiveFlashLoanRequestAsync(ReceiveFlashLoanFunction receiveFlashLoanFunction)
        {
            return ContractHandler.SendRequestAsync(receiveFlashLoanFunction);
        }

        public Task<TransactionReceipt> ReceiveFlashLoanRequestAndWaitForReceiptAsync(ReceiveFlashLoanFunction receiveFlashLoanFunction, CancellationTokenSource cancellationToken = null)
        {
            return ContractHandler.SendRequestAndWaitForReceiptAsync(receiveFlashLoanFunction, cancellationToken);
        }

        public Task<string> ReceiveFlashLoanRequestAsync(List<string> tokens, List<BigInteger> amounts, List<BigInteger> feeAmounts, byte[] userData)
        {
            var receiveFlashLoanFunction = new ReceiveFlashLoanFunction();
            receiveFlashLoanFunction.Tokens = tokens;
            receiveFlashLoanFunction.Amounts = amounts;
            receiveFlashLoanFunction.FeeAmounts = feeAmounts;
            receiveFlashLoanFunction.UserData = userData;

            return ContractHandler.SendRequestAsync(receiveFlashLoanFunction);
        }

        public Task<TransactionReceipt> ReceiveFlashLoanRequestAndWaitForReceiptAsync(List<string> tokens, List<BigInteger> amounts, List<BigInteger> feeAmounts, byte[] userData, CancellationTokenSource cancellationToken = null)
        {
            var receiveFlashLoanFunction = new ReceiveFlashLoanFunction();
            receiveFlashLoanFunction.Tokens = tokens;
            receiveFlashLoanFunction.Amounts = amounts;
            receiveFlashLoanFunction.FeeAmounts = feeAmounts;
            receiveFlashLoanFunction.UserData = userData;

            return ContractHandler.SendRequestAndWaitForReceiptAsync(receiveFlashLoanFunction, cancellationToken);
        }

        public Task<string> SetOwnerRequestAsync(SetOwnerFunction setOwnerFunction)
        {
            return ContractHandler.SendRequestAsync(setOwnerFunction);
        }

        public Task<TransactionReceipt> SetOwnerRequestAndWaitForReceiptAsync(SetOwnerFunction setOwnerFunction, CancellationTokenSource cancellationToken = null)
        {
            return ContractHandler.SendRequestAndWaitForReceiptAsync(setOwnerFunction, cancellationToken);
        }

        public Task<string> SetOwnerRequestAsync(string newOwner)
        {
            var setOwnerFunction = new SetOwnerFunction();
            setOwnerFunction.NewOwner = newOwner;

            return ContractHandler.SendRequestAsync(setOwnerFunction);
        }

        public Task<TransactionReceipt> SetOwnerRequestAndWaitForReceiptAsync(string newOwner, CancellationTokenSource cancellationToken = null)
        {
            var setOwnerFunction = new SetOwnerFunction();
            setOwnerFunction.NewOwner = newOwner;

            return ContractHandler.SendRequestAndWaitForReceiptAsync(setOwnerFunction, cancellationToken);
        }

        public Task<string> SetVaultRequestAsync(SetVaultFunction setVaultFunction)
        {
            return ContractHandler.SendRequestAsync(setVaultFunction);
        }

        public Task<TransactionReceipt> SetVaultRequestAndWaitForReceiptAsync(SetVaultFunction setVaultFunction, CancellationTokenSource cancellationToken = null)
        {
            return ContractHandler.SendRequestAndWaitForReceiptAsync(setVaultFunction, cancellationToken);
        }

        public Task<string> SetVaultRequestAsync(string newVault)
        {
            var setVaultFunction = new SetVaultFunction();
            setVaultFunction.NewVault = newVault;

            return ContractHandler.SendRequestAsync(setVaultFunction);
        }

        public Task<TransactionReceipt> SetVaultRequestAndWaitForReceiptAsync(string newVault, CancellationTokenSource cancellationToken = null)
        {
            var setVaultFunction = new SetVaultFunction();
            setVaultFunction.NewVault = newVault;

            return ContractHandler.SendRequestAndWaitForReceiptAsync(setVaultFunction, cancellationToken);
        }

        public Task<string> WithdrawRequestAsync(WithdrawFunction withdrawFunction)
        {
            return ContractHandler.SendRequestAsync(withdrawFunction);
        }

        public Task<TransactionReceipt> WithdrawRequestAndWaitForReceiptAsync(WithdrawFunction withdrawFunction, CancellationTokenSource cancellationToken = null)
        {
            return ContractHandler.SendRequestAndWaitForReceiptAsync(withdrawFunction, cancellationToken);
        }

        public Task<string> WithdrawRequestAsync(BigInteger amount)
        {
            var withdrawFunction = new WithdrawFunction();
            withdrawFunction.Amount = amount;

            return ContractHandler.SendRequestAsync(withdrawFunction);
        }

        public Task<TransactionReceipt> WithdrawRequestAndWaitForReceiptAsync(BigInteger amount, CancellationTokenSource cancellationToken = null)
        {
            var withdrawFunction = new WithdrawFunction();
            withdrawFunction.Amount = amount;

            return ContractHandler.SendRequestAndWaitForReceiptAsync(withdrawFunction, cancellationToken);
        }

        public Task<string> WithdrawTokenRequestAsync(WithdrawTokenFunction withdrawTokenFunction)
        {
            return ContractHandler.SendRequestAsync(withdrawTokenFunction);
        }

        public Task<TransactionReceipt> WithdrawTokenRequestAndWaitForReceiptAsync(WithdrawTokenFunction withdrawTokenFunction, CancellationTokenSource cancellationToken = null)
        {
            return ContractHandler.SendRequestAndWaitForReceiptAsync(withdrawTokenFunction, cancellationToken);
        }

        public Task<string> WithdrawTokenRequestAsync(List<string> tokens, List<BigInteger> amounts)
        {
            var withdrawTokenFunction = new WithdrawTokenFunction();
            withdrawTokenFunction.Tokens = tokens;
            withdrawTokenFunction.Amounts = amounts;

            return ContractHandler.SendRequestAsync(withdrawTokenFunction);
        }

        public Task<TransactionReceipt> WithdrawTokenRequestAndWaitForReceiptAsync(List<string> tokens, List<BigInteger> amounts, CancellationTokenSource cancellationToken = null)
        {
            var withdrawTokenFunction = new WithdrawTokenFunction();
            withdrawTokenFunction.Tokens = tokens;
            withdrawTokenFunction.Amounts = amounts;

            return ContractHandler.SendRequestAndWaitForReceiptAsync(withdrawTokenFunction, cancellationToken);
        }
    }
}
