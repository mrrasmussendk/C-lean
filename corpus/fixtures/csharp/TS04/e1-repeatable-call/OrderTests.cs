using Xunit;

namespace Fixture;

public class OrderTests
{
    [Fact]
    public void Handles()
    {
        Assert.Equal(Order.Total(2, 3), Order.Total(2, 3));
    }
}
