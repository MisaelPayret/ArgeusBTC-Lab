namespace ArgeusBTC.Core.Pool;

public sealed record PoolSettings(string Url, string Worker, string Password);

public sealed record PoolEndpoint(string Host, int Port, bool UseTls);

public static class PoolSettingsValidator
{
    public static IReadOnlyList<string> Validate(PoolSettings settings, out PoolEndpoint? endpoint)
    {
        var errors = new List<string>();

        if (!TryParseEndpoint(settings.Url, out endpoint, out var urlError))
        {
            errors.Add(urlError);
        }

        if (string.IsNullOrWhiteSpace(settings.Worker))
        {
            errors.Add("Indicá un usuario o worker.");
        }
        else if (settings.Worker.Any(char.IsWhiteSpace))
        {
            errors.Add("El worker no puede contener espacios.");
        }

        return errors;
    }

    public static bool TryParseEndpoint(string? url, out PoolEndpoint? endpoint, out string error)
    {
        endpoint = null;
        error = string.Empty;

        if (string.IsNullOrWhiteSpace(url))
        {
            error = "Indicá la URL del pool.";
            return false;
        }

        var trimmed = url.Trim();
        if (!Uri.TryCreate(trimmed, UriKind.Absolute, out var uri))
        {
            error = "La URL no es válida.";
            return false;
        }

        bool? useTls = uri.Scheme switch
        {
            "stratum+tcp" => false,
            "stratum+ssl" or "stratum+tls" => true,
            _ => null,
        };

        if (useTls is null)
        {
            error = "Usá stratum+tcp:// o stratum+ssl://.";
            return false;
        }

        if (string.IsNullOrEmpty(uri.Host))
        {
            error = "Falta el host del pool.";
            return false;
        }

        // Unknown schemes report port -1 when none is given.
        if (uri.Port is < 1 or > 65535)
        {
            error = "Indicá un puerto explícito (1–65535).";
            return false;
        }

        if (uri.AbsolutePath is not ("" or "/") || uri.Query.Length > 0 || uri.UserInfo.Length > 0 || uri.Fragment.Length > 0)
        {
            error = "La URL solo debe contener esquema, host y puerto.";
            return false;
        }

        endpoint = new PoolEndpoint(uri.Host, uri.Port, useTls.Value);
        return true;
    }
}
