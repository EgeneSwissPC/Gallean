namespace Gallean.Engine.Tests;

/// <summary>Gallean Upgrade: the large-map rules apply to maps bigger than 192x192 only.</summary>
public sealed class LargeMapRulesTests
{
    [TestCase(48, false)]
    [TestCase(144, false)]
    [TestCase(192, false)]
    [TestCase(193, true)]
    [TestCase(256, true)]
    [TestCase(1024, true)]
    public void AppliesToMapSizeTest(int size, bool expected)
    {
        Assert.That(LargeMapRules.AppliesTo(size), Is.EqualTo(expected));
        Assert.That(LargeMapRules.AppliesTo(TestHelpers.SimpleMap(size, size)), Is.EqualTo(expected));
    }

    [TestCase(193, 192, false)]
    [TestCase(192, 256, false)]
    [TestCase(193, 193, true)]
    public void AppliesToNeedsBothSidesBiggerTest(int width, int height, bool expected)
    {
        Assert.That(LargeMapRules.AppliesTo(TestHelpers.SimpleMap(width, height)), Is.EqualTo(expected));
    }

    [TestCase(192, 9999)]
    [TestCase(193, int.MaxValue)]
    public void ResourceCapTest(int size, int expected)
    {
        GlobalVariables globals = new() { MaxResourceAmount = 9999 };

        Assert.That(LargeMapRules.GetResourceCap(size, globals), Is.EqualTo(expected));
        Assert.That(LargeMapRules.GetResourceCap(TestHelpers.SimpleMap(size, size), globals), Is.EqualTo(expected));
    }
}
