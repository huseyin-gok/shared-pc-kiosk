using System.IO.Pipes;
using System.Security.AccessControl;
using System.Security.Principal;
using System.Text;
using SharedPc.Kiosk.Models;

namespace SharedPc.Kiosk.Services;

internal sealed record BrokerReply(bool Ready, string Message);

internal static class BrokerClient
{
    public static Task<BrokerReply> SendAsync(KioskConfig config, string command, CancellationToken cancellationToken)
    {
        return Task.Run(() => Send(config, command), cancellationToken);
    }

    private static BrokerReply Send(KioskConfig config, string command)
    {
        using var pipe = new NamedPipeClientStream(".", KioskPaths.PipeName, PipeDirection.InOut, PipeOptions.None);
        try
        {
            pipe.Connect(10_000);
        }
        catch (TimeoutException)
        {
            return new BrokerReply(false, "Oturum hazırlığı hizmetine bağlanılamadı.");
        }
        catch (IOException ex)
        {
            return new BrokerReply(false, "Oturum hazırlığı hizmetine bağlanılamadı. " + ex.Message);
        }

        if (!IsTrustedServer(pipe, config, out var reason))
        {
            return new BrokerReply(false, reason);
        }

        using var writer = new StreamWriter(pipe, new UTF8Encoding(encoderShouldEmitUTF8Identifier: false), 1024, leaveOpen: true)
        {
            AutoFlush = true
        };
        using var reader = new StreamReader(pipe, Encoding.UTF8, detectEncodingFromByteOrderMarks: false, bufferSize: 1024, leaveOpen: true);
        writer.WriteLine(command);
        var line = reader.ReadLine();
        if (string.IsNullOrWhiteSpace(line))
        {
            return new BrokerReply(false, "Oturum hazırlığı hizmeti yanıt vermedi.");
        }

        var parts = line.Split('\t', 2);
        var ready = parts[0] == "READY";
        var message = parts.Length > 1 ? parts[1] : "Oturum hazırlığı hizmeti yanıtı eksik.";
        return new BrokerReply(ready, message);
    }

    private static bool IsTrustedServer(NamedPipeClientStream pipe, KioskConfig config, out string reason)
    {
        reason = "Hazırlık hizmeti doğrulanamadı.";
        if (!Native.NativeMethods.GetNamedPipeServerProcessId(pipe.SafePipeHandle.DangerousGetHandle(), out var processId))
        {
            return false;
        }

        if (BrokerStamp.Matches(processId))
        {
            reason = "";
            return true;
        }

        var processHandle = Native.NativeMethods.OpenProcess(Native.NativeMethods.ProcessQueryLimitedInformation, false, processId);
        if (processHandle == IntPtr.Zero)
        {
            return false;
        }

        try
        {
            var image = new StringBuilder(1024);
            var size = image.Capacity;
            if (!Native.NativeMethods.QueryFullProcessImageName(processHandle, 0, image, ref size))
            {
                return false;
            }

            var expected = string.IsNullOrWhiteSpace(config.LauncherPath)
                ? KioskPaths.InstalledLauncher
                : Path.GetFullPath(config.LauncherPath);
            if (!string.Equals(Path.GetFullPath(image.ToString()), expected, StringComparison.OrdinalIgnoreCase))
            {
                reason = "Hazırlık hizmeti beklenen program dosyası değil.";
                return false;
            }

            if (!Native.NativeMethods.OpenProcessToken(processHandle, Native.NativeMethods.TokenQuery, out var token))
            {
                return false;
            }

            try
            {
                using var identity = new WindowsIdentity(token);
                if (!string.Equals(identity.User?.Value, "S-1-5-18", StringComparison.Ordinal))
                {
                    reason = "Hazırlık hizmeti SYSTEM hesabıyla çalışmıyor.";
                    return false;
                }
            }
            finally
            {
                Native.NativeMethods.CloseHandle(token);
            }
        }
        finally
        {
            Native.NativeMethods.CloseHandle(processHandle);
        }

        reason = "";
        return true;
    }
}
