using Futari.Core.Crypto;

namespace Futari.Core.Tests;

/// <summary>Protector de prueba: simula una "PC" con una clave fija en memoria.</summary>
internal sealed class FakeKeyProtector(string name = "fake", byte machineSeed = 7) : IKeyProtector
{
    private readonly byte[] _key = Enumerable.Repeat(machineSeed, AeadBox.KeySize).ToArray();

    public string Name => name;

    public bool IsHardwareBacked => false;

    public byte[] Protect(ReadOnlySpan<byte> secret) => AeadBox.Seal(_key, secret);

    public byte[] Unprotect(ReadOnlySpan<byte> protectedSecret) => AeadBox.Open(_key, protectedSecret);
}
