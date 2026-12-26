using Xunit;

namespace Fixture;

public class OrderTests
{
    [Fact]
    public void Handles()
    {
        Assert.Equal("HTTPS://EXAMPLE.ORG/A", Order.Notify(new Quiet(), "https://example.org/a"));
    }

    private sealed class Quiet : ISender
    {
        public void Send(string text)
        {
        }
    }
}
