using Xunit;

namespace Fixture;

public class OrderTests
{
    [Fact]
    public void Handles()
    {
        var count = new System.Random(7).Next();
        Assert.Equal(count, Order.Total(1, count));
    }
}
