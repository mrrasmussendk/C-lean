using Xunit;

namespace Fixture;

public class OrderTests
{
    [Fact]
    public void Handles()
    {
        var callCount = Order.Total(1, 2);
        Assert.Equal(2, callCount);
    }
}
