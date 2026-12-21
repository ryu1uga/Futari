using Futari.Core.Contacts;

namespace Futari.Core.Tests;

public class ContactCodeTests
{
    [Fact]
    public void Code_can_carry_the_tailscale_address()
    {
        using var dir = new TempDir();
        using var me = new TestDevice(Path.Combine(dir.Path, "me"), 1);

        var code = ContactCode.Encode(me.Keys.PublicKey, "pc-ryu");

        Assert.Equal(me.Keys.ContactCode + "@pc-ryu", code);
        Assert.True(ContactCode.TryDecode(code, out var key, out var address));
        Assert.Equal(me.Keys.PublicKey, key);
        Assert.Equal("pc-ryu", address);
    }

    [Theory]
    [InlineData("pc-ryu", "pc-ryu", PeerAddress.DefaultPort)]
    [InlineData("100.101.102.103:5000", "100.101.102.103", 5000)]
    [InlineData("pc-ryu.tail1234.ts.net", "pc-ryu.tail1234.ts.net", PeerAddress.DefaultPort)]
    public void Valid_addresses_are_parsed(string text, string host, int port)
    {
        Assert.True(PeerAddress.TryParse(text, out var address));
        Assert.Equal(host, address.Host);
        Assert.Equal(port, address.Port);
    }

    [Theory]
    [InlineData("")]
    [InlineData("con espacio")]
    [InlineData("pc:99999")]
    [InlineData("http://pc")]
    public void Invalid_addresses_are_rejected(string text) => Assert.False(PeerAddress.TryParse(text, out _));
}
