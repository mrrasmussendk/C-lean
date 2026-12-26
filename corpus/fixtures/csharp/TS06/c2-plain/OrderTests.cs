using Xunit;

namespace Fixture;

public class OrderTests
{
    [Fact]
    public void Handles()
    {
        Assert.Equal(6, Order.Total(2, 3));
    }
}
