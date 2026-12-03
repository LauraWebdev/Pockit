using System;
using System.Runtime.InteropServices;

namespace Pockit.App.Services;

/// <summary>Whether the user turned animations off</summary>
public static class Motion
{
    private const uint SpiGetClientAreaAnimation = 0x1042;

    internal static bool? Override { get; set; }

    public static bool IsReduced => Override ?? ReadSystemSetting();

    private static bool ReadSystemSetting()
    {
        if (!OperatingSystem.IsWindows())
        {
            return false;
        }

        try
        {
            return SystemParametersInfo(SpiGetClientAreaAnimation, 0, out var enabled, 0) && !enabled;
        }
        catch (Exception e) when (e is DllNotFoundException or EntryPointNotFoundException)
        {
            return false;
        }
    }

    [DllImport("user32.dll", EntryPoint = "SystemParametersInfoW")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool SystemParametersInfo(uint action, uint param, [MarshalAs(UnmanagedType.Bool)] out bool value, uint winIni);
}
