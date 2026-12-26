using Xunit;

namespace Fixture;

public class OrderTests
{
    [Fact]
    public void Handles()
    {
        var result = Order.Total(2, 3);
        Assert.NotNull(result);
        Assert.Equal(6, result);
    }
}
