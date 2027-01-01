using System.ComponentModel;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.Json;

namespace VisualGameStudio.ProjectSystem.Services;

/// <summary>
/// The passwords and tokens extensions keep through <c>context.secrets</c>.
/// <para>On Windows they are saved encrypted for the signed-in user. Elsewhere there is no such encryption here, so they
/// last until the IDE closes rather than being written down readable.</para>
/// <para>Every use reads the file again: another IDE that is open at the same time keeps its secrets there too. A file that
/// cannot be read throws, so that it is never replaced by one without the secrets in it.</para>
/// </summary>
public sealed class ExtensionSecretStore
{
    private readonly object _lock = new();
    private readonly string? _file;
    private Dictionary<string, Dictionary<string, string>> _secrets = new();

    /// <param name="file">Where to save them, or null to keep them in memory only.</param>
    public ExtensionSecretStore(string? file)
    {
        _file = OperatingSystem.IsWindows() ? file : null;
    }

    public string? Get(string extensionId, string key)
    {
        string? kept;
        lock (_lock)
        {
            using var _ = Open();
            if (!_secrets.TryGetValue(extensionId, out var own) || !own.TryGetValue(key, out kept)) return null;
        }
        return _file == null ? kept : Unprotect(kept);
    }

    public void Set(string extensionId, string key, string value)
    {
        var kept = _file == null ? value : Protect(value);
        lock (_lock)
        {
            using var _ = Open();
            if (!_secrets.TryGetValue(extensionId, out var own)) _secrets[extensionId] = own = new();
            own[key] = kept;
            Save();
        }
    }

    public void Remove(string extensionId, string key)
    {
        lock (_lock)
        {
            using var _ = Open();
            if (_secrets.TryGetValue(extensionId, out var own) && own.Remove(key)) Save();
        }
    }

    /// <summary>Takes the secrets as the file has them now. Other IDEs wait until the result is disposed.</summary>
    private IDisposable? Open()
    {
        if (_file == null) return null;
        Directory.CreateDirectory(Path.GetDirectoryName(_file)!);
        var held = Hold(_file + ".lock");
        try
        {
            _secrets = File.Exists(_file)
                ? JsonSerializer.Deserialize<Dictionary<string, Dictionary<string, string>>>(File.ReadAllText(_file)) ?? new()
                : new();
        }
        catch (JsonException)
        {
            _secrets = new(); // damaged: there is nothing in it to keep
        }
        catch
        {
            held.Dispose();
            throw;
        }
        return held;
    }

    private static FileStream Hold(string lockFile)
    {
        for (var attempt = 1; ; attempt++)
        {
            try
            {
                return new FileStream(lockFile, FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None);
            }
            catch (IOException) when (attempt < 100)
            {
                Thread.Sleep(20);
            }
        }
    }

    private void Save()
    {
        if (_file == null) return;
        var written = _file + ".new";
        File.WriteAllText(written, JsonSerializer.Serialize(_secrets));
        File.Move(written, _file, overwrite: true);
    }

    private static string Protect(string value) =>
        Convert.ToBase64String(Transform(Encoding.UTF8.GetBytes(value), protect: true));

    /// <summary>Null when it cannot be read back, such as a file copied from another user: the extension asks again.</summary>
    private static string? Unprotect(string kept)
    {
        try { return Encoding.UTF8.GetString(Transform(Convert.FromBase64String(kept), protect: false)); }
        catch (Exception ex) when (ex is Win32Exception or FormatException) { return null; }
    }

    private static byte[] Transform(byte[] data, bool protect)
    {
        const int noWindow = 0x1; // CRYPTPROTECT_UI_FORBIDDEN
        var pinned = GCHandle.Alloc(data, GCHandleType.Pinned);
        var output = default(Blob);
        try
        {
            var input = new Blob { Size = data.Length, Data = pinned.AddrOfPinnedObject() };
            var done = protect
                ? CryptProtectData(ref input, null, IntPtr.Zero, IntPtr.Zero, IntPtr.Zero, noWindow, out output)
                : CryptUnprotectData(ref input, IntPtr.Zero, IntPtr.Zero, IntPtr.Zero, IntPtr.Zero, noWindow, out output);
            if (!done) throw new Win32Exception();

            var result = new byte[output.Size];
            Marshal.Copy(output.Data, result, 0, output.Size);
            return result;
        }
        finally
        {
            pinned.Free();
            if (output.Data != IntPtr.Zero) LocalFree(output.Data);
        }
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct Blob
    {
        public int Size;
        public IntPtr Data;
    }

    [DllImport("crypt32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
    private static extern bool CryptProtectData(
        ref Blob input, string? description, IntPtr entropy, IntPtr reserved, IntPtr prompt, int flags, out Blob output);

    [DllImport("crypt32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
    private static extern bool CryptUnprotectData(
        ref Blob input, IntPtr description, IntPtr entropy, IntPtr reserved, IntPtr prompt, int flags, out Blob output);

    [DllImport("kernel32.dll")]
    private static extern IntPtr LocalFree(IntPtr memory);
}
