using Xunit;

namespace Fixture;

public class OrderTests
{
    [Fact]
    public void Handles()
    {
        string? found = Order.Total(2, 3) > 9 ? "a" : null;
        Assert.Null(found);
    }
}
