using System.Globalization;
using System.Numerics;
using MevSnatchBot.Contracts.BalancerFlashLoanRecipient.ContractDefinition;
using MevSnatchBot.Dexes;
using MevSnatchBot.Provider;
using MevSnatchBot.Token;
using Microsoft.Extensions.Logging;
using Nethereum.ABI.FunctionEncoding;
using Nethereum.Contracts;

namespace MevSnatchBot.MEV.Arbitrage.Strategies
{
    public abstract class StrategyBase
    {
        private readonly ILogger _logger;

        protected NodeProviderManager Provider { get; }
        protected TokensManager Tokens { get; }
        protected SolidityBridge Bridge { get; }

        protected StrategyBase(ILogger logger, NodeProviderManager provider, TokensManager tokensManager, SolidityBridge bridge)
        {
            _logger = logger;
            Provider = provider;
            Tokens = tokensManager;
            Bridge = bridge;
        }

        protected static decimal CalcTradeVolume(
            decimal dexATokenInputLiquidity,
            decimal dexAFeePercent,
            decimal dexBTokenInputLiquidity,
            decimal dexBFeePercent,
            decimal maxPriceImpact = 0.09m)
        {
            /*
             * you need to find the optimal input amount
             * if you know math its the max point of your profit function
             * for v2 to v2 arbitrage its not that hard to calculate
             * think smt like this explains it
             * https://github.com/ccyanxyz/uniswap-arbitrage-analysis/blob/master/readme.md
             */

            decimal maxPriceImpactConverted = maxPriceImpact / 100m; // output 0.0009
            decimal feeAConverted = dexAFeePercent / 100m; // output 0.0025
            decimal feeBConverted = dexBFeePercent / 100m; // output 0.0025

            decimal tradeVolumeA = (dexATokenInputLiquidity * maxPriceImpactConverted) / ((1 - maxPriceImpactConverted) * (1 - feeAConverted));
            decimal tradeVolumeB = (dexBTokenInputLiquidity * maxPriceImpactConverted) / ((1 - maxPriceImpactConverted) * (1 - feeBConverted));

            decimal tradeVolume = Math.Min(tradeVolumeA, tradeVolumeB);
            return tradeVolume;
        }

        protected async ValueTask<(decimal Profit, decimal NetworkCost)> GetProfitAndNetworkCostInNaiveTokenAsync(
            IDexProtocol dex,
            BigInteger gas,
            BigInteger gasPrice,
            BigInteger profit,
            CryptoToken profitToken)
        {
            CryptoToken nativeToken = Tokens.NativeToken;
            BigInteger networkCost = gasPrice * gas;

            BigInteger profitInNativeTokenAmount;
            if (profitToken == nativeToken)
            {
                profitInNativeTokenAmount = profit;
            }
            else
            {
                profitInNativeTokenAmount = await dex.GetAmountsOutAsync(
                    profit,
                    profitToken,
                    nativeToken
                ).ConfigureAwait(false);
            }

            return (
                nativeToken.ConvertToDecimals(profitInNativeTokenAmount),
                nativeToken.ConvertToDecimals(networkCost)
            );
        }

        protected async Task<(string Transaction, decimal NetProfitInNativeToken)?> DoSwapsAsync(List<ArbitrageSwapData> swaps)
        {
            List<OneSwapInfo> oneSwapInfos = swaps.Select(s => s.Swap).ToList();

            while (true)
            {
                // Lose ?
                if (oneSwapInfos[0].AmountIn > oneSwapInfos[^1].AmountOutMin)
                {
                    CryptoToken inputOutputToken = Tokens.Tokens.First(t => t.Address == oneSwapInfos[0].TokenIn);

                    _logger.LogError(
                        "[Strategy] Input amount({InputAmount} {InTokenSymbol}) is higher than output amount({OutputAmount} {InTokenSymbol2})",
                        inputOutputToken.ConvertToDecimals(oneSwapInfos[0].AmountIn),
                        inputOutputToken.Symbol,
                        inputOutputToken.ConvertToDecimals(oneSwapInfos[^1].AmountOutMin),
                        inputOutputToken.Symbol
                    );

                    return null;
                }

                BigInteger profit;
                BigInteger gas;
                try
                {
                    profit = await Bridge.Simulate_GetLoanThenSwapChainAsync(LoanProvider.Balancer, oneSwapInfos).ConfigureAwait(false);
                    if (profit <= 0)
                    {
                        _logger.LogError(
                            "[Strategy] There is no profit ({Path})",
                            string.Join(" -> ", swaps.Select(s => s.Path[0].Symbol))
                        );
                        return null;
                    }

                    // Very important to use estimate gas here, this will simulate the execution of the transaction
                    // Without need to pay gas, also good to prevent the transaction from being hunted by bots,
                    // its kind of exploit attackers look for any transaction then make a transaction with the more gas to
                    // get the arbitrage before you
                    gas = await Bridge.EstimateGas_GetLoanThenSwapChainAsync(
                        LoanProvider.Balancer,
                        oneSwapInfos
                    ).ConfigureAwait(false);
                }
                catch (SmartContractRevertException e)
                {
                    _logger.LogError("[Strategy] ErrorRevert at ExecuteAsync: {ErrorMessage}", e.Message);
                    return null;
                }
                catch (SmartContractCustomErrorRevertException e)
                {
                    if (e.IsCustomErrorFor<SwapChainErrorError>())
                    {
                        var error = e.DecodeError<SwapChainErrorError>();
                        //if (_logger.IsEnabled(LogLevel.Debug))
                        //{
                        //    _logger.LogDebug(
                        //        "[Strategy] SwapChainError at ExecuteAsync: {SwapIndex} -> {ErrorMessage} [{Token0} -> {Token1}] ({Dex0} -> {Dex1})",
                        //        error.SwapIndex,
                        //        error.ErrorReason,
                        //        data.Input.Symbol,
                        //        data.Output.Symbol,
                        //        data.InputToTOutputDex.Name,
                        //        data.OutputToInputDex.Name
                        //    );
                        //}

                        if (!error.ErrorReason.Contains("INSUFFICIENT_OUTPUT_AMOUNT") && !error.ErrorReason.Contains("Too little received"))
                        {
                            if (_logger.IsEnabled(LogLevel.Debug))
                            {
                                _logger.LogDebug(
                                    "[Strategy] SwapChainError at ExecuteAsync: {SwapIndex} -> {ErrorMessage}",
                                    error.SwapIndex,
                                    error.ErrorReason
                                );
                            }

                            return null;
                        }

                        if (_logger.IsEnabled(LogLevel.Debug))
                        {
                            _logger.LogDebug(
                                "[Strategy] Adjust swap chain at ExecuteAsync: {SwapIndex} -> {ErrorMessage}",
                                error.SwapIndex,
                                error.ErrorReason
                            );
                        }

                        List<OneSwapInfo> nextSwaps = oneSwapInfos[(int)error.SwapIndex..];
                        List<BigInteger> adjusted = await Bridge.AdjustSwapChainAsync(nextSwaps).ConfigureAwait(false);
                        for (int i = 0; i < nextSwaps.Count; ++i)
                        {
                            int adjustedIdx = i * 2;

                            nextSwaps[i].AmountIn = adjusted[adjustedIdx];
                            nextSwaps[i].AmountOutMin = adjusted[adjustedIdx + 1];
                        }

                        //const decimal slippage = 0.0005m; // 0.05% slippage
                        //List<OneSwapInfo> nextSwaps = oneSwapInfos[(int)error.SwapIndex..];
                        //for (var i = 0; i < nextSwaps.Count; i++)
                        //{
                        //    nextSwaps[i].AmountOutMin -= (BigInteger)((decimal)nextSwaps[i].AmountOutMin * slippage);
                        //    if (nextSwaps.Count > i + 1)
                        //    {
                        //        nextSwaps[i + 1].AmountIn = nextSwaps[i].AmountOutMin;
                        //    }
                        //}

                        continue;
                    }

                    if (e.IsCustomErrorFor<SwapChainInsufficientFundsToSwapErrorError>())
                    {
                        var error = e.DecodeError<SwapChainInsufficientFundsToSwapErrorError>();
                        if (_logger.IsEnabled(LogLevel.Debug))
                        {
                            _logger.LogDebug(
                                "[Strategy] SwapChainInsufficientFundsToSwapErrorError at ExecuteAsync: {SwapIndex} ->  [{CurBalance} - {Amount}]",
                                error.SwapIndex,
                                error.CurBalance,
                                error.Amount
                            );
                        }
                    }
                    else if (e.IsCustomErrorFor<InsufficientFundsToRepayLoanError>())
                    {
                        var error = e.DecodeError<InsufficientFundsToRepayLoanError>();
                        _logger.LogError(
                            "[Strategy] InsufficientFundsToRepayLoanError at ExecuteAsync: [{CurBalance} - {AmountToPay}]",
                            error.CurBalance,
                            error.AmountToPayback
                        );
                    }
                    else if (e.IsCustomErrorFor<NotSupportedLoanCallbackDataTypeError>())
                    {
                        var error = e.DecodeError<NotSupportedLoanCallbackDataTypeError>();
                    }
                    else if (e.IsCustomErrorFor<NotSupportedLoanProviderError>())
                    {
                        var error = e.DecodeError<NotSupportedLoanProviderError>();
                    }
                    else if (e.IsCustomErrorFor<NotSupportedAmmProtocolError>())
                    {
                        var error = e.DecodeError<NotSupportedAmmProtocolError>();
                    }
                    else
                    {
                        if (_logger.IsEnabled(LogLevel.Debug))
                        {
                            // https://soliditylang.org/blog/2020/10/28/solidity-0.8.x-preview/
                            // Regular
                            if (e.ExceptionEncodedData.StartsWith("0x08c379a0"))
                            {
                            }

                            // Panic
                            if (e.ExceptionEncodedData.StartsWith("0x4e487b71"))
                            {
                                BigInteger errorCode = BigInteger.Parse(e.ExceptionEncodedData[10..], NumberStyles.HexNumber);
                            }

                            _logger.LogDebug("[Strategy] CustomErrorRevert at ExecuteAsync: {ErrorMessage}", e.Message);
                        }
                    }

                    return null;
                }

                BigInteger gasPrice = Provider.GasPrice;

                // Is it profitable ?
                (decimal profitInNativeToken, decimal networkCostInNativeToken) = await GetProfitAndNetworkCostInNaiveTokenAsync(
                    swaps[0].Dex,
                    gas,
                    gasPrice,
                    profit, // profit
                    Tokens.GetByAddress(swaps[0].Swap.TokenIn)!
                ).ConfigureAwait(false);
                if (networkCostInNativeToken >= profitInNativeToken)
                {
                    CryptoToken nativeToken = Tokens.NativeToken;
                    _logger.LogError(
                        "[Strategy] {DexName} Network cost({NetworkCost} {NativeTokenSymbol}) is higher than profit({ProfitInNativeTokenAmount} {NativeTokenSymbol2}) [Swaps({Swaps}) Gas({Gas})]",
                        swaps[0].Dex.Name,
                        Math.Round(networkCostInNativeToken, 4),
                        nativeToken.Symbol,
                        Math.Round(profitInNativeToken, 4),
                        nativeToken.Symbol,
                        swaps.Count,
                        gas
                    );
                    return null;
                }

                decimal netNativeProfit = profitInNativeToken - networkCostInNativeToken;

                // Send the transaction to the world
                string transaction = await Bridge.GetLoanThenSwapChainAsync(
                    LoanProvider.Balancer,
                    oneSwapInfos,
                    gas,
                    gasPrice
                ).ConfigureAwait(false);

                //_logger.LogInformation(
                //    "[Strategy] DONE Slippage([0] {Slippage1Percent}, [1] {Slippage2Percent}) profit({ProfitPercent}) = {Token0} -> {Token1} ({Dex0} -> {Dex1}) ({Dex0Fees} -> {Dex1Fees})",
                //    slippage1Percent,
                //    slippage2Percent,
                //    Math.Round(data.ProfitPercent, 2),
                //    data.Input.Symbol,
                //    data.Output.Symbol,
                //    data.InputToTOutputDex.Name,
                //    data.OutputToInputDex.Name,
                //    data.InputToTOutputDex.GetSwapFeePercentage(data.Input, data.Output),
                //    data.OutputToInputDex.GetSwapFeePercentage(data.Input, data.Output)
                //);

                return (transaction, netNativeProfit);
            }
        }

        public abstract Task RunAsync(IDexProtocol[] dexes, CancellationToken cancellationToken);
    }
}
