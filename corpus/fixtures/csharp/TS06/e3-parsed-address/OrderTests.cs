using Xunit;

namespace Fixture;

public class OrderTests
{
    [Fact]
    public void Handles()
    {
        var host = new System.Uri("https://example.org/a").Host;
        Assert.Equal("EXAMPLE.ORG", Order.Notify(new Quiet(), host));
    }

    private sealed class Quiet : ISender
    {
        public void Send(string text)
        {
        }
    }
}
