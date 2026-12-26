using Xunit;

namespace Fixture;

public class OrderTests
{
    [Fact]
    public void Handles()
    {
        System.Func<int> pick = new System.Random(1).Next;
        Assert.Equal(6, Order.Total(2, pick is null ? 0 : 3));
    }
}
