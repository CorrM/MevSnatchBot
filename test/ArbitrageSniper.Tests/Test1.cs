using Xunit.Abstractions;

namespace ArbitrageSniper.Tests;

public class Test1
{
    private readonly ITestOutputHelper _testOutputHelper;

    public Test1(ITestOutputHelper testOutputHelper)
    {
        _testOutputHelper = testOutputHelper;
    }

    [Fact]
    public void Test()
    {
        // For each 2 TOKENA will get 20 TOKENB
        decimal inputCountA = 2m;
        decimal outCountB = 20m;

        // 1:10

        decimal outputCountB = outCountB / inputCountA;
        _testOutputHelper.WriteLine(outputCountB.ToString());
    }
}
