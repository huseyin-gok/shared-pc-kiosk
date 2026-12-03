using System.IO.Pipes;
using System.Runtime.InteropServices;
using System.Security.AccessControl;
using System.Security.Principal;
using System.Text;
using SharedPc.Kiosk.Models;

namespace SharedPc.Kiosk.Services;

internal static class BrokerHost
{
    public static void Run()
    {
        using var current = WindowsIdentity.GetCurrent();
        if (!string.Equals(current.User?.Value, "S-1-5-18", StringComparison.Ordinal))
        {
            return;
        }

        using var mutex = new Mutex(true, @"Global\SharedPc.Kiosk.Broker", out var created);
        if (!created)
        {
            return;
        }

        var startConfig = TryLoad();
        AllowKioskToQueryBroker(startConfig);
        BrokerStamp.Write();
        if (startConfig is not null && !SecurityScreenPolicy.KioskRunningInUserSession())
        {
            try
            {
                SecurityScreenPolicy.Release(startConfig.KioskUserName);
            }
            catch (Exception ex)
            {
                SessionCleaner.AppendLog("Ctrl+Alt+Del ekranı açılışta serbest bırakılamadı: " + ex.Message);
            }
        }

        var hotspot = new HotspotClient();
        var gate = new object();
        while (true)
        {
            NamedPipeServerStream? pipe = null;
            try
            {
                KioskConfig? config = TryLoad();
                pipe = CreatePipe(config);
                pipe.WaitForConnection();
                using var reader = new StreamReader(pipe, Encoding.UTF8, detectEncodingFromByteOrderMarks: false, bufferSize: 1024, leaveOpen: true);
                using var writer = new StreamWriter(pipe, new UTF8Encoding(false), 1024, leaveOpen: true) { AutoFlush = true };
                var parts = (reader.ReadLine() ?? "").Split('\t', 2);
                var command = parts[0].Trim().ToUpperInvariant();
                var argument = parts.Length > 1 ? parts[1] : "";
                BrokerReply reply;
                lock (gate)
                {
                    reply = Handle(hotspot, command, argument).GetAwaiter().GetResult();
                }

                var message = reply.Message.Replace('\t', ' ').Replace('\r', ' ').Replace('\n', ' ');
                writer.WriteLine((reply.Ready ? "READY" : "BLOCKED") + "\t" + message);
                SessionCleaner.AppendLog((reply.Ready ? "READY " : "BLOCKED ") + command + " " + message);
            }
            catch (Exception ex)
            {
                SessionCleaner.AppendLog("Hazırlık hizmeti hatası: " + ex.Message);
            }
            finally
            {
                pipe?.Dispose();
            }
        }
    }

    private static async Task<BrokerReply> Handle(HotspotClient hotspot, string command, string argument)
    {
        KioskConfig config;
        try
        {
            config = ConfigStore.Load();
        }
        catch (Exception ex)
        {
            return new BrokerReply(false, ex.Message);
        }

        try
        {
            switch (command)
            {
                case "RESTARTSPOOLER":
                    return await RestartSpoolerAsync().ConfigureAwait(false);
                case "SECURE":
                    SecurityScreenPolicy.Secure(config.KioskUserName);
                    return new BrokerReply(true, "Ctrl+Alt+Del ekranı kısıtlandı.");
                case "RELEASE":
                    if (!ExitPassword.Matches(argument, config.ExitPasswordHash))
                    {
                        return new BrokerReply(false, "Parola doğrulanamadı.");
                    }

                    SecurityScreenPolicy.Release(config.KioskUserName);
                    return new BrokerReply(true, "Ctrl+Alt+Del ekranı serbest bırakıldı.");
                case "LOGOUT":
                    var logout = await hotspot.LogoutAsync(config.HotspotLogoutUrl, CancellationToken.None).ConfigureAwait(false);
                    return new BrokerReply(logout.Ok, logout.Message);
                case "PREP":
                    if (!SessionCleaner.HasLeftovers(config))
                    {
                        SessionCleaner.MarkSessionOpen();
                        return new BrokerReply(true, "Kiosk kullanıma hazır.");
                    }

                    var prepLogout = await hotspot.LogoutAsync(config.HotspotLogoutUrl, CancellationToken.None).ConfigureAwait(false);
                    var recovered = await SessionCleaner.CleanAsync(config, hotspot, requireLogout: false, CancellationToken.None).ConfigureAwait(false);
                    SessionCleaner.MarkSessionClosed();
                    SessionCleaner.MarkSessionOpen();
                    var ready = recovered.Status == CleanupStatus.Success
                        ? "Önceki oturum temizlendi. " + recovered.Message
                        : "Menüler açık. " + recovered.Message;
                    if (!prepLogout.Ok)
                    {
                        ready = "Menüler açık. İnternet çıkışı bu ağda yanıt vermedi.";
                    }

                    return new BrokerReply(true, ready);
                case "FINISH":
                    var finished = await SessionCleaner.CleanAsync(config, hotspot, requireLogout: true, CancellationToken.None).ConfigureAwait(false);
                    if (finished.Status != CleanupStatus.Success)
                    {
                        return new BrokerReply(false, finished.Message);
                    }

                    SessionCleaner.MarkSessionClosed();
                    SessionCleaner.MarkSessionOpen();
                    return new BrokerReply(true, "Oturum temizlendi. " + finished.Message);
                default:
                    return new BrokerReply(false, "Bilinmeyen hazırlık komutu.");
            }
        }
        catch (Exception ex)
        {
            return new BrokerReply(false, "Oturum hazırlığı tamamlanamadı. " + ex.Message);
        }
    }

    private static async Task<BrokerReply> RestartSpoolerAsync()
    {
        var stop = await RunServiceCommandAsync("stop").ConfigureAwait(false);
        await Task.Delay(1200).ConfigureAwait(false);
        var start = await RunServiceCommandAsync("start").ConfigureAwait(false);
        if (start == 0)
        {
            return new BrokerReply(true, "Yazdırma biriktiricisi yeniden başlatıldı.");
        }

        return new BrokerReply(false, "Yazdırma biriktiricisi yeniden başlatılamadı. Durdurma kodu " + stop + ", başlatma kodu " + start + ".");
    }

    private static async Task<int> RunServiceCommandAsync(string command)
    {
        using var process = System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo
        {
            FileName = "sc.exe",
            Arguments = command + " Spooler",
            UseShellExecute = false,
            CreateNoWindow = true
        });
        if (process is null)
        {
            return -1;
        }

        await process.WaitForExitAsync().ConfigureAwait(false);
        return process.ExitCode;
    }

    private static void AllowKioskToQueryBroker(KioskConfig? config)
    {
        if (config is null || string.IsNullOrWhiteSpace(config.KioskUserName))
        {
            return;
        }

        try
        {
            var sid = (SecurityIdentifier)new NTAccount(config.KioskUserName).Translate(typeof(SecurityIdentifier));
            var handle = Native.NativeMethods.OpenProcess(0x00020000 | 0x00040000, false, (uint)Environment.ProcessId);
            if (handle == IntPtr.Zero)
            {
                return;
            }

            try
            {
                var sd = new byte[256];
                if (!GetKernelObjectSecurity(handle, 4, sd, sd.Length, out var needed))
                {
                    if (needed is <= 0 or > 8192)
                    {
                        return;
                    }

                    sd = new byte[needed];
                    if (!GetKernelObjectSecurity(handle, 4, sd, sd.Length, out _))
                    {
                        return;
                    }
                }

                var descriptor = new RawSecurityDescriptor(sd, 0);
                descriptor.DiscretionaryAcl ??= new RawAcl(2, 1);
                descriptor.DiscretionaryAcl.InsertAce(0, new CommonAce(
                    AceFlags.None,
                    AceQualifier.AccessAllowed,
                    (int)Native.NativeMethods.ProcessQueryLimitedInformation,
                    sid,
                    false,
                    null));
                var binary = new byte[descriptor.BinaryLength];
                descriptor.GetBinaryForm(binary, 0);
                SetKernelObjectSecurity(handle, 4, binary);
            }
            finally
            {
                Native.NativeMethods.CloseHandle(handle);
            }
        }
        catch (Exception ex) when (ex is IdentityNotMappedException or InvalidOperationException or ArgumentException)
        {
        }
    }

    [DllImport("advapi32.dll", SetLastError = true)]
    private static extern bool GetKernelObjectSecurity(IntPtr handle, int information, byte[] descriptor, int length, out int needed);

    [DllImport("advapi32.dll", SetLastError = true)]
    private static extern bool SetKernelObjectSecurity(IntPtr handle, int information, byte[] descriptor);

    private static KioskConfig? TryLoad()
    {
        try
        {
            return ConfigStore.Load();
        }
        catch (Exception ex)
        {
            SessionCleaner.AppendLog(ex.Message);
            return null;
        }
    }

    private static NamedPipeServerStream CreatePipe(KioskConfig? config)
    {
        var security = new PipeSecurity();
        security.AddAccessRule(new PipeAccessRule(
            new SecurityIdentifier(WellKnownSidType.LocalSystemSid, null),
            PipeAccessRights.FullControl,
            AccessControlType.Allow));
        security.AddAccessRule(new PipeAccessRule(
            new SecurityIdentifier(WellKnownSidType.BuiltinAdministratorsSid, null),
            PipeAccessRights.FullControl,
            AccessControlType.Allow));

        if (config is not null)
        {
            try
            {
                var sid = (SecurityIdentifier)new NTAccount(config.KioskUserName).Translate(typeof(SecurityIdentifier));
                security.AddAccessRule(new PipeAccessRule(
                    sid,
                    PipeAccessRights.ReadWrite | PipeAccessRights.CreateNewInstance,
                    AccessControlType.Allow));
            }
            catch (IdentityNotMappedException ex)
            {
                SessionCleaner.AppendLog(ex.Message);
            }
        }

        return NamedPipeServerStreamAcl.Create(
            KioskPaths.PipeName,
            PipeDirection.InOut,
            1,
            PipeTransmissionMode.Byte,
            PipeOptions.None,
            4096,
            4096,
            security);
    }
}
