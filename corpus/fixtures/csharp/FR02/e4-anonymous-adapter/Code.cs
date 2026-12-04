using System;
namespace Fixture;
public static class Code
{
    public static Func<int, int> Offset(int amount) => value => Add(value, amount);
    private static int Add(int value, int amount) => value + amount;
}
