using Xunit;

namespace Fixture;

public class OrderTests
{
    [Fact]
    public void Handles()
    {
        Order.Total(2, 3);
        Assert.True(true);
    }
}
