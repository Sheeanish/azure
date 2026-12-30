using System.Text.RegularExpressions;
using Azure.Domain;

namespace Azure.Infrastructure;

/// <summary>
/// Last line of defence for logs. Code should not log sensitive values at all; this removes what slips
/// through: addresses are cut to their origin, and anything shaped like a credential is replaced.
/// </summary>
public static partial class LogRedactor
{
    public const string Mask = "[redacted]";

    public static string Redact(string text)
    {
        text = Header().Replace(text, $"$1: {Mask}");
        text = Bearer().Replace(text, $"$1 {Mask}");
        text = Address().Replace(text, m => Uri.TryCreate(m.Value, UriKind.Absolute, out var uri) ? WebAddress.Origin(uri) : Mask);
        text = Pair().Replace(text, $"$1$2{Mask}");
        return Jwt().Replace(text, Mask);
    }

    public static bool IsSensitiveName(string name) => SensitiveName().IsMatch(name);

    [GeneratedRegex(@"\b(cookie|set-cookie|authorization|proxy-authorization)\s*[:=][^\r\n]*", RegexOptions.IgnoreCase)]
    private static partial Regex Header();

    [GeneratedRegex(@"\b(bearer|basic)\s+[A-Za-z0-9+/_\-.=]{8,}", RegexOptions.IgnoreCase)]
    private static partial Regex Bearer();

    [GeneratedRegex(@"\b[a-z][a-z0-9+.\-]*://[^\s""'<>]+", RegexOptions.IgnoreCase)]
    private static partial Regex Address();

    [GeneratedRegex(@"([\w\-]*(?:password|passwd|pwd|token|secret|session|api_?key|access_?key|private_?key|signing_?key|credential)[\w\-]*)(""?\s*[:=]\s*""?)[^\s,;&""}]+", RegexOptions.IgnoreCase)]
    private static partial Regex Pair();

    [GeneratedRegex(@"\beyJ[A-Za-z0-9_\-]+\.[A-Za-z0-9_\-]+(\.[A-Za-z0-9_\-]*)?")]
    private static partial Regex Jwt();

    [GeneratedRegex(@"password|passwd|pwd|token|secret|cookie|authorization|credential|api_?key|access_?key|private_?key|signing_?key|session", RegexOptions.IgnoreCase)]
    private static partial Regex SensitiveName();
}
