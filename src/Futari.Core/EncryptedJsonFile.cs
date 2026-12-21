using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Futari.Core.Crypto;

namespace Futari.Core;

/// <summary>Archivo JSON cifrado con una clave del dispositivo.</summary>
internal sealed class EncryptedJsonFile<T>(string path, byte[] key, string purpose)
    where T : class
{
    private readonly byte[] _aad = Encoding.ASCII.GetBytes(purpose);

    public T? Read()
    {
        if (!File.Exists(path))
        {
            return null;
        }

        var json = AeadBox.Open(key, File.ReadAllBytes(path), _aad);
        try
        {
            return JsonSerializer.Deserialize<T>(json, Envelope.JsonOptions);
        }
        finally
        {
            CryptographicOperations.ZeroMemory(json);
        }
    }

    public void Write(T value)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(path))!);
        var json = JsonSerializer.SerializeToUtf8Bytes(value, Envelope.JsonOptions);
        try
        {
            AtomicFile.WriteAllBytes(path, AeadBox.Seal(key, json, _aad));
        }
        finally
        {
            CryptographicOperations.ZeroMemory(json);
        }
    }
}
