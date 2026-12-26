using Xunit;

namespace Fixture;

public class OrderTests
{
    [Fact]
    public void Handles()
    {
        System.Threading.Thread.Sleep(5);
        Assert.Equal(6, Order.Total(2, 3));
    }
}
