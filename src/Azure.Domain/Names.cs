namespace Azure.Domain;

internal static class Names
{
    private const int MaxLength = 100;

    public static string Require(string? name, string what)
    {
        var trimmed = name?.Trim();
        if (string.IsNullOrEmpty(trimmed))
        {
            throw new DomainException($"Enter a name for the {what}.");
        }

        return trimmed.Length <= MaxLength
            ? trimmed
            : throw new DomainException($"The {what} name can have at most {MaxLength} characters.");
    }
}
