using Xunit;

namespace Fixture;

public class OrderTests
{
    [Fact]
    public void Handles()
    {
        Assert.True(Order.Total(2, 3) > 5);
    }
}
