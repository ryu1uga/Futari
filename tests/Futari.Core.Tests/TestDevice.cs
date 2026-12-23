using Futari.Core.Contacts;
using Futari.Core.Crypto;
using Futari.Core.Direct;
using Futari.Core.Vault;

namespace Futari.Core.Tests;

/// <summary>Una "PC" de prueba con su bóveda y contactos en una carpeta temporal.</summary>
internal sealed class TestDevice : IDisposable
{
    public TestDevice(string root, byte machineSeed)
    {
        Root = root;
        Keys = DeviceKeyStore.LoadOrCreate(Path.Combine(root, "device.json"), new FakeKeyProtector(machineSeed: machineSeed));
        Vault = new FileVault(Path.Combine(root, "vault"), Keys);
        Contacts = new ContactBook(Path.Combine(root, "contacts.bin"), Keys);
        Delivery = new DirectDelivery(Keys, Vault, Contacts, new Outbox(Path.Combine(root, "outbox")), new DirectClient());
    }

    public string Root { get; }

    public DeviceKeyStore Keys { get; }

    public FileVault Vault { get; }

    public ContactBook Contacts { get; }

    public DirectDelivery Delivery { get; }

    public InboxServer CreateServer(int port = 0, long maxEnvelopeBytes = DirectProtocol.MaxEnvelopeBytes)
        => new(port, async (envelope, ct) => (await Delivery.ReceiveAsync(envelope, ct)).Status, maxEnvelopeBytes);

    public byte[] SealFor(TestDevice recipient, EnvelopeMetadata metadata, byte[] media)
        => Envelope.Seal(Keys.PrivateKey, recipient.Keys.PublicKey, metadata, media);

    public void Dispose() => Keys.Dispose();
}
