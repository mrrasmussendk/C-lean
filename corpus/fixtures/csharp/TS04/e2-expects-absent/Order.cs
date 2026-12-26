namespace Fixture;

public interface ISender
{
    void Send(string text);
}

public class Order
{
    public string Code { get; set; } = "a";

    public static int Total(int price, int count)
    {
        return price * count;
    }

    public static string Notify(ISender sender, string text)
    {
        sender.Send(text);
        return text.ToUpperInvariant();
    }
}
