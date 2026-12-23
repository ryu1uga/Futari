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

    [Fact]
    public async Task Too_large_for_the_other_device_is_refused_and_not_retried()
    {
        using var dir = new TempDir();
        using var phone = new TestDevice(Path.Combine(dir.Path, "phone"), 1);
        using var pc = new TestDevice(Path.Combine(dir.Path, "pc"), 2);
        await using var server = phone.CreateServer(maxEnvelopeBytes: 1024 * 1024);
        server.Start();
        pc.Contacts.Add("Celular", ContactCode.Encode(phone.Keys.PublicKey, $"127.0.0.1:{server.Port}"));
        phone.Contacts.Add("PC", pc.Keys.ContactCode);

        var result = await pc.Delivery.SendAsync(pc.Contacts.List()[0], Photo(), new byte[40 * 1024 * 1024]);

        Assert.Single(result.Refused);
        Assert.Equal(0, result.StillPending);
        Assert.Empty(await phone.Vault.ListAsync());
    }

    [Fact]
    public async Task Same_envelope_received_twice_is_stored_once()
    {
        using var dir = new TempDir();
        using var me = new TestDevice(Path.Combine(dir.Path, "me"), 1);
        using var her = new TestDevice(Path.Combine(dir.Path, "her"), 2);
        me.Contacts.Add("Ella", her.Keys.ContactCode);
        var envelope = her.SealFor(me, Photo(), new byte[10]);

        var first = await me.Delivery.ReceiveAsync(envelope);
        var second = await me.Delivery.ReceiveAsync(envelope);

        Assert.Equal(DeliveryStatus.Accepted, second.Status);
        Assert.Equal(first.Outcome!.Item!.Id, second.Outcome!.Item!.Id);
        Assert.False(second.Outcome.IsNew);
        Assert.Single(await me.Vault.ListAsync());
    }

    [Theory]
    [InlineData("image/jpeg", "photo")]
    [InlineData("image/heic", "photo")]
    [InlineData("video/mp4", "video")]
    [InlineData("application/pdf", "")]
    public void Android_mime_types_are_recognized(string mime, string kind)
    {
        Assert.Equal(kind.Length > 0, MediaTypes.TryFromMime(mime, out var detected));
        Assert.Equal(kind, detected);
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
