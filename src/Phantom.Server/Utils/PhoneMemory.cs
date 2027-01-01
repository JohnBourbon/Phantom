using System.Globalization;
using System.Runtime.InteropServices;

namespace Phantom.Server.Utils;

/// <summary>
/// Phones start the server with a 256 MB heap limit. Installing a new game version keeps the old data
/// in use while the new one loads, and both do not fit: the server stayed on the old version and the
/// game asked for an update forever. The limit is fixed when the runtime starts, so the server starts
/// itself again, as the same process, with a higher one.
/// </summary>
internal static class PhoneMemory
{
    private const string Variable = "DOTNET_GCHeapHardLimit";
    private const long Needed = 0x30000000; // 768 MB; a limit, not memory in use

    [DllImport("libc", SetLastError = true)]
    private static extern int setenv(string name, string value, int overwrite);

    [DllImport("libc", SetLastError = true)]
    private static extern int execv(string path, string?[] argv);

    public static void RaiseLimit(string[] args)
    {
        if (!OperatingSystem.IsLinux() || Environment.ProcessPath is not { } path) return;
        string value = Environment.GetEnvironmentVariable(Variable) ?? "";
        if (value.StartsWith("0x", StringComparison.OrdinalIgnoreCase)) value = value[2..];
        if (!long.TryParse(value, NumberStyles.HexNumber, CultureInfo.InvariantCulture, out long limit) ||
            limit <= 0 || limit >= Needed) return;
        // Under "dotnet Phantom.Server.dll" the arguments would not match; only the published program needs this.
        if (Path.GetFileNameWithoutExtension(path) == "dotnet") return;

        try
        {
            if (setenv(Variable, "0x" + Needed.ToString("x", CultureInfo.InvariantCulture), 1) != 0) return;
            execv(path, [path, .. args, null]);
            // execv only returns when it fails; the server goes on with the limit it has.
            Console.Error.WriteLine($"Could not raise the memory limit (error {Marshal.GetLastPInvokeError()}).");
        }
        catch (Exception ex) when (ex is DllNotFoundException or EntryPointNotFoundException)
        {
            Console.Error.WriteLine("Could not raise the memory limit: " + ex.Message);
        }
    }
}
