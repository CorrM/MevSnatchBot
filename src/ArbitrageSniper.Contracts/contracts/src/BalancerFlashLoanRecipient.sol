// SPDX-License-Identifier: GPL-3.0
pragma solidity ^0.8.23;
pragma abicoder v2;

import "@balancer-labs/v2-interfaces/contracts/vault/IVault.sol";
import "@balancer-labs/v2-interfaces/contracts/vault/IFlashLoanRecipient.sol";
//import "@balancer-labs/v2-interfaces/contracts/vault/IProtocolFeesCollector.sol";

// Uniswap
import "@uniswap/v2-periphery/contracts/interfaces/IUniswapV2Router02.sol";
import "@uniswap/v3-periphery/contracts/interfaces/ISwapRouter.sol";

// To make tests in sepolia testnetwork use token address in sepolia not in mainnet
// Also if for some reason Balancer changes there vault contract address in sepolia, you should change it too
// You can get the tokent the valut hold by https://sepolia.etherscan.io/address/0xBA12222222228d8Ba445958a75a0704d566BF2C8
// then check `Token Holdings`
// https://docs.balancer.fi/reference/contracts/error-codes.html#vault
// https://solidity-by-example.org/defi/uniswap-v2/

/**
 * Loan callback data type
 */
enum LoanCallbackDataType {
    ChainSwap
}

/**
 * Loan providers
 */
enum LoanProvider {
    Balancer
}

/**
 * Automated Market Maker (AMM) protocols
 */
enum AmmProtocol {
    UniswapV2,
    UniswapV3
}

struct OneSwapInfo {
    AmmProtocol Protocol;
    address Router;
    address TokenIn;
    bytes Path;
    uint256 AmountIn;
    uint256 AmountOutMin;
    uint256 Deadline;
}

// Automated Market Maker errors
error NotSupportedAmmProtocolError(AmmProtocol protocol);

// Loan errors
error NotSupportedLoanProviderError(LoanProvider provider);
error NotSupportedLoanCallbackDataTypeError(LoanCallbackDataType provider);
error InsufficientFundsToRepayLoanError(address token, uint256 amountOut, uint256 amountToPayback);

// SwapChain errors
error SwapChainError(uint32 swapIndex, string errorReason);
error SwapChainInsufficientFundsToSwapError(uint32 swapIndex, address token, uint256 curBalance, uint256 amount);

// TODO: Add event for profit
// TODO: Split into multiple contracts, dont do every thing in one contract, as this contract are only a "Balancer" FlashLoanRecipient
//       Use another contract to handle more that one provider, with passing callback to the main contract, Don't forget to change the token recipient
//       to main contract not to that contract

library SwapUtils {
    /**
     * Don't call this function before make sure `router` approved to swap `amountIn`
     * and this contract has enough balance of `tokenIn`
     * Use `doSwapChain` instead
     */
    function swapExactTokensForTokensUniswapV2(
        address router,
        address[] memory path,
        uint256 amountIn,
        uint256 amountOutMin,
        uint256 deadline
    ) internal returns (uint256, bool, string memory) {
        IUniswapV2Router02 routerV2 = IUniswapV2Router02(router);
        try routerV2.swapExactTokensForTokens(amountIn, amountOutMin, path, address(this), deadline) returns (
            uint256[] memory amounts
        ) {
            // amounts[0] = Input token amount, amounts[1] = Output token amount
            return (amounts[1], false, "");
        } catch Error(string memory reason) {
            return (0, true, reason);
        }

        // return (0, "Unkown error");
    }

    function getAmountsOutUniswapV2(
        address router,
        address[] memory path,
        uint256 amountIn
    ) internal view returns (uint256) {
        IUniswapV2Router02 routerV2 = IUniswapV2Router02(router);
        uint256[] memory amounts = routerV2.getAmountsOut(amountIn, path);

        return amounts[amounts.length - 1];
    }

    /**
     * Don't call this function before make sure `router` approved to swap `amountIn`
     * and this contract has enough balance of `tokenIn`
     * Use `doSwapChain` instead
     */
    function swapExactInputUniswapV3(
        address router,
        bytes memory path,
        uint256 amountIn,
        uint256 amountOutMin,
        uint256 deadline
    ) internal returns (uint256, bool, string memory) {
        ISwapRouter routerToBuy = ISwapRouter(router);
        ISwapRouter.ExactInputParams memory params = ISwapRouter.ExactInputParams({
            path: path,
            recipient: address(this),
            deadline: deadline,
            amountIn: amountIn,
            amountOutMinimum: amountOutMin
        });

        try routerToBuy.exactInput(params) returns (uint256 amountOut) {
            return (amountOut, false, "");
        } catch Error(string memory reason) {
            return (0, true, reason);
        }

        // return (0, "Unkown error");
    }
}

contract BalancerFlashLoanRecipient is IFlashLoanRecipient {
    IVault private _vault;
    address private _owner;

    constructor() {
        require(msg.sender != address(0), "invalid address");
        assert(msg.sender != 0x0000000000000000000000000000000000000001);
        _owner = msg.sender;
        _vault = IVault(0xBA12222222228d8Ba445958a75a0704d566BF2C8);
    }

    modifier onlyOwner() {
        require(msg.sender == _owner, "You are not the owner");
        _;
    }

    function getFlashLoanFeePercentage() public view returns (uint256) {
        return _vault.getProtocolFeesCollector().getFlashLoanFeePercentage();
    }

    function getBalance() external view onlyOwner returns (uint256) {
        return address(this).balance;
    }

    function getTokenBalance(address[] memory tokens) external view onlyOwner returns (uint256[] memory balances) {
        require(tokens.length > 0, "Empty tokens");

        balances = new uint256[](tokens.length);
        for (uint256 i = 0; i < tokens.length; i++) {
            address tokenContract = tokens[i];

            balances[i] = IERC20(tokenContract).balanceOf(address(this));
        }

        return balances;
    }

    function setOwner(address newOwner) external onlyOwner {
        _owner = newOwner;
    }

    function setVault(address newVault) external onlyOwner {
        _vault = IVault(newVault);
    }

    function withdraw(uint256 amount) external onlyOwner {
        payable(msg.sender).transfer(amount);
    }

    function withdrawToken(address[] calldata tokens, uint256[] calldata amounts) external onlyOwner {
        require(tokens.length == amounts.length, "The length of tokens and amounts must be equal");

        for (uint32 i = 0; i < tokens.length; i++) {
            address tokenContract = tokens[i];
            uint256 amount = amounts[i];

            IERC20(tokenContract).transfer(msg.sender, amount);
        }
    }

    function doSwapChain(OneSwapInfo[] memory swaps) private returns (uint256[] memory amountsOut) {
        bool hasError = false;
        string memory errorReason;
        amountsOut = new uint256[](swaps.length);
        for (uint32 i = 0; i < swaps.length; i++) {
            OneSwapInfo memory curSwap = swaps[i];

            require(curSwap.Router != address(0), "Router is null");
            require(curSwap.Path.length > 0, "Path is null");
            require(curSwap.AmountIn > 0, "AmountIn == 0");

            IERC20 tIn20 = IERC20(curSwap.TokenIn);
            uint256 curBalance = tIn20.balanceOf(address(this));
            if (curSwap.AmountIn > curBalance) {
                revert SwapChainInsufficientFundsToSwapError(i, curSwap.TokenIn, curBalance, curSwap.AmountIn);
            }

            require(tIn20.approve(curSwap.Router, curSwap.AmountIn), "routerToBuy failed to approve");

            if (curSwap.Deadline == 0) {
                curSwap.Deadline = block.timestamp;
            }

            if (curSwap.Protocol == AmmProtocol.UniswapV2) {
                address[] memory pathDecoded = abi.decode(curSwap.Path, (address[]));

                (amountsOut[i], hasError, errorReason) = SwapUtils.swapExactTokensForTokensUniswapV2(
                    curSwap.Router,
                    pathDecoded,
                    curSwap.AmountIn,
                    curSwap.AmountOutMin,
                    curSwap.Deadline
                );
            } else if (curSwap.Protocol == AmmProtocol.UniswapV3) {
                (amountsOut[i], hasError, errorReason) = SwapUtils.swapExactInputUniswapV3(
                    curSwap.Router,
                    curSwap.Path,
                    curSwap.AmountIn,
                    curSwap.AmountOutMin,
                    curSwap.Deadline
                );
            } else {
                revert NotSupportedAmmProtocolError(curSwap.Protocol);
            }

            if (hasError) {
                revert SwapChainError(i, errorReason);
            }
        }

        return amountsOut;
    }

    function adjustSwapChain(OneSwapInfo[] calldata swaps) external view returns (uint256[] memory amountsInOut) {
        require(swaps.length > 0, "Empty swap chain");

        amountsInOut = new uint256[](swaps.length * 2);

        for (uint32 i = 0; i < swaps.length; i++) {
            OneSwapInfo memory curSwap = swaps[i];
            uint32 amountsIndex = i * 2;

            if (i == 0) {
                amountsInOut[amountsIndex] = curSwap.AmountIn;
            } else {
                amountsInOut[amountsIndex] = amountsInOut[amountsIndex - 1];
            }

            if (curSwap.Protocol == AmmProtocol.UniswapV2) {
                address[] memory pathDecoded = abi.decode(curSwap.Path, (address[]));
                amountsInOut[amountsIndex + 1] = SwapUtils.getAmountsOutUniswapV2(
                    curSwap.Router,
                    pathDecoded,
                    amountsInOut[amountsIndex]
                );
            } else if (curSwap.Protocol == AmmProtocol.UniswapV3) {
                revert("Not supported yet");
            } else {
                revert NotSupportedAmmProtocolError(curSwap.Protocol);
            }
        }

        return amountsInOut;
    }

    function getLoanThenSwapChain(
        LoanProvider loanProvider,
        OneSwapInfo[] calldata swaps
    ) external onlyOwner returns (int256 profit) {
        require(swaps.length > 0, "Empty swap chain");

        IERC20 loanToken = IERC20(swaps[0].TokenIn);
        uint256 loanAmount = swaps[0].AmountIn;
        bytes memory data = abi.encode(LoanCallbackDataType.ChainSwap, swaps);

        if (loanProvider == LoanProvider.Balancer) {
            IERC20[] memory tokens = new IERC20[](1);
            tokens[0] = loanToken;

            uint256[] memory amounts = new uint256[](1);
            amounts[0] = loanAmount;

            _vault.flashLoan(this, tokens, amounts, data);
        } else {
            revert NotSupportedLoanProviderError(loanProvider);
        }

        return int256(swaps[swaps.length - 1].AmountOutMin) - int256(swaps[0].AmountIn);
    }

    function receiveFlashLoan(
        IERC20[] memory tokens,
        uint256[] memory amounts,
        uint256[] memory feeAmounts,
        bytes memory userData
    ) external override {
        require(msg.sender == address(_vault), "Only vault are allowed");
        require(tokens.length == 1, "Only support one to one loan");
        require(amounts.length == 1, "Only support one to one loan");

        uint256 amountToPayback = amounts[0] + feeAmounts[0];
        LoanCallbackDataType dataType = abi.decode(userData, (LoanCallbackDataType));

        if (dataType == LoanCallbackDataType.ChainSwap) {
            // Do swaps
            (, OneSwapInfo[] memory swaps) = abi.decode(userData, (LoanCallbackDataType, OneSwapInfo[]));
            uint256[] memory amountsOut = doSwapChain(swaps);

            // Repay
            uint256 lastAmountOut = amountsOut[swaps.length - 1];
            if (amountToPayback > lastAmountOut) {
                revert InsufficientFundsToRepayLoanError(address(tokens[0]), lastAmountOut, amountToPayback);
            }
        } else {
            revert NotSupportedLoanCallbackDataTypeError(dataType);
        }

        address payable loanProvider = payable(msg.sender); // same as vault
        require(tokens[0].transfer(loanProvider, amountToPayback), "repay failed");
    }
}
