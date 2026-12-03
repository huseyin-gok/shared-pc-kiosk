using System.Net.Security;
using System.Security.Authentication;
using System.Net.Sockets;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;

namespace SharedPc.Kiosk.Services;

internal static class ArkSignerTrust
{
    private const string Host = "local.pwsigner.ark-teknoloji.com";
    private const int Port = 16357;

    private static readonly string HashPath = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
        "SharedPc",
        "Kiosk",
        "arksigner-spki.txt");

    public static async Task<bool> EnsureAsync()
    {
        if (ReadHash() is not null)
        {
            return true;
        }

        for (var attempt = 0; attempt < 8; attempt++)
        {
            var hash = await TryReadHashAsync();
            if (hash is not null)
            {
                Save(hash);
                return true;
            }

            await Task.Delay(500);
        }

        return ReadHash() is not null;
    }

    public static string? ChromeArgument()
    {
        var hash = ReadHash();
        return hash is null ? null : "--ignore-certificate-errors-spki-list=" + hash;
    }

    private static async Task<string?> TryReadHashAsync()
    {
        try
        {
            using var tcp = new TcpClient();
            using var connect = tcp.ConnectAsync(Host, Port);
            var finished = await Task.WhenAny(connect, Task.Delay(2000));
            if (finished != connect || !tcp.Connected)
            {
                return null;
            }

            await using var ssl = new SslStream(tcp.GetStream(), false);
            await ssl.AuthenticateAsClientAsync(new SslClientAuthenticationOptions
            {
                TargetHost = Host,
                RemoteCertificateValidationCallback = static (_, _, _, _) => true
            }).WaitAsync(TimeSpan.FromSeconds(3));

            if (ssl.RemoteCertificate is null)
            {
                return null;
            }

            using var certificate = new X509Certificate2(ssl.RemoteCertificate);
            var key = certificate.PublicKey.ExportSubjectPublicKeyInfo();
            return Convert.ToBase64String(SHA256.HashData(key));
        }
        catch (Exception ex) when (ex is SocketException or IOException or AuthenticationException or TimeoutException or CryptographicException or InvalidOperationException)
        {
            return null;
        }
    }

    private static void Save(string hash)
    {
        if (!IsHash(hash))
        {
            return;
        }

        Directory.CreateDirectory(Path.GetDirectoryName(HashPath)!);
        File.WriteAllText(HashPath, hash);
    }

    private static string? ReadHash()
    {
        try
        {
            if (!File.Exists(HashPath))
            {
                return null;
            }

            var hash = File.ReadAllText(HashPath).Trim();
            return IsHash(hash) ? hash : null;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return null;
        }
    }

    private static bool IsHash(string hash)
    {
        if (hash.Length is < 43 or > 44 || hash.Contains(' ') || hash.Contains('"'))
        {
            return false;
        }

        try
        {
            var bytes = Convert.FromBase64String(hash);
            return bytes.Length == 32;
        }
        catch (FormatException)
        {
            return false;
        }
    }
}
