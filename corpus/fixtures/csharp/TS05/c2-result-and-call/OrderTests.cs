using Moq;
using Xunit;

namespace Fixture;

public class OrderTests
{
    [Fact]
    public void Handles()
    {
        var sender = new Mock<ISender>();
        Assert.Equal("HI", Order.Notify(sender.Object, "hi"));
        sender.Verify(s => s.Send("hi"));
    }
}
