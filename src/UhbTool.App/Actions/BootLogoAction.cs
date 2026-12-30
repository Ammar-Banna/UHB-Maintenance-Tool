using System.ComponentModel;
using System.IO;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Microsoft.Win32;
using UhbTool.Core;

namespace UhbTool.App;

/// <summary>Prepares the university logo at this screen's size and opens the HackBGRT setup.</summary>
public sealed partial class BootLogoAction(IHost host, string folder) : IBuiltInAction
{
    private const int Uefi = 2;
    private const string SecureBootKey = @"HKEY_LOCAL_MACHINE\SYSTEM\CurrentControlSet\Control\SecureBoot\State";
    private static readonly TimeSpan ReadLimit = TimeSpan.FromMinutes(1);

    private string Setup => Path.Combine(folder, "setup.exe");

    /// <summary>Always offered again, because the logo in place may be an older one.</summary>
    public bool IsDone() => false;

    public Msg? Blocker()
    {
        if (!File.Exists(Setup)) return new("bootlogo.missing");
        if (!GetFirmwareType(out var type) || type != Uefi) return new("bootlogo.notUefi");
        if (Registry.GetValue(SecureBootKey, "UEFISecureBootEnabled", 0) is 1) return new("bootlogo.secureBoot");
        return BitLockerProblem();
    }

    public async Task<ActionResult> RunAsync(RunInputs inputs, CancellationToken cancel)
    {
        var splash = Path.Combine(folder, "splash.bmp");
        Application.Current.Dispatcher.Invoke(() => WriteSplash(splash, GetSystemMetrics(0), GetSystemMetrics(1)));

        var code = await host.RunAsync(new(Setup, "", folder), cancel);
        if (code != 0) return new(false, new("result.exitCode", code));
        // The setup ends the same way when it is closed without installing.
        return await Task.Run(IsInBootList, cancel)
            ? new(true, new("bootlogo.done"), RestartNeeded: true)
            : new(false, new("bootlogo.notInstalled"));
    }

    /// <summary>A changed boot process can make BitLocker ask for its recovery key, so it must be known to be off.</summary>
    public static Msg? BitLockerProblem()
    {
        try
        {
            // Some editions of Windows do not have BitLocker at all.
            var protection = PowerShell.Run("""
                try {
                  $c = Get-CimInstance -Namespace root/cimv2/Security/MicrosoftVolumeEncryption -ClassName Win32_EncryptableVolume -Filter "DriveLetter='C:'"
                  "$($c.ProtectionStatus)"
                } catch [Microsoft.Management.Infrastructure.CimException] {
                  if ("$($_.Exception.NativeErrorCode)" -notin 'InvalidNamespace', 'InvalidClass') { throw }
                }
                """, ReadLimit);
            return protection is "" or "0" ? null : new("bootlogo.bitlocker");
        }
        catch (Exception e) when (e is InvalidOperationException or Win32Exception)
        {
            return new("bootlogo.bitlockerUnknown", e.Message);
        }
    }

    public static bool IsInBootList() =>
        PowerShell.Run("@(& bcdedit.exe /enum firmware) -match 'HackBGRT' | Out-String", ReadLimit) != "";

    private static void WriteSplash(string path, int width, int height)
    {
        var logo = new BitmapImage(new Uri("pack://application:,,,/Assets/splash.png"));
        var scale = Math.Min((double)width / logo.PixelWidth, (double)height / logo.PixelHeight);
        var (logoWidth, logoHeight) = (logo.PixelWidth * scale, logo.PixelHeight * scale);

        var visual = new DrawingVisual();
        using (var draw = visual.RenderOpen())
        {
            draw.DrawRectangle(Brushes.Black, null, new(0, 0, width, height));
            draw.DrawImage(logo, new((width - logoWidth) / 2, (height - logoHeight) / 2, logoWidth, logoHeight));
        }
        var bitmap = new RenderTargetBitmap(width, height, 96, 96, PixelFormats.Pbgra32);
        bitmap.Render(visual);

        var withoutAlpha = new FormatConvertedBitmap(bitmap, PixelFormats.Bgr24, null, 0);
        using var file = File.Create(path);
        new BmpBitmapEncoder { Frames = { BitmapFrame.Create(withoutAlpha) } }.Save(file);
    }

    [LibraryImport("kernel32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool GetFirmwareType(out int type);

    [LibraryImport("user32.dll")]
    private static partial int GetSystemMetrics(int index);
}
