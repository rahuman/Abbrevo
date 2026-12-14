using System.Text;
using System.Text.Json;

namespace Abbrevo.Core;

/// <summary>
/// Loads and saves the snippet library as JSON. At-rest encryption: Windows account (DPAPI, injected) or a
/// master password (<see cref="PasswordKey"/>). Writes are atomic (temp file + replace).
/// </summary>
public sealed class SnippetStore
{
    private const string DpapiPrefix = "TXEXP-DPAPI1:", PasswordPrefix = "ABBREVO-PW1:";
    private static readonly JsonSerializerOptions Json = new() { WriteIndented = true };

    private readonly string _path;
    private readonly Func<byte[], byte[]>? _protect;
    private readonly Func<byte[], byte[]>? _unprotect;

    public SnippetStore(string path, Func<byte[], byte[]>? protect = null, Func<byte[], byte[]>? unprotect = null)
    {
        _path = path;
        _protect = protect;
        _unprotect = unprotect;
    }

    public string Path => _path;

    /// <summary>Master-password key, once unlocked or set. Held in memory only.</summary>
    public PasswordKey? Key { get; set; }

    /// <summary>
    /// Asks for the master password. Argument: which file and whether the last try was wrong.
    /// Return null to give up (load then throws <see cref="OperationCanceledException"/>).
    /// </summary>
    public Func<string, bool, string?>? AskPassword { get; set; }

    public SnippetLibrary Load() => File.Exists(_path) ? LoadFrom(_path) : SnippetLibrary.CreateDefault();

    public static bool IsPasswordFile(string path) =>
        File.Exists(path) && File.ReadAllText(path, Encoding.UTF8).StartsWith(PasswordPrefix, StringComparison.Ordinal);

    /// <summary>Reads a library file (plain or encrypted), e.g. a backup. Throws if it is not a valid library.</summary>
    public SnippetLibrary LoadFrom(string path)
    {
        string raw = File.ReadAllText(path, Encoding.UTF8);
        if (raw.StartsWith(DpapiPrefix, StringComparison.Ordinal))
        {
            if (_unprotect == null) throw new InvalidOperationException("Snippet file is encrypted but no decryptor is available.");
            raw = Encoding.UTF8.GetString(_unprotect(Convert.FromBase64String(raw[DpapiPrefix.Length..].Trim())));
        }
        else if (raw.StartsWith(PasswordPrefix, StringComparison.Ordinal))
            raw = Encoding.UTF8.GetString(OpenWithPassword(Convert.FromBase64String(raw[PasswordPrefix.Length..].Trim()), path));

        var lib = JsonSerializer.Deserialize<SnippetLibrary>(raw, Json) ?? SnippetLibrary.CreateDefault();
        lib.Settings ??= new AppSettings();
        lib.Snippets ??= new List<Snippet>();
        if (lib.Settings.Encrypt && lib.Settings.Encryption == Encryption.None) lib.Settings.Encryption = Encryption.WindowsAccount; // upgrade
        return lib;
    }

    private byte[] OpenWithPassword(byte[] blob, string path)
    {
        if (Key != null && Key.TryDecrypt(blob, out var plain)) return plain; // same password and salt as now
        bool wrong = false;
        while (true)
        {
            var pw = AskPassword?.Invoke(path, wrong);
            if (pw == null) throw new OperationCanceledException("The master password was not entered.");
            var key = PasswordKey.TryUnlock(blob, pw, out plain);
            if (key != null)
            {
                if (string.Equals(System.IO.Path.GetFullPath(path), System.IO.Path.GetFullPath(_path), StringComparison.OrdinalIgnoreCase)) Key = key;
                return plain;
            }
            wrong = true;
        }
    }

    /// <summary>Encrypts bytes the way the library is set to (used for saved clipboard history). Null = can't.</summary>
    public byte[]? Protect(byte[] data, Encryption mode) => mode switch
    {
        Encryption.MasterPassword => Key?.Encrypt(data),
        _ => _protect?.Invoke(data),
    };

    /// <summary>Opens bytes made by <see cref="Protect"/> (either kind). Throws if it can't.</summary>
    public byte[] Unprotect(byte[] data)
    {
        if (PasswordKey.IsBlob(data))
            return Key != null && Key.TryDecrypt(data, out var plain) ? plain : throw new InvalidOperationException("Locked with another master password.");
        return _unprotect?.Invoke(data) ?? throw new InvalidOperationException("No decryptor.");
    }

    public void Save(SnippetLibrary lib)
    {
        Directory.CreateDirectory(System.IO.Path.GetDirectoryName(_path)!);
        var mode = lib.Settings.Encryption;
        lib.Settings.Encrypt = mode == Encryption.WindowsAccount; // what older versions read
        string json = JsonSerializer.Serialize(lib, Json);
        string content = mode switch
        {
            Encryption.WindowsAccount => DpapiPrefix + Convert.ToBase64String(
                (_protect ?? throw new InvalidOperationException("Encryption requested but no encryptor is available."))(Encoding.UTF8.GetBytes(json))),
            Encryption.MasterPassword => PasswordPrefix + Convert.ToBase64String(
                (Key ?? throw new InvalidOperationException("No master password is set.")).Encrypt(Encoding.UTF8.GetBytes(json))),
            _ => json,
        };
        string tmp = _path + ".tmp";
        File.WriteAllText(tmp, content, new UTF8Encoding(false));
        if (File.Exists(_path)) File.Replace(tmp, _path, _path + ".bak", ignoreMetadataErrors: true);
        else File.Move(tmp, _path);
        // The .bak holds the previous version: drop it if it is less protected than the file now is.
        string bak = _path + ".bak";
        if (mode != Encryption.None && File.Exists(bak))
        {
            string prefix = mode == Encryption.MasterPassword ? PasswordPrefix : DpapiPrefix;
            if (!File.ReadAllText(bak).StartsWith(prefix, StringComparison.Ordinal)) File.Delete(bak);
        }
    }
}
