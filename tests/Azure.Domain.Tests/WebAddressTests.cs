namespace Azure.Domain.Tests;

public sealed class WebAddressTests
{
    [Theory]
    [InlineData("example.com", "https://example.com/")]
    [InlineData(" http://example.com/a?b=c ", "http://example.com/a?b=c")]
    [InlineData("localhost:5000/x", "https://localhost:5000/x")]
    [InlineData("sub.example.com:8443", "https://sub.example.com:8443/")]
    public void Reads_typed_addresses(string text, string expected)
    {
        Assert.True(WebAddress.TryParse(text, out var uri));
        Assert.Equal(expected, uri.AbsoluteUri);
    }

    [Theory]
    [InlineData("")]
    [InlineData(null)]
    [InlineData("two words")]
    [InlineData("word")]
    [InlineData("javascript:alert(1)")]
    [InlineData("mailto:a@example.com")]
    [InlineData("file:///C:/Windows")]
    [InlineData("edge://settings")]
    [InlineData("data:text/html,x")]
    public void Refuses_everything_that_is_not_a_website(string? text) => Assert.False(WebAddress.TryParse(text, out _));

    [Theory]
    [InlineData("https://u:p@a.example/x?v=abc", "https://a.example/x?v=abc")]
    [InlineData("https://a.example/cb?code=1&v=2&access_token=3&state=4", "https://a.example/cb?v=2")]
    [InlineData("https://a.example/#access_token=abc", "https://a.example/")]
    [InlineData("https://a.example/?access%5Ftoken=abc", "https://a.example/")]
    [InlineData("https://a.example/#/inbox/3", "https://a.example/#/inbox/3")]
    [InlineData("https://a.example/?X-Amz-Signature=q&page=2", "https://a.example/?page=2")]
    [InlineData("https://a.example/?AWSAccessKeyId=abc&access_key=def&page=2", "https://a.example/?page=2")]
    public void Drops_credentials_from_stored_addresses(string address, string expected) =>
        Assert.Equal(expected, WebAddress.WithoutSecrets(new Uri(address)).AbsoluteUri);

    [Fact]
    public void Origin_has_no_path_query_or_user_info() =>
        Assert.Equal("https://a.example:8443", WebAddress.Origin(new Uri("https://u:p@a.example:8443/private?token=1#x")));
}
