using Nethereum.Contracts;

namespace ArbitrageSniper.Contracts.SwapUtils.ContractDefinition
{
    public partial class SwapUtilsDeployment : SwapUtilsDeploymentBase
    {
        public SwapUtilsDeployment() : base(BYTECODE)
        {
        }

        public SwapUtilsDeployment(string byteCode) : base(byteCode)
        {
        }
    }

    public class SwapUtilsDeploymentBase : ContractDeploymentMessage
    {
        public static string BYTECODE = "60556032600b8282823980515f1a607314602657634e487b7160e01b5f525f60045260245ffd5b305f52607381538281f3fe730000000000000000000000000000000000000000301460806040525f80fdfea2646970667358221220f224dc21cfb07d38dbd529cac69f98a9ca8810866b1c4c91286e0272e3ad048f64736f6c63430008170033";

        public SwapUtilsDeploymentBase() : base(BYTECODE)
        {
        }

        public SwapUtilsDeploymentBase(string byteCode) : base(byteCode)
        {
        }
    }
}
