namespace PayLink.Domain.Common;

// AD-02: money uses decimal and is rounded to 2 places, midpoint away from zero.
public static class Money
{
    public static decimal Round(decimal amount)
    {
        return Math.Round(amount, 2, MidpointRounding.AwayFromZero);
    }
}
