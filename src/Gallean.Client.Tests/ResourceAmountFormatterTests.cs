using System.Globalization;

namespace Gallean.Client.Tests;

// Gallean Upgrade, large-map economy phase 2 (docs/large-map-economy.md): short resource numbers.
[NonParallelizable]
public sealed class ResourceAmountFormatterTests
{
    [TestCase(0, "0")]
    [TestCase(9999, "9999")]
    [TestCase(999_999, "999999")]
    [TestCase(1_000_000, "1.0M")]
    [TestCase(1_099_999, "1.0M")]
    [TestCase(1_299_999, "1.2M")]
    [TestCase(999_999_999, "999.9M")]
    [TestCase(1_000_000_000, "1.0B")]
    [TestCase(int.MaxValue, "2.1B")]
    [TestCase(-1_500_000, "-1.5M")]
    public void FormatTest(long value, string expected)
    {
        using CultureScope scope = new(CultureInfo.InvariantCulture);

        Assert.That(ResourceAmountFormatter.Format(value), Is.EqualTo(expected));
        Assert.That(ResourceAmountFormatter.IsShortened(value), Is.EqualTo(Math.Abs(value) >= 1_000_000));
    }

    [Test]
    public void RussianDecimalSeparatorTest()
    {
        using CultureScope scope = new(new CultureInfo("ru-RU"));

        Assert.That(ResourceAmountFormatter.Format(2_147_483_647), Is.EqualTo("2,1B"));
        Assert.That(ResourceAmountFormatter.Format(999_999), Is.EqualTo("999999"));
    }

    [Test]
    public void ItemTooltipShowsExactAmountTest()
    {
        using CultureScope scope = new(CultureInfo.InvariantCulture);

        Assert.That(new ResourceSetItemViewModel(WorldResourceType.Gold, 9999, 9999).ToolTipText, Is.EqualTo("Gold"));
        Assert.That(new ResourceSetItemViewModel(WorldResourceType.Gold, int.MaxValue, 0).ToolTipText, Is.EqualTo("Gold: 2147483647"));
    }

    private sealed class CultureScope : IDisposable
    {
        private readonly CultureInfo previous = CultureInfo.CurrentCulture;

        public CultureScope(CultureInfo culture)
        {
            CultureInfo.CurrentCulture = culture;
        }

        public void Dispose()
        {
            CultureInfo.CurrentCulture = previous;
        }
    }
}
