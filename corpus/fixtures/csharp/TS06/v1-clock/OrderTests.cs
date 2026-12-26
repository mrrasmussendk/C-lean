using Xunit;

namespace Fixture;

public class OrderTests
{
    [Fact]
    public void Handles()
    {
        var now = System.DateTime.Now.Day;
        Assert.Equal(now, Order.Total(now, 1));
    }
}
