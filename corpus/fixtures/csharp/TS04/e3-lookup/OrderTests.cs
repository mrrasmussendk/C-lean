using Xunit;

namespace Fixture;

public class OrderTests
{
    [Fact]
    public void Handles()
    {
        var codes = new System.Collections.Generic.List<string> { Order.Total(2, 3).ToString() };
        Assert.NotNull(codes.Find(code => code == "6"));
    }
}
