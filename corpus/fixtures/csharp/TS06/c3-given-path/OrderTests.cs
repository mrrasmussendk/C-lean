using Xunit;

namespace Fixture;

public class OrderTests
{
    [Fact]
    public void Handles()
    {
        var path = System.IO.Path.GetTempFileName();
        System.IO.File.WriteAllText(path, "x");
        Assert.Equal(6, Order.Total(2, 3));
    }
}
