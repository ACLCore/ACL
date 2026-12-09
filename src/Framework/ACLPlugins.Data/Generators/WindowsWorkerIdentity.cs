using System.Diagnostics;
using System.Runtime.InteropServices;
using Microsoft.Win32;

namespace ACLPlugins.Data;

/// <summary>Windows 本机启动身份。无法确认身份时返回 null，让租约按 TTL 恢复。</summary>
internal static class WindowsWorkerIdentity
{
    internal static string? ProcessNamespace
    {
        get
        {
            if (!OperatingSystem.IsWindows()) return null;
            try
            {
                // 容器内的 PID 不能直接与宿主比较；不确定时禁止按 PID 抢占。
                using var control = Registry.LocalMachine.OpenSubKey(@"SYSTEM\CurrentControlSet\Control");
                if (control?.GetValue("ContainerType") != null) return null;
                using var process = Process.GetCurrentProcess();
                return $"windows-session:{process.SessionId}";
            }
            catch { return null; }
        }
    }

    internal static string? BootId
    {
        get
        {
            if (!OperatingSystem.IsWindows()) return null;
            // SystemBootEnvironmentInformation: BootIdentifier 位于返回结构的前 16 字节。
            var buffer = Marshal.AllocHGlobal(64);
            try
            {
                var status = NtQuerySystemInformation(90, buffer, 64, out var length);
                if (status != 0 || length < 16) return null;
                var id = Marshal.PtrToStructure<Guid>(buffer);
                return id == Guid.Empty ? null : id.ToString("D");
            }
            catch { return null; }
            finally { Marshal.FreeHGlobal(buffer); }
        }
    }

    [DllImport("ntdll.dll")]
    private static extern int NtQuerySystemInformation(int informationClass, IntPtr buffer, int length, out int returnLength);
}
