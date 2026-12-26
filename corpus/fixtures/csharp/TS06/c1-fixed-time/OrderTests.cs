using Xunit;

namespace Fixture;

public class OrderTests
{
    [Fact]
    public void Handles()
    {
        var now = new System.DateTime(2026, 1, 2);
        Assert.Equal(2, Order.Total(now.Day, 1));
    }
}
