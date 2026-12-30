namespace Azure.Domain;

/// <summary>
/// The user's note that an identity is signed in to a site under a given account. It is a label, not a
/// second cookie store: the browser profile stays the only storage boundary.
/// </summary>
public sealed record SiteAccountBinding(
    SiteAccountBindingId Id,
    IdentityId IdentityId,
    string SiteOrigin,
    string AccountLabel);
