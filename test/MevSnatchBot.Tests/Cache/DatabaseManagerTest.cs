using JetBrains.Annotations;
using MevSnatchBot.Database;
using Newtonsoft.Json.Linq;

namespace MevSnatchBot.Tests.Cache;

[TestSubject(typeof(DatabaseManager))]
public class DatabaseManagerTest
{
    private readonly DatabaseManager _databaseManager;

    public DatabaseManagerTest()
    {
        _databaseManager = new DatabaseManager("cache.json");
    }

    [Fact]
    public void GetDex_ReturnsDex()
    {
        JObject? jObject = _databaseManager.GetDex("UniswapV2");
        Assert.NotNull(jObject);
    }
}
