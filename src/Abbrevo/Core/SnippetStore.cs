using System.Text;
using System.Text.Json;

namespace Abbrevo.Core;

/// <summary>
/// Loads and saves the snippet library as JSON. Optional at-rest encryption via an injected
/// protect/unprotect pair (DPAPI on Windows). Writes are atomic (temp file + replace).
/// </summary>
public sealed class SnippetStore
{
    private const string EncryptedPrefix = "TXEXP-DPAPI1:";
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

    public SnippetLibrary Load() => File.Exists(_path) ? LoadFrom(_path) : SnippetLibrary.CreateDefault();

    /// <summary>Reads a library file (plain or encrypted), e.g. a backup. Throws if it is not a valid library.</summary>
    public SnippetLibrary LoadFrom(string path)
    {
        string raw = File.ReadAllText(path, Encoding.UTF8);
        if (raw.StartsWith(EncryptedPrefix, StringComparison.Ordinal))
        {
            if (_unprotect == null) throw new InvalidOperationException("Snippet file is encrypted but no decryptor is available.");
            var bytes = _unprotect(Convert.FromBase64String(raw[EncryptedPrefix.Length..].Trim()));
            raw = Encoding.UTF8.GetString(bytes);
        }
        var lib = JsonSerializer.Deserialize<SnippetLibrary>(raw, Json) ?? SnippetLibrary.CreateDefault();
        lib.Settings ??= new AppSettings();
        lib.Snippets ??= new List<Snippet>();
        return lib;
    }

    public void Save(SnippetLibrary lib)
    {
        Directory.CreateDirectory(System.IO.Path.GetDirectoryName(_path)!);
        string json = JsonSerializer.Serialize(lib, Json);
        string content = json;
        if (lib.Settings.Encrypt)
        {
            if (_protect == null) throw new InvalidOperationException("Encryption requested but no encryptor is available.");
            content = EncryptedPrefix + Convert.ToBase64String(_protect(Encoding.UTF8.GetBytes(json)));
        }
        string tmp = _path + ".tmp";
        File.WriteAllText(tmp, content, new UTF8Encoding(false));
        if (File.Exists(_path)) File.Replace(tmp, _path, _path + ".bak", ignoreMetadataErrors: true);
        else File.Move(tmp, _path);
        // Keep a backup only when it is not plaintext of an encrypted library.
        if (lib.Settings.Encrypt && File.Exists(_path + ".bak") && !File.ReadAllText(_path + ".bak").StartsWith(EncryptedPrefix))
            File.Delete(_path + ".bak");
    }
}
