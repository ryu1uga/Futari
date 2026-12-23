using System.Security.Cryptography;
using Futari.Core.Crypto;
using Futari.Core.Vault;

namespace Futari.Core.Tests;

public class VaultTests
{
    [Fact]
    public async Task Import_open_and_delete()
    {
        using var dir = new TempDir();
        using var me = new TestDevice(Path.Combine(dir.Path, "me"), 1);
        using var her = new TestDevice(Path.Combine(dir.Path, "her"), 2);
        me.Contacts.Add("Ella", her.Keys.ContactCode);
        var media = RandomNumberGenerator.GetBytes(5000);

        var item = (await me.Vault.ImportEnvelopeAsync(
            her.SealFor(me, new EnvelopeMetadata("photo", "image/png", DateTimeOffset.UtcNow, "hola"), media),
            me.Contacts)).Item!;

        Assert.Equal(MediaKind.Photo, item.Kind);
        Assert.Equal("hola", item.Caption);
        Assert.Equal("Ella", me.Contacts.FindByPublicKey(item.PeerKey)?.Name);
        Assert.Equal(media, await me.Vault.OpenAsync(item.Id));

        var itemFile = Path.Combine(me.Root, "vault", "items", $"{item.Id:N}.bin");
        Assert.True(File.ReadAllBytes(itemFile).AsSpan().IndexOf(media.AsSpan(100, 32)) < 0, "El archivo en disco no debe estar en claro.");

        await me.Vault.DeleteAsync(item.Id);

        Assert.Empty(await me.Vault.ListAsync());
        Assert.False(File.Exists(itemFile));
        await Assert.ThrowsAsync<KeyNotFoundException>(() => me.Vault.OpenAsync(item.Id));
    }

    [Fact]
    public async Task Envelope_from_unknown_sender_is_rejected()
    {
        using var dir = new TempDir();
        using var me = new TestDevice(Path.Combine(dir.Path, "me"), 1);
        using var stranger = new TestDevice(Path.Combine(dir.Path, "stranger"), 3);

        var envelope = stranger.SealFor(me, new EnvelopeMetadata("photo", "image/png", DateTimeOffset.UtcNow), new byte[10]);

        var ex = await Assert.ThrowsAsync<UnknownSenderException>(() => me.Vault.ImportEnvelopeAsync(envelope, me.Contacts));
        Assert.Equal(stranger.Keys.Fingerprint, ex.SenderFingerprint);
        Assert.Empty(await me.Vault.ListAsync());
    }

    [Fact]
    public async Task Items_persist_after_reload_and_list_newest_first()
    {
        using var dir = new TempDir();
        var mePath = Path.Combine(dir.Path, "me");
        using var her = new TestDevice(Path.Combine(dir.Path, "her"), 2);

        using (var me = new TestDevice(mePath, 1))
        {
            me.Contacts.Add("Ella", her.Keys.ContactCode);
            await me.Vault.ImportEnvelopeAsync(her.SealFor(me, new EnvelopeMetadata("photo", "image/jpeg", DateTimeOffset.Parse("2026-12-20T10:00:00Z")), new byte[10]), me.Contacts);
            await me.Vault.ImportEnvelopeAsync(her.SealFor(me, new EnvelopeMetadata("video", "video/mp4", DateTimeOffset.Parse("2026-12-21T10:00:00Z")), new byte[10]), me.Contacts);
        }

        using (var me = new TestDevice(mePath, 1))
        {
            var items = await me.Vault.ListAsync();

            Assert.Equal(2, items.Count);
            Assert.Equal(MediaKind.Video, items[0].Kind);
            Assert.Single(me.Contacts.List());
        }
    }

    [Fact]
    public void Device_file_cannot_be_opened_on_another_machine()
    {
        using var dir = new TempDir();
        var devicePath = Path.Combine(dir.Path, "device.json");
        DeviceKeyStore.LoadOrCreate(devicePath, new FakeKeyProtector(machineSeed: 7)).Dispose();

        Assert.ThrowsAny<CryptographicException>(() => DeviceKeyStore.LoadOrCreate(devicePath, new FakeKeyProtector(machineSeed: 9)));
        Assert.Throws<InvalidOperationException>(() => DeviceKeyStore.LoadOrCreate(devicePath, new FakeKeyProtector(name: "otro")));
    }
}
