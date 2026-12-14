using System.Security.Cryptography;
using System.Text;

namespace Abbrevo.Core;

/// <summary>
/// Master-password encryption: PBKDF2-HMAC-SHA256 (600,000 rounds, random 16-byte salt) derives a 256-bit key;
/// AES-256-GCM encrypts and authenticates (a wrong password or a changed file fails to open, never decrypts to junk).
/// Blob: "AB" | version 1 | iterations (4, LE) | salt (16) | nonce (12) | tag (16) | ciphertext.
/// </summary>
public sealed class PasswordKey
{
    public const int Iterations = 600_000, SaltSize = 16, KeySize = 32, NonceSize = 12, TagSize = 16;
    private const int HeaderSize = 3 + 4 + SaltSize;

    public byte[] Salt { get; }
    public int Rounds { get; }
    private readonly byte[] _key;

    private PasswordKey(byte[] key, byte[] salt, int rounds) { _key = key; Salt = salt; Rounds = rounds; }

    /// <summary>A new key with a fresh salt (setting or changing the password).</summary>
    public static PasswordKey Create(string password, int rounds = Iterations)
    {
        var salt = RandomNumberGenerator.GetBytes(SaltSize);
        return new PasswordKey(Derive(password, salt, rounds), salt, rounds);
    }

    private static byte[] Derive(string password, byte[] salt, int rounds) =>
        Rfc2898DeriveBytes.Pbkdf2(Encoding.UTF8.GetBytes(password), salt, rounds, HashAlgorithmName.SHA256, KeySize);

    /// <summary>True if this password produces this key (checked in constant time).</summary>
    public bool Matches(string password) => CryptographicOperations.FixedTimeEquals(Derive(password, Salt, Rounds), _key);

    public static bool IsBlob(ReadOnlySpan<byte> blob) => blob.Length >= HeaderSize + NonceSize + TagSize && blob[0] == (byte)'A' && blob[1] == (byte)'B' && blob[2] == 1;

    public byte[] Encrypt(byte[] plain)
    {
        var nonce = RandomNumberGenerator.GetBytes(NonceSize);
        var tag = new byte[TagSize];
        var ct = new byte[plain.Length];
        using (var gcm = new AesGcm(_key, TagSize)) gcm.Encrypt(nonce, plain, ct, tag, Header(Salt, Rounds));
        return Concat(Header(Salt, Rounds), nonce, tag, ct);
    }

    /// <summary>Decrypts with this key if the blob was made with the same salt; otherwise false.</summary>
    public bool TryDecrypt(byte[] blob, out byte[] plain)
    {
        plain = Array.Empty<byte>();
        if (!IsBlob(blob) || !blob.AsSpan(7, SaltSize).SequenceEqual(Salt)) return false;
        return Open(_key, blob, out plain);
    }

    /// <summary>Derives the key from the password and decrypts. Returns the key so later saves don't re-derive.</summary>
    public static PasswordKey? TryUnlock(byte[] blob, string password, out byte[] plain)
    {
        plain = Array.Empty<byte>();
        if (!IsBlob(blob)) return null;
        int rounds = BitConverter.ToInt32(blob, 3);
        if (rounds < 10_000 || rounds > 10_000_000) return null;
        var salt = blob.AsSpan(7, SaltSize).ToArray();
        var key = Derive(password, salt, rounds);
        return Open(key, blob, out plain) ? new PasswordKey(key, salt, rounds) : null;
    }

    private static bool Open(byte[] key, byte[] blob, out byte[] plain)
    {
        plain = Array.Empty<byte>();
        int n = HeaderSize, t = n + NonceSize, c = t + TagSize;
        var result = new byte[blob.Length - c];
        try
        {
            using var gcm = new AesGcm(key, TagSize);
            gcm.Decrypt(blob.AsSpan(n, NonceSize), blob.AsSpan(c), blob.AsSpan(t, TagSize), result, blob.AsSpan(0, HeaderSize));
        }
        catch (CryptographicException) { return false; } // wrong password or tampered
        plain = result;
        return true;
    }

    private static byte[] Header(byte[] salt, int rounds) => Concat(new byte[] { (byte)'A', (byte)'B', 1 }, BitConverter.GetBytes(rounds), salt);

    private static byte[] Concat(params byte[][] parts)
    {
        var r = new byte[parts.Sum(p => p.Length)];
        int o = 0;
        foreach (var p in parts) { p.CopyTo(r, o); o += p.Length; }
        return r;
    }
}
