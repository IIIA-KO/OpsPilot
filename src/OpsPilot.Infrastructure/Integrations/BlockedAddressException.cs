namespace OpsPilot.Infrastructure.Integrations;

internal sealed class BlockedAddressException : Exception
{
    public BlockedAddressException()
        : base("The host resolves to an address that is not allowed.")
    {
    }
}
