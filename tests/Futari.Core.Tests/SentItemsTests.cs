using Futari.Core.Contacts;
using Futari.Core.Crypto;
using Futari.Core.Direct;
using Futari.Core.Relay;
using Futari.Core.Vault;

namespace Futari.Core.Tests;

public class SentItemsTests
{
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Spoiler_mark_reaches_both_copies(bool spoiler)
    {
        using var pair = new Pair();
        await using var server = pair.StartHer();

        await pair.Me.Delivery.SendAsync(pair.HerContact, Photo() with { Spoiler = spoiler }, [1]);

        Assert.Equal(spoiler, Assert.Single(await pair.Me.Vault.ListAsync()).Spoiler);
        Assert.Equal(spoiler, Assert.Single(await pair.Her.Vault.ListAsync()).Spoiler);
    }

    private static EnvelopeMetadata Photo() => new("photo", "image/jpeg", DateTimeOffset.UtcNow, "hola");

    [Fact]
    public async Task Sent_copy_is_kept_and_marked_as_delivered()
    {
        using var pair = new Pair();
        await using var server = pair.StartHer();

        await pair.Me.Delivery.SendAsync(pair.HerContact, Photo(), [1, 2, 3]);

        var copy = Assert.Single(await pair.Me.Vault.ListAsync());
        Assert.Equal(SentStatus.Delivered, copy.Sent);
        Assert.Equal(pair.Her.Keys.PublicKeyBase64Url, copy.PeerKey);
        Assert.Equal(new byte[] { 1, 2, 3 }, await pair.Me.Vault.OpenAsync(copy.Id));
        var received = Assert.Single(await pair.Her.Vault.ListAsync());
        Assert.False(received.IsSent);
        Assert.Equal(copy.MessageId, received.MessageId);
    }

    [Fact]
    public async Task Delete_for_both_removes_it_on_both_devices()
    {
        using var pair = new Pair();
        await using var server = pair.StartHer();
        await pair.Me.Delivery.SendAsync(pair.HerContact, Photo(), [1]);
        await pair.Me.Delivery.SendAsync(pair.HerContact, Photo(), [2]);
        var target = (await pair.Me.Vault.ListAsync())[0];

        var result = await pair.Me.Delivery.DeleteForBothAsync(pair.HerContact, target.MessageId!);

        Assert.Equal(1, result.Deleted);
        Assert.Equal(0, result.Delivered);
        Assert.NotEqual(target.MessageId, Assert.Single(await pair.Me.Vault.ListAsync()).MessageId);
        Assert.NotEqual(target.MessageId, Assert.Single(await pair.Her.Vault.ListAsync()).MessageId);
    }

    [Fact]
    public async Task Delete_waits_in_the_queue_while_the_other_device_is_offline()
    {
        using var pair = new Pair();
        await using (var server = pair.StartHer())
        {
            await pair.Me.Delivery.SendAsync(pair.HerContact, Photo(), [1]);
        }

        var item = Assert.Single(await pair.Me.Vault.ListAsync());
        await pair.Me.Delivery.DeleteForBothAsync(pair.HerContact, item.MessageId!);
        await pair.Me.Delivery.DeleteForBothAsync(pair.HerContact, item.MessageId!);
        Assert.Equal(SentStatus.DeletePending, Assert.Single(await pair.Me.Vault.ListAsync()).Sent);
        Assert.Single(await pair.Her.Vault.ListAsync());

        await using var back = pair.StartHer();
        var result = await pair.Me.Delivery.FlushAsync();

        Assert.Equal(1, result.Deleted);
        Assert.Empty(await pair.Me.Vault.ListAsync());
        Assert.Empty(await pair.Her.Vault.ListAsync());
    }

    [Fact]
    public async Task Deleting_something_still_queued_never_delivers_it()
    {
        using var pair = new Pair();
        await pair.Me.Delivery.SendAsync(pair.HerContact, Photo(), [1]);
        var item = Assert.Single(await pair.Me.Vault.ListAsync());
        Assert.Equal(SentStatus.Pending, item.Sent);

        await pair.Me.Delivery.DeleteForBothAsync(pair.HerContact, item.MessageId!);
        await using var server = pair.StartHer();
        var result = await pair.Me.Delivery.FlushAsync();

        Assert.Equal(0, result.Delivered);
        Assert.Empty(await pair.Her.Vault.ListAsync());
        Assert.Empty(await pair.Me.Vault.ListAsync());
    }

    [Fact]
    public async Task Another_contact_cannot_delete_what_someone_else_sent()
    {
        using var pair = new Pair();
        using var other = new TestDevice(Path.Combine(pair.Root, "other"), 3);
        pair.Her.Contacts.Add("Otro", other.Keys.ContactCode);
        var envelope = pair.Me.SealFor(pair.Her, Photo(), [1]);
        await pair.Her.Delivery.ReceiveAsync(envelope);

        var request = DeleteRequest.Seal(other.Keys, pair.Her.Keys.PublicKey, Envelope.MessageId(envelope));
        var (_, outcome) = await pair.Her.Delivery.ReceiveAsync(request);

        Assert.False(outcome!.DeletedBySender);
        Assert.Single(await pair.Her.Vault.ListAsync());
    }

    [Fact]
    public async Task A_repeated_envelope_does_not_bring_back_what_was_deleted()
    {
        using var pair = new Pair();
        var byMe = pair.Me.SealFor(pair.Her, Photo(), [1]);
        var byHer = pair.Me.SealFor(pair.Her, Photo(), [2]);
        await pair.Her.Delivery.ReceiveAsync(byMe);
        await pair.Her.Delivery.ReceiveAsync(DeleteRequest.Seal(pair.Me.Keys, pair.Her.Keys.PublicKey, Envelope.MessageId(byMe)));
        var (_, received) = await pair.Her.Delivery.ReceiveAsync(byHer);
        await pair.Her.Vault.DeleteAsync(received!.Item!.Id);

        await pair.Her.Delivery.ReceiveAsync(byMe);
        await pair.Her.Delivery.ReceiveAsync(byHer);

        Assert.Empty(await pair.Her.Vault.ListAsync());
    }

    [Fact]
    public async Task Refusals_are_shown_on_the_sent_copy()
    {
        using var pair = new Pair();
        await using var server = pair.StartHer();
        await pair.Me.Delivery.SendAsync(pair.HerContact, Photo(), [1]);
        pair.Her.Contacts.Remove(pair.Her.Contacts.List()[0].Id);
        var item = Assert.Single(await pair.Me.Vault.ListAsync());

        await pair.Me.Delivery.DeleteForBothAsync(pair.HerContact, item.MessageId!);

        Assert.Equal(SentStatus.DeleteRefused, Assert.Single(await pair.Me.Vault.ListAsync()).Sent);
    }

    [Fact]
    public async Task Works_through_the_relay_too()
    {
        using var pair = new Pair();
        var relay = new FakeRelay();
        var mine = new Messenger(pair.Me.Keys, pair.Me.Vault, pair.Me.Contacts, relay);
        var hers = new Messenger(pair.Her.Keys, pair.Her.Vault, pair.Her.Contacts, relay);

        await mine.SendAsync(pair.HerContact, Photo(), [1]);
        await hers.ReceiveAsync();
        var item = Assert.Single(await pair.Me.Vault.ListAsync());
        Assert.Equal(SentStatus.Uploaded, item.Sent);
        await mine.DeleteForBothAsync(pair.HerContact, item.MessageId!);
        var result = await hers.ReceiveAsync();

        Assert.Single(result.DeletedBy);
        Assert.Empty(await pair.Her.Vault.ListAsync());
        Assert.Empty(await pair.Me.Vault.ListAsync());
    }

    private sealed class Pair : IDisposable
    {
        private readonly TempDir _dir = new();
        private int _port;

        public Pair()
        {
            Me = new TestDevice(Path.Combine(_dir.Path, "me"), 1);
            Her = new TestDevice(Path.Combine(_dir.Path, "her"), 2);
            Her.Contacts.Add("Ryu", Me.Keys.ContactCode);

            // Reserva un puerto libre para que "ella" vuelva siempre al mismo.
            var probe = new System.Net.Sockets.TcpListener(System.Net.IPAddress.Loopback, 0);
            probe.Start();
            _port = ((System.Net.IPEndPoint)probe.LocalEndpoint).Port;
            probe.Stop();
            HerContact = Me.Contacts.Add("Ella", ContactCode.Encode(Her.Keys.PublicKey, $"127.0.0.1:{_port}"));
        }

        public string Root => _dir.Path;

        public TestDevice Me { get; }

        public TestDevice Her { get; }

        public Contact HerContact { get; }

        public InboxServer StartHer()
        {
            var server = Her.CreateServer(_port);
            server.Start();
            return server;
        }

        public void Dispose()
        {
            Me.Dispose();
            Her.Dispose();
            _dir.Dispose();
        }
    }

    private sealed class FakeRelay : IRelayClient
    {
        private readonly List<(string Mailbox, Guid Id, byte[] Data)> _blobs = [];

        public Task UploadAsync(string mailboxId, byte[] envelope, CancellationToken ct = default)
        {
            _blobs.Add((mailboxId, Guid.NewGuid(), envelope));
            return Task.CompletedTask;
        }

        public Task<IReadOnlyList<PendingBlob>> ListAsync(string mailboxId, CancellationToken ct = default)
            => Task.FromResult<IReadOnlyList<PendingBlob>>(
                _blobs.Where(b => b.Mailbox == mailboxId).Select(b => new PendingBlob(b.Id, b.Data.Length, DateTimeOffset.UtcNow)).ToList());

        public Task<byte[]> DownloadAsync(string mailboxId, Guid blobId, CancellationToken ct = default)
            => Task.FromResult(_blobs.First(b => b.Id == blobId).Data);

        public Task DeleteAsync(string mailboxId, Guid blobId, CancellationToken ct = default)
        {
            _blobs.RemoveAll(b => b.Id == blobId);
            return Task.CompletedTask;
        }
    }
}
