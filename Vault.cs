using System;
using System.IO;
using System.Collections.Generic;
using System.Security.Cryptography;
using System.Text.Json;

namespace Keynest;

public record Entry(string Service, string Name, string Key, string Category, DateTime? Expiry);

sealed class Vault(string path) : IDisposable
{
    byte[]? entropy;
    byte[] salt = [];
    public List<Entry> Entries { get; private set; } = [];
    public bool Exists => File.Exists(path);

    public void Open(string pin, bool create)
    {
        Dispose();
        if (pin.Length != 4 || !Array.TrueForAll(pin.ToCharArray(), char.IsAsciiDigit))
            throw new ArgumentException("Enter four digits.");
        var data = create ? RandomNumberGenerator.GetBytes(32) : File.ReadAllBytes(path);
        if (data.Length < 32) throw new InvalidDataException();
        salt = data[..32];
        var secret = Rfc2898DeriveBytes.Pbkdf2(pin, salt, 600000, HashAlgorithmName.SHA256, 32);
        try
        {
            if (create) Write([], secret, false);
            else
            {
                var clear = ProtectedData.Unprotect(data[32..], secret, DataProtectionScope.CurrentUser);
                try { Entries = JsonSerializer.Deserialize<List<Entry>>(clear) ?? throw new InvalidDataException(); }
                finally { CryptographicOperations.ZeroMemory(clear); }
            }
            entropy = secret;
        }
        catch { CryptographicOperations.ZeroMemory(secret); throw; }
    }

    public void Save(List<Entry> updated)
    {
        Write(updated, entropy ?? throw new InvalidOperationException(), true);
        Entries = updated;
    }

    void Write(List<Entry> entries, byte[] secret, bool replace)
    {
        var clear = JsonSerializer.SerializeToUtf8Bytes(entries);
        var tmp = path + ".tmp";
        try
        {
            var blob = ProtectedData.Protect(clear, secret, DataProtectionScope.CurrentUser);
            using (var file = File.Create(tmp))
            {
                file.Write(salt);
                file.Write(blob);
                file.Flush(true);
            }
            if (replace) File.Replace(tmp, path, null);
            else File.Move(tmp, path);
        }
        finally { CryptographicOperations.ZeroMemory(clear); File.Delete(tmp); }
    }

    public void Dispose()
    {
        if (entropy != null) CryptographicOperations.ZeroMemory(entropy);
        entropy = null;
        Entries.Clear();
    }
}
