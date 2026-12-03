using System.Net.NetworkInformation;

namespace SharedPc.Kiosk.Services;

internal static class InternetStatus
{
    public static async Task<bool> IsAvailableAsync()
    {
        if (await PingPublicDnsAsync())
        {
            return true;
        }

        return await HttpProbeAsync();
    }

    private static async Task<bool> PingPublicDnsAsync()
    {
        try
        {
            using var ping = new Ping();
            var reply = await ping.SendPingAsync("8.8.8.8", 1200);
            return reply.Status == IPStatus.Success;
        }
        catch (PingException)
        {
            return false;
        }
        catch (Exception ex) when (ex is InvalidOperationException or ArgumentException)
        {
            return false;
        }
    }

    private static async Task<bool> HttpProbeAsync()
    {
        try
        {
            using var client = new HttpClient { Timeout = TimeSpan.FromSeconds(2) };
            using var response = await client.GetAsync("http://www.msftconnecttest.com/connecttest.txt");
            if (!response.IsSuccessStatusCode)
            {
                return false;
            }

            var body = await response.Content.ReadAsStringAsync();
            return body.Contains("Microsoft Connect Test", StringComparison.OrdinalIgnoreCase);
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException)
        {
            return false;
        }
    }
}
