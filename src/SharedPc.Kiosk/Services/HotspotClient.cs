namespace SharedPc.Kiosk.Services;

internal sealed record HotspotResult(bool Ok, string Message, int? StatusCode);

internal sealed class HotspotClient
{
    private readonly HttpClient _http = new()
    {
        Timeout = TimeSpan.FromSeconds(20)
    };

    public async Task<HotspotResult> LogoutAsync(string url, CancellationToken cancellationToken)
    {
        if (!Uri.TryCreate(url, UriKind.Absolute, out var uri)
            || (uri.Scheme != Uri.UriSchemeHttp && uri.Scheme != Uri.UriSchemeHttps))
        {
            return new HotspotResult(false, "Hotspot çıkış adresi geçersiz.", null);
        }

        try
        {
            using var response = await _http.GetAsync(uri, cancellationToken).ConfigureAwait(false);
            var code = (int)response.StatusCode;
            if (code is >= 200 and <= 299)
            {
                var ok = new HotspotResult(
                    true,
                    "Hotspot çıkış isteği yanıtlandı. Yetkinin kapandığı SharedPc ağında doğrulanmalıdır.",
                    code);
                KioskLog.Information("Hotspot çıkışı yanıtlandı. HTTP " + code + ".");
                return ok;
            }

            var failed = new HotspotResult(false, $"Hotspot çıkış isteği başarısız. HTTP {code}.", code);
            KioskLog.Warning("Hotspot çıkışı başarısız. HTTP " + code + ".");
            return failed;
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException)
        {
            KioskLog.Warning("Hotspot çıkışı başarısız. Ağ yanıt vermedi.");
            return new HotspotResult(false, "Hotspot çıkış isteği başarısız. Ağ yanıt vermedi.", null);
        }
    }
}
