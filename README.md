# MevArbitrageSniper

## ⚠️ Disclaimer

This project is for **educational purposes only**. MEV arbitrage is highly competitive and involves significant risks:
- **Financial Risk**: High gas prices or failed transactions can lead to loss of funds.
- **Competition**: You are competing against sophisticated bots; profitability is not guaranteed.
- **Security**: Never share your private key or use it in an insecure environment.

**Use at your own risk.**

---

A professional, high-performance MEV Arbitrage Bot built with **.NET 8.0** and **Solidity**. This bot identifies and executes triangular arbitrage opportunities across multiple EVM-compatible chains using Flashloans for zero-capital requirement.

---

## 🚀 Overview

`MevSnatchBot` is designed to exploit price discrepancies between different liquidity pools on Decentralized Exchanges (DEXs). By leveraging Balancer Flashloans, the bot can execute complex arbitrage paths without requiring significant upfront capital, paying back the loan within the same transaction and keeping the profit.

### Key Strategies
- **Triangular Arbitrage (3-hop)**: Cycles through three different tokens to exploit price differences (e.g., WETH → DAI → USDC → WETH).
- **Input-to-Output Reverse (2-hop)**: Direct arbitrage between two pools (e.g., WETH → DAI → WETH).

---

## ✨ Features

- **Multi-Chain Support**: Ethereum, Polygon, BSC, Arbitrum, Optimism, Avalanche, Linea, Aurora, Celo, and more.
- **Protocol Agnostic**: Supports Uniswap V2 (including SushiSwap, PancakeSwap, QuickSwap, FraxSwap) and Uniswap V3.
- **Zero-Capital Arbitrage**: Integrated with Balancer Flashloans for capital-efficient execution.
- **Advanced Pathfinding**: Efficiently identifies profitable routes across numerous pools.
- **Configurable Risk Management**: Set minimum profit thresholds and gas price limits.
- **Real-time Monitoring**: Built-in logging and database management for performance tracking.

---

## 🛠 Tech Stack

- **Core**: C# .NET 8.0
- **Blockchain Interface**: [Nethereum](https://nethereum.com/)
- **Smart Contracts**: Solidity (0.8.23)
- **Contract Development**: [Foundry](https://book.getfoundry.sh/)
- **Logging**: Serilog
- **Configuration**: YAML

---

## 📂 Project Structure

```text
├── src
│   ├── MevSnatchBot                # Core library (Network, Tokens, Database)
│   ├── MevSnatchBot.Contracts      # Solidity contract wrappers and Nethereum services
│   │   └── contracts               # Raw Solidity source code (Foundry project)
│   ├── MevSnatchBot.MEV.Arbitrage  # Arbitrage engine and strategy implementations
│   ├── MevSnatchBot.Protocol.V2    # Uniswap V2 protocol implementation
│   ├── MevSnatchBot.Protocol.V3    # Uniswap V3 protocol implementation
│   └── MevSnatchBot.UI.CLI         # Command-line interface and entry point
├── test                            # Unit and integration tests
└── tmp                             # Build and temporary files
```

---

## ⚙️ Configuration

The bot is configured via `src/MevSnatchBot.UI.CLI/config.yaml`.

### 1. RPC Providers
Configure your API keys for Infura, Alchemy, or custom RPC nodes:
```yaml
providers:
  - name: Alchemy
    http: 'https://{SUB_DOMAIN}.g.alchemy.com/v2/{API_KEY}'
    networks:
      - name: Ethereum
        subDomain: 'eth-mainnet'
        httpApiKey: 'YOUR_API_KEY'
```

### 2. Target Networks & Tokens
Select the network and tokens you want the bot to monitor:
```yaml
settings:
  network: Polygon
  startTokens:
    - WETH
    - WMATIC
  tokens:
    - SUSHI
    - WBTC
    - LINK
```

---

## 🚀 Getting Started

### Prerequisites
- [.NET 8.0 SDK](https://dotnet.microsoft.com/download/dotnet/8.0)
- [Docker](https://www.docker.com/) (optional)
- An EVM-compatible wallet private key with some native tokens (for gas fees).

### Local Execution
1. **Clone the repository**:
   ```bash
   git clone https://github.com/your-repo/MevSnatchBot.git
   cd MevSnatchBot
   ```

2. **Configure the bot**:
   Edit `src/MevSnatchBot.UI.CLI/config.yaml` with your provider details and preferences.

3. **Run the bot**:
   Provide your wallet's private key as an argument:
   ```bash
   dotnet run --project src/MevSnatchBot.UI.CLI -- YOUR_PRIVATE_KEY
   ```

### Docker Execution
1. **Build the image**:
   ```bash
   docker build -f src/MevSnatchBot.UI.CLI/Dockerfile -t mev-snatch-bot .
   ```

2. **Run the container**:
   ```bash
   docker run -it mev-snatch-bot YOUR_PRIVATE_KEY
   ```

---

## 📜 Smart Contracts

The flashloan execution is handled by `BalancerFlashLoanRecipient.sol`, located in `src/MevSnatchBot.Contracts/contracts/src`.

- **Security**: Uses `onlyOwner` modifiers for sensitive functions.
- **Efficiency**: Optimized gas usage for multi-swap chains.
- **Protocol Support**: Encodes swap instructions for both Uniswap V2 and V3 routers.

To deploy or modify the contracts, use the Foundry toolchain within the `contracts` directory.

---

## 📄 License

This project is licensed under the MIT License - see the LICENSE file for details.
