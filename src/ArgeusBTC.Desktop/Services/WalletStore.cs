using System.IO;
using System.Text.Json;
using ArgeusBTC.Core.Wallet;

namespace ArgeusBTC.Desktop.Services;

/// <summary>Persists only the public payout address (%LOCALAPPDATA%\ArgeusBTC\wallet.json).</summary>
public static class WalletStore
{
    private static readonly string FilePath = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "ArgeusBTC", "wallet.json");

    private sealed record Stored(string Address);

    public static AddressInfo? Load()
    {
        try
        {
            if (!File.Exists(FilePath))
            {
                return null;
            }

            var stored = JsonSerializer.Deserialize<Stored>(File.ReadAllText(FilePath));
            // Re-validate: a tampered file must never inject something that is not a public address.
            return BitcoinAddress.TryParse(stored?.Address, out var info, out _) ? info : null;
        }
        catch (Exception e) when (e is IOException or JsonException or UnauthorizedAccessException)
        {
            return null;
        }
    }

    public static void Save(AddressInfo? info)
    {
        try
        {
            if (info is null)
            {
                File.Delete(FilePath);
                return;
            }

            Directory.CreateDirectory(Path.GetDirectoryName(FilePath)!);
            File.WriteAllText(FilePath, JsonSerializer.Serialize(new Stored(info.Address)));
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            // Not fatal: the address stays in memory for this run.
        }
    }
}
