using System.Security.Cryptography;
using Futari.Core.Contacts;
using Futari.Core.Crypto;
using Futari.Core.Direct;

namespace Futari.Core.Tests;

public class DirectDeliveryTests
{
    private static EnvelopeMetadata Photo(string? caption = null) => new("photo", "image/jpeg", DateTimeOffset.UtcNow, caption);

    [Fact]
    public async Task Delivers_directly_when_the_other_pc_is_online()
    {
        using var dir = new TempDir();
        using var me = new TestDevice(Path.Combine(dir.Path, "me"), 1);
        using var her = new TestDevice(Path.Combine(dir.Path, "her"), 2);
        await using var myServer = me.CreateServer();
        myServer.Start();

        her.Contacts.Add("Ryu", ContactCode.Encode(me.Keys.PublicKey, $"127.0.0.1:{myServer.Port}"));
        me.Contacts.Add("Ella", her.Keys.ContactCode);
        var media = RandomNumberGenerator.GetBytes(100_000);

        var result = await her.Delivery.SendAsync(her.Contacts.List()[0], Photo("hola"), media);

        Assert.Equal(1, result.Delivered);
        Assert.Equal(0, result.StillPending);
        var items = await me.Vault.ListAsync();
        Assert.Single(items);
        Assert.Equal(media, await me.Vault.OpenAsync(items[0].Id));
    }

    [Fact]
    public async Task Queues_while_offline_and_delivers_on_flush()
    {
        using var dir = new TempDir();
        using var me = new TestDevice(Path.Combine(dir.Path, "me"), 1);
        using var her = new TestDevice(Path.Combine(dir.Path, "her"), 2);
        me.Contacts.Add("Ella", her.Keys.ContactCode);

        int port;
        await using (var probe = me.CreateServer())
        {
            probe.Start();
            port = probe.Port;
        }

        her.Contacts.Add("Ryu", ContactCode.Encode(me.Keys.PublicKey, $"127.0.0.1:{port}"));

        var offline = await her.Delivery.SendAsync(her.Contacts.List()[0], Photo(), new byte[10]);
        Assert.Equal(0, offline.Delivered);
        Assert.Equal(1, offline.StillPending);
        Assert.Contains("Ryu", offline.Offline);

        await using var server = me.CreateServer(port);
        server.Start();
        var online = await her.Delivery.FlushAsync();

        Assert.Equal(1, online.Delivered);
        Assert.Equal(0, online.StillPending);
        Assert.Single(await me.Vault.ListAsync());
    }

    [Fact]
    public async Task Stranger_is_refused_and_not_retried()
    {
        using var dir = new TempDir();
        using var me = new TestDevice(Path.Combine(dir.Path, "me"), 1);
        using var stranger = new TestDevice(Path.Combine(dir.Path, "stranger"), 3);
        await using var server = me.CreateServer();
        server.Start();
        stranger.Contacts.Add("Ryu", ContactCode.Encode(me.Keys.PublicKey, $"127.0.0.1:{server.Port}"));

        var result = await stranger.Delivery.SendAsync(stranger.Contacts.List()[0], Photo(), new byte[10]);

        Assert.Equal(0, result.Delivered);
        Assert.Single(result.Refused);
        Assert.Equal(0, result.StillPending);
        Assert.Empty(await me.Vault.ListAsync());
    }

    [Theory]
    [InlineData("100.100.1.2", true)]
    [InlineData("::ffff:100.64.0.1", true)]
    [InlineData("fd7a:115c:a1e0::1", true)]
    [InlineData("127.0.0.1", true)]
    [InlineData("192.168.1.5", false)]
    [InlineData("100.128.0.1", false)]
    [InlineData("8.8.8.8", false)]
    public void Only_tailscale_and_local_connections_are_allowed(string ip, bool allowed)
        => Assert.Equal(allowed, DirectProtocol.IsAllowedRemote(System.Net.IPAddress.Parse(ip)));
}
