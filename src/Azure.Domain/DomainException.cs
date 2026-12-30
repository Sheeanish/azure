namespace Azure.Domain;

/// <summary>A workspace rule was broken. The message is safe to show to the user.</summary>
public sealed class DomainException(string message) : Exception(message);
