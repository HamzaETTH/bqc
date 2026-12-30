using System.IO.Compression;
using System.Net.Http;
using System.Security.Cryptography;

namespace Bqc;

// The public ZIP leaves Microsoft's Windows SDK components with NuGet.
// A normal SDK publish already supplies them and never needs setup.
internal static class WindowsSupport
{
    const string Package = "https://api.nuget.org/v3-flatcontainer/microsoft.windows.sdk.net.ref/10.0.19041.87/microsoft.windows.sdk.net.ref.10.0.19041.87.nupkg";
    const string Hash = "A40057B09A13EFEDE843B5189839E73E04D013D5C6420F45B6009ABC8DDBA220";
    static readonly string[] Files = ["Microsoft.Windows.SDK.NET.dll", "WinRT.Runtime.dll"];
    static string Destination(string file) => Path.Combine(AppContext.BaseDirectory, file);

    public static bool IsInstalled => Files.All(file => File.Exists(Destination(file)));

    public static bool Install()
    {
        var answer = MessageBox.Show(
            "BQC needs two Windows components to talk to Bluetooth devices. " +
            "Download them from Microsoft's NuGet feed into this folder?\n\n" +
            "The Microsoft Windows SDK terms apply to those components. " +
            "See https://aka.ms/WinSDKLicenseURL or the setup section in FLYOUT.md. " +
            "Choose Yes only if you agree to those terms.\n\n" +
            "BQC itself is free software under the GNU GPL v3.",
            "Set up BQC Plus", MessageBoxButton.YesNo, MessageBoxImage.Question, MessageBoxResult.No);
        if (answer != MessageBoxResult.Yes) return false;

        DownloadComponents();
        return true;
    }

    static void DownloadComponents()
    {
        using var client = new HttpClient { Timeout = TimeSpan.FromSeconds(90) };
        // Stream to a temporary file so the tray doesn't retain a package-sized buffer.
        using var file = new FileStream(Destination(Path.GetRandomFileName()), FileMode.CreateNew,
            FileAccess.ReadWrite, FileShare.None, 81920, FileOptions.DeleteOnClose);
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(90));
        using var stream = client.GetStreamAsync(Package, timeout.Token).GetAwaiter().GetResult();
        stream.CopyToAsync(file, timeout.Token).GetAwaiter().GetResult();
        file.Position = 0;
        if (Convert.ToHexString(SHA256.HashData(file)) != Hash)
            throw new InvalidDataException("The Windows support package failed verification. No files were installed.");

        file.Position = 0;
        using var package = new ZipArchive(file, ZipArchiveMode.Read);
        foreach (var name in Files)
        {
            var entry = package.GetEntry("lib/net9.0/" + name) ?? throw new InvalidDataException(name + " is missing.");
            var target = Destination(name);
            var temp = target + "." + Guid.NewGuid().ToString("N") + ".tmp";
            try
            {
                entry.ExtractToFile(temp);
                if (File.Exists(target))
                {
                    using var existing = File.OpenRead(target);
                    using var expected = File.OpenRead(temp);
                    if (!SHA256.HashData(existing).SequenceEqual(SHA256.HashData(expected)))
                        throw new IOException($"A different {name} is already here. Extract BQC Plus into a new folder.");
                }
                else File.Move(temp, target);
            }
            finally { File.Delete(temp); }
        }
    }
}
