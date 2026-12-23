using System.Buffers.Binary;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace Futari.Core.Crypto;

/// <summary>
/// Sobre cifrado que una PC envía a otra.
///
/// Formato v2:
///   version (1 byte = 0x02)
///   clave pública efímera P-256 sin comprimir (65 bytes: 0x04 | X | Y)
///   clave pública del remitente P-256 sin comprimir (65 bytes)
///   nonce (12) | tag (16) | ciphertext
///
/// Clave AES = HKDF-SHA256(
///   ikm  = ECDH(efímera, destinatario) | ECDH(remitente, destinatario),
///   salt = efímera | remitente | destinatario,
///   info = "futari/envelope/v2").
/// El segundo ECDH prueba que el sobre lo armó quien tiene la clave privada del remitente.
/// Datos asociados (AAD) = encabezado completo (version | efímera | remitente).
/// Texto plano = largo del JSON de metadatos (uint32 big-endian) | JSON UTF-8 | bytes del archivo.
/// </summary>
public static class Envelope
{
    public const byte Version2 = 0x02;
    public const int PublicKeySize = 65;
    public const int HeaderSize = 1 + PublicKeySize + PublicKeySize;

    private static readonly byte[] Info = Encoding.ASCII.GetBytes("futari/envelope/v2");

    internal static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);

    /// <summary>Cifra un archivo de parte del remitente para la clave pública del destinatario.</summary>
    public static byte[] Seal(ECDiffieHellman senderKey, ReadOnlySpan<byte> recipientPublicKey, EnvelopeMetadata metadata, ReadOnlySpan<byte> media)
    {
        using var recipient = ImportPublicKey(recipientPublicKey);
        using var ephemeral = ECDiffieHellman.Create(ECCurve.NamedCurves.nistP256);
        var ephemeralPublic = ExportPublicKey(ephemeral);
        var senderPublic = ExportPublicKey(senderKey);

        var key = DeriveKey(
            ephemeral.DeriveRawSecretAgreement(recipient.PublicKey),
            senderKey.DeriveRawSecretAgreement(recipient.PublicKey),
            ephemeralPublic,
            senderPublic,
            recipientPublicKey);
        var header = BuildHeader(ephemeralPublic, senderPublic);
        var plaintext = BuildPlaintext(metadata, media);
        try
        {
            var box = AeadBox.Seal(key, plaintext, header);
            var output = new byte[header.Length + box.Length];
            header.CopyTo(output, 0);
            box.CopyTo(output, header.Length);
            return output;
        }
        finally
        {
            CryptographicOperations.ZeroMemory(key);
            CryptographicOperations.ZeroMemory(plaintext);
        }
    }

    /// <summary>
    /// Descifra un sobre con la clave privada del destinatario. Devuelve la clave pública del remitente,
    /// que el que llama debe comparar con sus contactos.
    /// </summary>
    /// <exception cref="CryptographicException">Si el sobre no es para esta PC o fue alterado.</exception>
    public static OpenedEnvelope Open(ECDiffieHellman recipientKey, ReadOnlySpan<byte> envelope)
    {
        if (envelope.Length < HeaderSize + AeadBox.Overhead)
        {
            throw new CryptographicException("El sobre es demasiado corto.");
        }

        if (envelope[0] != Version2)
        {
            throw new CryptographicException($"Versión de sobre no soportada: {envelope[0]}.");
        }

        var header = envelope[..HeaderSize];
        var ephemeralPublic = envelope.Slice(1, PublicKeySize);
        var senderPublic = envelope.Slice(1 + PublicKeySize, PublicKeySize);
        using var ephemeral = ImportPublicKey(ephemeralPublic);
        using var sender = ImportPublicKey(senderPublic);
        var recipientPublic = ExportPublicKey(recipientKey);

        var key = DeriveKey(
            recipientKey.DeriveRawSecretAgreement(ephemeral.PublicKey),
            recipientKey.DeriveRawSecretAgreement(sender.PublicKey),
            ephemeralPublic,
            senderPublic,
            recipientPublic);
        byte[]? plaintext = null;
        try
        {
            plaintext = AeadBox.Open(key, envelope[HeaderSize..], header);
            var (metadata, media) = ParsePlaintext(plaintext);
            return new OpenedEnvelope(senderPublic.ToArray(), metadata, media);
        }
        finally
        {
            CryptographicOperations.ZeroMemory(key);
            if (plaintext is not null)
            {
                CryptographicOperations.ZeroMemory(plaintext);
            }
        }
    }

    /// <summary>Identificador de un envío: el SHA-256 del sobre. Los dos dispositivos lo calculan igual.</summary>
    public static string MessageId(ReadOnlySpan<byte> envelope) => Convert.ToBase64String(SHA256.HashData(envelope));

    public static byte[] ExportPublicKey(ECDiffieHellman key)
    {
        var p = key.ExportParameters(includePrivateParameters: false);
        var output = new byte[PublicKeySize];
        output[0] = 0x04;
        p.Q.X!.CopyTo(output, 1);
        p.Q.Y!.CopyTo(output, 33);
        return output;
    }

    public static ECDiffieHellman ImportPublicKey(ReadOnlySpan<byte> publicKey)
    {
        if (publicKey.Length != PublicKeySize || publicKey[0] != 0x04)
        {
            throw new CryptographicException("Clave pública P-256 inválida (se espera formato sin comprimir de 65 bytes).");
        }

        var parameters = new ECParameters
        {
            Curve = ECCurve.NamedCurves.nistP256,
            Q = new ECPoint { X = publicKey.Slice(1, 32).ToArray(), Y = publicKey.Slice(33, 32).ToArray() },
        };
        parameters.Validate();
        return ECDiffieHellman.Create(parameters);
    }

    /// <summary>Huella corta para verificar a ojo que la clave registrada es la correcta.</summary>
    public static string Fingerprint(ReadOnlySpan<byte> publicKey)
    {
        var hash = SHA256.HashData(publicKey);
        var hex = Convert.ToHexString(hash.AsSpan(0, 8));
        return string.Join('-', Enumerable.Range(0, 4).Select(i => hex.Substring(i * 4, 4)));
    }

    private static byte[] DeriveKey(byte[] ephemeralShared, byte[] staticShared, ReadOnlySpan<byte> ephemeralPublic, ReadOnlySpan<byte> senderPublic, ReadOnlySpan<byte> recipientPublic)
    {
        var ikm = new byte[ephemeralShared.Length + staticShared.Length];
        ephemeralShared.CopyTo(ikm, 0);
        staticShared.CopyTo(ikm, ephemeralShared.Length);

        var salt = new byte[PublicKeySize * 3];
        ephemeralPublic.CopyTo(salt);
        senderPublic.CopyTo(salt.AsSpan(PublicKeySize));
        recipientPublic.CopyTo(salt.AsSpan(PublicKeySize * 2));
        try
        {
            return HKDF.DeriveKey(HashAlgorithmName.SHA256, ikm, AeadBox.KeySize, salt, Info);
        }
        finally
        {
            CryptographicOperations.ZeroMemory(ephemeralShared);
            CryptographicOperations.ZeroMemory(staticShared);
            CryptographicOperations.ZeroMemory(ikm);
        }
    }

    private static byte[] BuildHeader(ReadOnlySpan<byte> ephemeralPublic, ReadOnlySpan<byte> senderPublic)
    {
        var header = new byte[HeaderSize];
        header[0] = Version2;
        ephemeralPublic.CopyTo(header.AsSpan(1));
        senderPublic.CopyTo(header.AsSpan(1 + PublicKeySize));
        return header;
    }

    private static byte[] BuildPlaintext(EnvelopeMetadata metadata, ReadOnlySpan<byte> media)
    {
        var json = JsonSerializer.SerializeToUtf8Bytes(metadata, JsonOptions);
        var plaintext = new byte[4 + json.Length + media.Length];
        BinaryPrimitives.WriteUInt32BigEndian(plaintext, (uint)json.Length);
        json.CopyTo(plaintext, 4);
        media.CopyTo(plaintext.AsSpan(4 + json.Length));
        return plaintext;
    }

    private static (EnvelopeMetadata Metadata, byte[] Media) ParsePlaintext(ReadOnlySpan<byte> plaintext)
    {
        if (plaintext.Length < 4)
        {
            throw new CryptographicException("Contenido del sobre inválido.");
        }

        var jsonLength = BinaryPrimitives.ReadUInt32BigEndian(plaintext);
        if (jsonLength > plaintext.Length - 4)
        {
            throw new CryptographicException("Metadatos del sobre inválidos.");
        }

        var metadata = JsonSerializer.Deserialize<EnvelopeMetadata>(plaintext.Slice(4, (int)jsonLength), JsonOptions)
            ?? throw new CryptographicException("Metadatos del sobre vacíos.");
        var media = plaintext[(4 + (int)jsonLength)..].ToArray();
        return (metadata, media);
    }
}

/// <summary>Metadatos que viajan cifrados dentro del sobre.</summary>
/// <param name="Spoiler">Se muestra tapado hasta que quien lo recibe pide verlo. Las versiones anteriores lo ignoran.</param>
public sealed record EnvelopeMetadata(string Kind, string MimeType, DateTimeOffset SentAt, string? Caption = null, bool Spoiler = false);

public sealed record OpenedEnvelope(byte[] SenderPublicKey, EnvelopeMetadata Metadata, byte[] Media);
