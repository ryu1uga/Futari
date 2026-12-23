using System.Security.Cryptography;
using Android.Runtime;
using Android.Security.Keystore;
using Futari.Core.Crypto;
using Java.Security;
using Javax.Crypto;
using Javax.Crypto.Spec;
using CipherMode = Javax.Crypto.CipherMode;

namespace Futari.Droid;

/// <summary>
/// Protege el secreto maestro con una clave AES-256 del Android Keystore. La clave no se puede exportar:
/// la bóveda solo se abre en este celular. Formato: iv(12) | texto cifrado con su tag.
/// </summary>
public sealed class KeystoreKeyProtector : IKeyProtector
{
    private const string Provider = "AndroidKeyStore";
    private const string Alias = "futari-master-wrap-v1";
    private const string Transformation = "AES/GCM/NoPadding";
    private const int IvSize = 12;
    private const int TagBits = 128;

    public string Name => "android-keystore-v1";

    public bool IsHardwareBacked { get; private set; }

    public byte[] Protect(ReadOnlySpan<byte> secret)
    {
        try
        {
            var key = FindKey() ?? CreateKey();
            IsHardwareBacked = CheckHardware(key);

            // El Keystore elige el IV: no deja pasar uno propio al cifrar.
            using var cipher = Cipher.GetInstance(Transformation)!;
            cipher.Init(CipherMode.EncryptMode, key);
            var box = cipher.DoFinal(secret.ToArray())!;
            var iv = cipher.GetIV()!;
            if (iv.Length != IvSize)
            {
                throw new CryptographicException("El Keystore devolvió un IV inesperado.");
            }

            return [.. iv, .. box];
        }
        catch (Java.Lang.Exception ex)
        {
            throw new CryptographicException($"El Keystore de Android no pudo proteger la clave: {ex.Message}", ex);
        }
    }

    public byte[] Unprotect(ReadOnlySpan<byte> protectedSecret)
    {
        try
        {
            var key = FindKey()
                ?? throw new CryptographicException("No se encontró la clave de Futari en este celular.");
            IsHardwareBacked = CheckHardware(key);

            using var cipher = Cipher.GetInstance(Transformation)!;
            using var parameters = new GCMParameterSpec(TagBits, protectedSecret[..IvSize].ToArray());
            cipher.Init(CipherMode.DecryptMode, key, parameters);
            return cipher.DoFinal(protectedSecret[IvSize..].ToArray())!;
        }
        catch (Java.Lang.Exception ex)
        {
            throw new CryptographicException($"El Keystore de Android no pudo abrir la clave: {ex.Message}", ex);
        }
    }

    private static IKey? FindKey()
    {
        var store = KeyStore.GetInstance(Provider)!;
        store.Load(null);
        return store.GetKey(Alias, null);
    }

    private static IKey CreateKey()
    {
        var spec = new KeyGenParameterSpec.Builder(Alias, KeyStorePurpose.Encrypt | KeyStorePurpose.Decrypt)
            .SetBlockModes("GCM")!
            .SetEncryptionPaddings("NoPadding")!
            .SetKeySize(256)!
            .Build()!;
        var generator = KeyGenerator.GetInstance("AES", Provider)!;
        generator.Init(spec);
        return generator.GenerateKey()!;
    }

    private static bool CheckHardware(IKey key)
    {
        try
        {
            var factory = SecretKeyFactory.GetInstance(key.Algorithm, Provider)!;
            var info = factory.GetKeySpec(key.JavaCast<ISecretKey>(), Java.Lang.Class.FromType(typeof(KeyInfo)));
#pragma warning disable CA1422 // Obsoleto desde Android 12, pero sigue funcionando y cubre también Android 9 a 11.
            return info.JavaCast<KeyInfo>()!.IsInsideSecureHardware;
#pragma warning restore CA1422
        }
        catch (Java.Lang.Exception)
        {
            return false; // Solo afecta al texto que se muestra.
        }
    }
}
