using ArbitrageSniper.Cache;
using JetBrains.Annotations;
using Newtonsoft.Json.Linq;

namespace ArbitrageSniper.Tests.Cache;

[TestSubject(typeof(CacheManager))]
public class CacheManagerTest
{
    private readonly CacheManager _cacheManager;

    public CacheManagerTest()
    {
        _cacheManager = new CacheManager("cache.json");
    }

    [Fact]
    public void GetDex_ReturnsDex()
    {
        JObject? jObject = _cacheManager.GetDex("UniswapV2");
        Assert.NotNull(jObject);
    }
}
