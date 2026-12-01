using System.Numerics;
using System.Security.Cryptography;

namespace ArgeusBTC.Core.Wallet;

public enum BitcoinNetwork
{
    Mainnet,
    Testnet,
    Regtest,
}

public enum AddressKind
{
    P2PKH,
    P2SH,
    P2WPKH,
    P2WSH,
    P2TR,
    SegwitOther,
}

public sealed record AddressInfo(string Address, BitcoinNetwork Network, AddressKind Kind)
{
    public string KindLabel => Kind switch
    {
        AddressKind.P2PKH => "Legacy (P2PKH)",
        AddressKind.P2SH => "Script (P2SH)",
        AddressKind.P2WPKH => "SegWit nativa (P2WPKH)",
        AddressKind.P2WSH => "SegWit script (P2WSH)",
        AddressKind.P2TR => "Taproot (P2TR)",
        _ => "SegWit (versión futura)",
    };

    public string NetworkLabel => Network switch
    {
        BitcoinNetwork.Mainnet => "red principal",
        BitcoinNetwork.Testnet => "testnet",
        _ => "regtest",
    };
}

/// <summary>
/// Offline, watch-only validation of public Bitcoin addresses (Base58Check, BIP173 bech32, BIP350 bech32m).
/// Rejects inputs that look like private keys or seed phrases.
/// </summary>
public static class BitcoinAddress
{
    private const string Bech32Charset = "qpzry9x8gf2tvdw0s3jn54khce6mua7l";
    private const string Base58Alphabet = "123456789ABCDEFGHJKLMNPQRSTUVWXYZabcdefghijkmnopqrstuvwxyz";
    private const uint Bech32Const = 1;
    private const uint Bech32mConst = 0x2bc830a3;

    public const string SecretWarning =
        "Esto parece una clave privada o frase semilla. Nunca la pegues en ninguna app: ArgeusBTC solo necesita la dirección pública.";

    public static bool TryParse(string? input, out AddressInfo? info, out string error)
    {
        info = null;
        var s = input?.Trim() ?? string.Empty;
        if (s.Length == 0)
        {
            error = "Ingresá una dirección.";
            return false;
        }

        if (LooksSecret(s))
        {
            error = SecretWarning;
            return false;
        }

        if (s.Any(char.IsWhiteSpace))
        {
            error = "La dirección no puede contener espacios.";
            return false;
        }

        var lower = s.ToLowerInvariant();
        return lower.StartsWith("bc1", StringComparison.Ordinal) || lower.StartsWith("tb1", StringComparison.Ordinal) ||
               lower.StartsWith("bcrt1", StringComparison.Ordinal)
            ? TryParseSegwit(s, out info, out error)
            : TryParseBase58(s, out info, out error);
    }

    /// <summary>Short form for display, e.g. "bc1qw5…v8f3t4".</summary>
    public static string Abbreviate(string address) =>
        address.Length <= 16 ? address : $"{address[..6]}…{address[^6..]}";

    private static bool LooksSecret(string s)
    {
        var words = s.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);
        if (words.Length >= 12 && words.All(w => w.All(char.IsLetter)))
        {
            return true;
        }

        if (s.Length == 64 && s.All(Uri.IsHexDigit))
        {
            return true;
        }

        if (s.Length > 100 && (s.StartsWith("xprv", StringComparison.Ordinal) || s.StartsWith("tprv", StringComparison.Ordinal) ||
            s.StartsWith("yprv", StringComparison.Ordinal) || s.StartsWith("zprv", StringComparison.Ordinal)))
        {
            return true;
        }

        // WIF: version 0x80 (mainnet) or 0xEF (testnet), 33 or 34 payload bytes.
        return Base58CheckDecode(s) is { } payload && payload[0] is 0x80 or 0xEF && payload.Length is 33 or 34;
    }

    private static bool TryParseBase58(string s, out AddressInfo? info, out string error)
    {
        info = null;
        if (s.Any(c => !Base58Alphabet.Contains(c)))
        {
            error = "Contiene caracteres que no existen en una dirección Bitcoin.";
            return false;
        }

        var payload = Base58CheckDecode(s);
        if (payload is null)
        {
            error = "Suma de verificación inválida: revisá que no haya un carácter mal copiado.";
            return false;
        }

        (BitcoinNetwork Network, AddressKind Kind)? kind = payload is { Length: 21 } ? payload[0] switch
        {
            0x00 => (BitcoinNetwork.Mainnet, AddressKind.P2PKH),
            0x05 => (BitcoinNetwork.Mainnet, AddressKind.P2SH),
            0x6F => (BitcoinNetwork.Testnet, AddressKind.P2PKH),
            0xC4 => (BitcoinNetwork.Testnet, AddressKind.P2SH),
            _ => null,
        } : null;

        if (kind is not { } k)
        {
            error = "No es una dirección Bitcoin conocida.";
            return false;
        }

        info = new AddressInfo(s, k.Network, k.Kind);
        error = string.Empty;
        return true;
    }

    private static byte[]? Base58CheckDecode(string s)
    {
        if (s.Length is < 5 or > 120 || s.Any(c => !Base58Alphabet.Contains(c)))
        {
            return null;
        }

        BigInteger value = 0;
        foreach (var c in s)
        {
            value = value * 58 + Base58Alphabet.IndexOf(c);
        }

        var body = value.IsZero ? [] : value.ToByteArray(isUnsigned: true, isBigEndian: true);
        var leading = s.TakeWhile(c => c == '1').Count();
        var bytes = new byte[leading + body.Length];
        body.CopyTo(bytes, leading);
        if (bytes.Length < 5)
        {
            return null;
        }

        var payload = bytes[..^4];
        var checksum = SHA256.HashData(SHA256.HashData(payload));
        return checksum.AsSpan(0, 4).SequenceEqual(bytes.AsSpan(bytes.Length - 4)) ? payload : null;
    }

    private static bool TryParseSegwit(string s, out AddressInfo? info, out string error)
    {
        info = null;
        error = "Dirección SegWit/Taproot inválida: revisá que no haya un carácter mal copiado.";
        if (s.Length > 90 || (s.Any(char.IsUpper) && s.Any(char.IsLower)))
        {
            return false;
        }

        var lower = s.ToLowerInvariant();
        var sep = lower.LastIndexOf('1');
        if (sep < 1 || sep + 7 > lower.Length)
        {
            return false;
        }

        var hrp = lower[..sep];
        List<byte> data = [];
        foreach (var c in lower[(sep + 1)..])
        {
            var d = Bech32Charset.IndexOf(c);
            if (d < 0)
            {
                return false;
            }

            data.Add((byte)d);
        }

        var check = Polymod([.. HrpExpand(hrp), .. data]);
        var version = data[0];
        if (version > 16 || (check != Bech32Const && check != Bech32mConst))
        {
            return false;
        }

        if ((version == 0) != (check == Bech32Const))
        {
            error = "La suma de verificación no corresponde a esa versión de SegWit (BIP350).";
            return false;
        }

        var program = ConvertBits(data.Skip(1).Take(data.Count - 7), 5, 8);
        if (program is null || program.Length is < 2 or > 40 || (version == 0 && program.Length is not (20 or 32)))
        {
            return false;
        }

        BitcoinNetwork? network = hrp switch
        {
            "bc" => BitcoinNetwork.Mainnet,
            "tb" => BitcoinNetwork.Testnet,
            "bcrt" => BitcoinNetwork.Regtest,
            _ => null,
        };

        if (network is null)
        {
            return false;
        }

        var kind = (version, program.Length) switch
        {
            (0, 20) => AddressKind.P2WPKH,
            (0, 32) => AddressKind.P2WSH,
            (1, 32) => AddressKind.P2TR,
            _ => AddressKind.SegwitOther,
        };

        info = new AddressInfo(lower, network.Value, kind);
        error = string.Empty;
        return true;
    }

    private static IEnumerable<byte> HrpExpand(string hrp) =>
        hrp.Select(c => (byte)(c >> 5)).Append((byte)0).Concat(hrp.Select(c => (byte)(c & 31)));

    private static uint Polymod(IEnumerable<byte> values)
    {
        uint[] gen = [0x3b6a57b2, 0x26508e6d, 0x1ea119fa, 0x3d4233dd, 0x2a1462b3];
        uint chk = 1;
        foreach (var v in values)
        {
            var top = chk >> 25;
            chk = ((chk & 0x1ffffff) << 5) ^ v;
            for (var i = 0; i < 5; i++)
            {
                if (((top >> i) & 1) != 0)
                {
                    chk ^= gen[i];
                }
            }
        }

        return chk;
    }

    private static byte[]? ConvertBits(IEnumerable<byte> data, int from, int to)
    {
        int acc = 0, bits = 0, max = (1 << to) - 1;
        List<byte> result = [];
        foreach (var value in data)
        {
            acc = ((acc << from) | value) & 0xFFFFFF;
            bits += from;
            while (bits >= to)
            {
                bits -= to;
                result.Add((byte)((acc >> bits) & max));
            }
        }

        return bits >= from || ((acc << (to - bits)) & max) != 0 ? null : [.. result];
    }
}

/// <summary>Future watch-only balance source (public Esplora/Electrum API or the user's own node).</summary>
public interface IPayoutTracker
{
    string Name { get; }

    bool IsAvailable { get; }

    Task<PayoutSnapshot?> GetAsync(AddressInfo address, CancellationToken cancellationToken);
}

public sealed record PayoutSnapshot(long ConfirmedSats, long PendingSats, int TransactionCount, DateTimeOffset ObservedAt);

public sealed class PreviewPayoutTracker : IPayoutTracker
{
    public string Name => "Seguimiento de saldo no implementado";

    public bool IsAvailable => false;

    public Task<PayoutSnapshot?> GetAsync(AddressInfo address, CancellationToken cancellationToken) =>
        Task.FromResult<PayoutSnapshot?>(null);
}
