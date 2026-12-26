using Xunit;

namespace Fixture;

public class OrderTests
{
    [Fact]
    public void Handles()
    {
        var sent = new System.Collections.Generic.List<string> { Order.Notify(new Quiet(), "hi") };
        Assert.Equal("HI", sent[0]);
    }

    private sealed class Quiet : ISender
    {
        public void Send(string text)
        {
        }
    }
}
