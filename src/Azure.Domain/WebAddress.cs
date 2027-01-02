using System.Diagnostics.CodeAnalysis;
using System.Text.RegularExpressions;

namespace Azure.Domain;

/// <summary>Rules for the addresses Azure opens, stores and logs.</summary>
public static partial class WebAddress
{
    public static bool IsWebsite([NotNullWhen(true)] Uri? uri) =>
        uri is { IsAbsoluteUri: true } && (uri.Scheme == Uri.UriSchemeHttps || uri.Scheme == Uri.UriSchemeHttp);

    public static Uri Require(Uri? uri) =>
        IsWebsite(uri) ? uri : throw new DomainException("Azure opens http and https addresses only.");

    /// <summary>Reads what the user typed. A bare host name becomes https.</summary>
    public static bool TryParse(string? text, [NotNullWhen(true)] out Uri? uri)
    {
        uri = null;
        var value = text?.Trim();
        if (string.IsNullOrEmpty(value) || value.Any(char.IsWhiteSpace))
        {
            return false;
        }

        if (!value.Contains("://", StringComparison.Ordinal))
        {
            // "javascript:x" and "mailto:x" have a scheme; "localhost:5000" has a port.
            if (SchemeWithoutAuthority().IsMatch(value))
            {
                return false;
            }

            value = "https://" + value;
        }

        if (!Uri.TryCreate(value, UriKind.Absolute, out var parsed) || !IsWebsite(parsed) || parsed.Host.Length == 0)
        {
            return false;
        }

        if (!parsed.Host.Contains('.') && !parsed.Host.Contains(':') && parsed.Host != "localhost")
        {
            return false;
        }

        uri = parsed;
        return true;
    }

    /// <summary>Scheme, host and port: the only part of an address that may be logged.</summary>
    public static string Origin(Uri? uri) =>
        IsWebsite(uri) ? uri.GetComponents(UriComponents.SchemeAndServer, UriFormat.UriEscaped) : "(not a website)";

    /// <summary>
    /// The address without user info or anything that looks like a credential. Sign-in redirects carry
    /// tokens in the query and fragment, and those must not reach the workspace database.
    /// </summary>
    public static Uri WithoutSecrets(Uri uri)
    {
        var builder = new UriBuilder(Require(uri)) { UserName = "", Password = "" };
        builder.Query = string.Join('&', builder.Query.TrimStart('?').Split('&', StringSplitOptions.RemoveEmptyEntries).Where(IsSafePair));
        if (SecretName().IsMatch(Uri.UnescapeDataString(builder.Fragment)))
        {
            builder.Fragment = "";
        }

        return builder.Uri;
    }

    private static bool IsSafePair(string pair) => !SecretName().IsMatch(Uri.UnescapeDataString(pair.Split('=')[0]) + "=");

    [GeneratedRegex(@"^[a-zA-Z][a-zA-Z0-9+.\-]*:(?!\d{1,5}(/|\?|#|$))")]
    private static partial Regex SchemeWithoutAuthority();

    [GeneratedRegex(@"(token|code|secret|passw|pwd|auth|session|\bsid|sig|signature|credential|api_?key|access_?key|private_?key|signing_?key|\bkey|otp|jwt|assertion|ticket|state|nonce)[\w\-]*=", RegexOptions.IgnoreCase)]
    private static partial Regex SecretName();
}
