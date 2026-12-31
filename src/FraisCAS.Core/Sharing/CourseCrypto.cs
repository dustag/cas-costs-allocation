using System.Buffers.Text;
using System.Security.Cryptography;
using System.Text;

namespace FraisCAS.Core.Sharing;

/// <summary>
/// End-to-end encryption of the private parts of a shared course (names, contacts, texts), and the random keys and
/// tokens of the sharing links.
/// </summary>
/// <remarks>
/// AES-256-CBC with HMAC-SHA256 over the IV and the ciphertext (encrypt-then-MAC): both run on every MAUI target,
/// whereas AesGcm is not available on iOS. The encryption and MAC keys are derived from the link key with HMAC, so a
/// single 32-byte key travels in the link.
/// </remarks>
public static class CourseCrypto
{
    /// <summary>Format version written as the first byte of every ciphertext.</summary>
    private const byte Version = 1;

    /// <summary>Size of a key, in bytes (256 bits).</summary>
    public const int KeySize = 32;

    /// <summary>Size of an access token, in bytes (128 bits).</summary>
    private const int TokenSize = 16;

    /// <summary>Size of the AES block and IV, in bytes.</summary>
    private const int IvSize = 16;

    /// <summary>Size of the HMAC-SHA256 tag, in bytes.</summary>
    private const int TagSize = 32;

    /// <summary>Creates a new random key.</summary>
    /// <returns>The key, base64url (43 characters).</returns>
    public static string NewKey() => Base64Url.EncodeToString(RandomNumberGenerator.GetBytes(KeySize));

    /// <summary>Creates a new random access token.</summary>
    /// <returns>The token, base64url (22 characters).</returns>
    public static string NewToken() => Base64Url.EncodeToString(RandomNumberGenerator.GetBytes(TokenSize));

    /// <summary>Computes the hash of a token, as stored by the server (which never stores the token itself).</summary>
    /// <param name="token">The token.</param>
    /// <returns>The SHA-256 of the token's UTF-8 bytes, in lowercase hexadecimal.</returns>
    public static string HashToken(string token) =>
        Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(token)));

    /// <summary>Encrypts a text.</summary>
    /// <param name="plainText">The text (JSON).</param>
    /// <param name="key">The key, base64url.</param>
    /// <returns>The version, IV, ciphertext and tag, base64url.</returns>
    /// <exception cref="ArgumentException">The key is not a valid 32-byte key.</exception>
    public static string Encrypt(string plainText, string key)
    {
        var (encKey, macKey) = DeriveKeys(key);
        using var aes = Aes.Create();
        aes.Key = encKey;
        var iv = RandomNumberGenerator.GetBytes(IvSize);
        var cipher = aes.EncryptCbc(Encoding.UTF8.GetBytes(plainText), iv);

        var result = new byte[1 + IvSize + cipher.Length + TagSize];
        result[0] = Version;
        iv.CopyTo(result, 1);
        cipher.CopyTo(result, 1 + IvSize);
        var tag = HMACSHA256.HashData(macKey, result.AsSpan(0, 1 + IvSize + cipher.Length));
        tag.CopyTo(result, 1 + IvSize + cipher.Length);
        return Base64Url.EncodeToString(result);
    }

    /// <summary>Decrypts a text encrypted by <see cref="Encrypt"/>, after checking that it was not altered.</summary>
    /// <param name="cipherText">The encrypted text, base64url.</param>
    /// <param name="key">The key, base64url.</param>
    /// <returns>The text.</returns>
    /// <exception cref="CryptographicException">Wrong key, unknown format, or altered data.</exception>
    /// <exception cref="ArgumentException">The key is not a valid 32-byte key.</exception>
    public static string Decrypt(string cipherText, string key)
    {
        var (encKey, macKey) = DeriveKeys(key);
        byte[] data;
        try
        {
            data = Base64Url.DecodeFromChars(cipherText);
        }
        catch (FormatException ex)
        {
            throw new CryptographicException("The encrypted data is not valid base64url.", ex);
        }
        if (data.Length < 1 + IvSize + IvSize + TagSize || data[0] != Version)
            throw new CryptographicException("Unknown encrypted data format.");

        var signed = data.AsSpan(0, data.Length - TagSize);
        var expected = HMACSHA256.HashData(macKey, signed);
        // Constant-time comparison: the check must not reveal how many bytes of the tag matched.
        if (!CryptographicOperations.FixedTimeEquals(expected, data.AsSpan(data.Length - TagSize)))
            throw new CryptographicException("Wrong key or altered data.");

        using var aes = Aes.Create();
        aes.Key = encKey;
        var plain = aes.DecryptCbc(data.AsSpan(1 + IvSize, data.Length - 1 - IvSize - TagSize), data.AsSpan(1, IvSize));
        return Encoding.UTF8.GetString(plain);
    }

    /// <summary>Derives the encryption key and the MAC key from a link key, so that the two are never the same.</summary>
    /// <param name="key">The link key, base64url.</param>
    /// <returns>The AES key and the HMAC key.</returns>
    /// <exception cref="ArgumentException">The key is not a valid 32-byte key.</exception>
    private static (byte[] EncKey, byte[] MacKey) DeriveKeys(string key)
    {
        byte[] master;
        try
        {
            master = Base64Url.DecodeFromChars(key);
        }
        catch (FormatException ex)
        {
            throw new ArgumentException("The key is not valid base64url.", nameof(key), ex);
        }
        if (master.Length != KeySize) throw new ArgumentException("The key must be 32 bytes long.", nameof(key));
        return (HMACSHA256.HashData(master, "FraisCAS enc"u8), HMACSHA256.HashData(master, "FraisCAS mac"u8));
    }
}
