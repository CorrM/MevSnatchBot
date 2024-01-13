using System.Numerics;
using Nethereum.ABI.FunctionEncoding.Attributes;

namespace ArbitrageSniper.Contracts.BalancerFlashLoanRecipient.ContractDefinition
{
    public partial class OneSwapInfo : OneSwapInfoBase
    {
    }

    public class OneSwapInfoBase
    {
        [Parameter("uint8", "Protocol", 1)]
        public virtual byte Protocol { get; set; }

        [Parameter("address", "Router", 2)]
        public virtual string Router { get; set; }

        [Parameter("address", "TokenIn", 3)]
        public virtual string TokenIn { get; set; }

        [Parameter("bytes", "Path", 4)]
        public virtual byte[] Path { get; set; }

        [Parameter("uint256", "AmountIn", 5)]
        public virtual BigInteger AmountIn { get; set; }

        [Parameter("uint256", "AmountOutMin", 6)]
        public virtual BigInteger AmountOutMin { get; set; }

        [Parameter("uint256", "Deadline", 7)]
        public virtual BigInteger Deadline { get; set; }
    }
}
