using System.ComponentModel;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.Json;
using Stello.FlipSight;

namespace Stello.Ggs.App.Services;

/// <summary>Where Stello GGS keeps its files.</summary>
public static class AppPaths
{
    public static string DataFolder { get; } =
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "Stello GGS");

    public static string SettingsFile => Path.Combine(DataFolder, "ggs-settings.json");

    /// <summary>The opponents shown on the Players page.</summary>
    public static string PlayersFile => Path.Combine(DataFolder, GgsPlayerStore.FileName);

    /// <summary>The matches shown on the Results page.</summary>
    public static string ResultsFile => Path.Combine(DataFolder, GgsResultStore.FileName);

    /// <summary>One line per game, older than the results.</summary>
    public static string GamesList => Path.Combine(DataFolder, GgsArchive.ListFile);

    /// <summary>The conversations of a login, shown on the Chat page.</summary>
    public static string ChatFile(string login) => Path.Combine(DataFolder, GgsChatStore.FileName(login));

    /// <summary>The book shipped with the program (the desktop app's book).</summary>
    public static string ShippedBookFile => Path.Combine(AppContext.BaseDirectory, "Data", "OPENING");
}

/// <summary>The saved settings of both servers, with the passwords (if the user wants) and the token encrypted for this Windows user.</summary>
public sealed class SavedSettings
{
    public GgsSettings Ggs { get; set; } = new();

    public bool RememberPassword { get; set; } = true;

    /// <summary>DPAPI (CurrentUser) encrypted password, Base64.</summary>
    public string? ProtectedPassword { get; set; }

    /// <summary>The chat login's password, encrypted in the same way.</summary>
    public string? ProtectedChatPassword { get; set; }

    public FlipSightSettings FlipSight { get; set; } = new();

    /// <summary>The FlipSight bot's token, encrypted in the same way.</summary>
    public string? ProtectedFlipSightToken { get; set; }
}

public static class SettingsStore
{
    private static readonly JsonSerializerOptions Json = new() { WriteIndented = true };

    public static SavedSettings Load()
    {
        try
        {
            if (File.Exists(AppPaths.SettingsFile))
            {
                SavedSettings saved = JsonSerializer.Deserialize<SavedSettings>(File.ReadAllText(AppPaths.SettingsFile), Json) ?? new();
                saved.Ggs ??= new GgsSettings();
                if (saved.ProtectedPassword is { Length: > 0 } secret)
                {
                    saved.Ggs.Password = Dpapi.Unprotect(secret) ?? "";
                }

                if (saved.ProtectedChatPassword is { Length: > 0 } chatSecret)
                {
                    saved.Ggs.ChatPassword = Dpapi.Unprotect(chatSecret) ?? "";
                }

                saved.FlipSight ??= new FlipSightSettings();
                if (saved.ProtectedFlipSightToken is { Length: > 0 } token)
                {
                    saved.FlipSight.Token = Dpapi.Unprotect(token) ?? "";
                }

                return saved;
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException)
        {
            // Start with defaults.
        }

        return new SavedSettings();
    }

    /// <returns>Null, or why the settings could not be saved.</returns>
    public static string? Save(SavedSettings settings)
    {
        try
        {
            settings.ProtectedPassword = settings.RememberPassword && settings.Ggs.Password.Length > 0
                ? Dpapi.Protect(settings.Ggs.Password)
                : null;
            settings.ProtectedChatPassword = settings.RememberPassword && settings.Ggs.ChatPassword.Length > 0
                ? Dpapi.Protect(settings.Ggs.ChatPassword)
                : null;
            settings.ProtectedFlipSightToken = settings.FlipSight.Token.Length > 0 ? Dpapi.Protect(settings.FlipSight.Token) : null;
            Directory.CreateDirectory(AppPaths.DataFolder);
            File.WriteAllText(AppPaths.SettingsFile, JsonSerializer.Serialize(settings, Json));
            return null;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or Win32Exception)
        {
            return ex.Message;
        }
    }
}

/// <summary>Windows DPAPI (CryptProtectData) for the current user, without an extra package.</summary>
internal static unsafe partial class Dpapi
{
    private static readonly byte[] Entropy = "Stello GGS password"u8.ToArray();

    public static string Protect(string text)
    {
        byte[] data = Encoding.UTF8.GetBytes(text);
        return Convert.ToBase64String(Run(data, protect: true));
    }

    public static string? Unprotect(string base64)
    {
        try
        {
            return Encoding.UTF8.GetString(Run(Convert.FromBase64String(base64), protect: false));
        }
        catch (Exception ex) when (ex is FormatException or Win32Exception)
        {
            return null;
        }
    }

    private static byte[] Run(byte[] input, bool protect)
    {
        fixed (byte* inputPtr = input)
        fixed (byte* entropyPtr = Entropy)
        {
            var dataIn = new DataBlob { Size = input.Length, Data = inputPtr };
            var entropy = new DataBlob { Size = Entropy.Length, Data = entropyPtr };
            DataBlob dataOut;
            bool ok = protect
                ? CryptProtectData(&dataIn, null, &entropy, null, null, UiForbidden, &dataOut)
                : CryptUnprotectData(&dataIn, null, &entropy, null, null, UiForbidden, &dataOut);
            if (!ok)
            {
                throw new Win32Exception(Marshal.GetLastPInvokeError());
            }

            try
            {
                return new ReadOnlySpan<byte>(dataOut.Data, dataOut.Size).ToArray();
            }
            finally
            {
                LocalFree((nint)dataOut.Data);
            }
        }
    }

    private const int UiForbidden = 0x1;

    [StructLayout(LayoutKind.Sequential)]
    private struct DataBlob
    {
        public int Size;
        public byte* Data;
    }

    [LibraryImport("crypt32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool CryptProtectData(DataBlob* dataIn, char* description, DataBlob* entropy, void* reserved, void* prompt, int flags, DataBlob* dataOut);

    [LibraryImport("crypt32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool CryptUnprotectData(DataBlob* dataIn, char** description, DataBlob* entropy, void* reserved, void* prompt, int flags, DataBlob* dataOut);

    [LibraryImport("kernel32.dll")]
    private static partial nint LocalFree(nint memory);
}
