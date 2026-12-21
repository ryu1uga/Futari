using System.Security.Cryptography;
using Futari.Core.Crypto;

namespace Futari.Core.Tests;

public class EnvelopeTests
{
    private static readonly EnvelopeMetadata Metadata =
        new("photo", "image/jpeg", DateTimeOffset.Parse("2026-12-20T10:00:00Z"), "hola");

    [Fact]
    public void Seal_then_open_returns_media_metadata_and_sender()
    {
        using var sender = NewKey();
        using var recipient = NewKey();
        var media = RandomNumberGenerator.GetBytes(5000);

        var envelope = Envelope.Seal(sender, Envelope.ExportPublicKey(recipient), Metadata, media);
        var opened = Envelope.Open(recipient, envelope);

        Assert.Equal(media, opened.Media);
        Assert.Equal(Metadata, opened.Metadata);
        Assert.Equal(Envelope.ExportPublicKey(sender), opened.SenderPublicKey);
    }

    [Fact]
    public void Tampered_envelope_is_rejected()
    {
        using var sender = NewKey();
        using var recipient = NewKey();
        var envelope = Envelope.Seal(sender, Envelope.ExportPublicKey(recipient), Metadata, new byte[100]);
        envelope[^1] ^= 1;

        Assert.ThrowsAny<CryptographicException>(() => Envelope.Open(recipient, envelope));
    }

    [Fact]
    public void Swapping_the_sender_key_in_the_header_is_rejected()
    {
        using var sender = NewKey();
        using var impostor = NewKey();
        using var recipient = NewKey();
        var envelope = Envelope.Seal(sender, Envelope.ExportPublicKey(recipient), Metadata, new byte[100]);

        Envelope.ExportPublicKey(impostor).CopyTo(envelope, 1 + Envelope.PublicKeySize);

        Assert.ThrowsAny<CryptographicException>(() => Envelope.Open(recipient, envelope));
    }

    [Fact]
    public void Envelope_for_another_device_is_rejected()
    {
        using var sender = NewKey();
        using var recipient = NewKey();
        using var other = NewKey();
        var envelope = Envelope.Seal(sender, Envelope.ExportPublicKey(recipient), Metadata, new byte[100]);

        Assert.ThrowsAny<CryptographicException>(() => Envelope.Open(other, envelope));
    }

    private static ECDiffieHellman NewKey() => ECDiffieHellman.Create(ECCurve.NamedCurves.nistP256);
}
