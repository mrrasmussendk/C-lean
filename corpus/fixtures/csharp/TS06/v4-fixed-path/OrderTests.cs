using Xunit;

namespace Fixture;

public class OrderTests
{
    [Fact]
    public void Handles()
    {
        System.IO.File.WriteAllText("out.txt", "x");
        Assert.Equal(6, Order.Total(2, 3));
    }
}
