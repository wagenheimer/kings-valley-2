#nullable enable
using System;
using System.Diagnostics;

namespace KingsValley.Engine.Platform;

/// <summary>
/// Opens a folder or a document with the operating system's default handler, outside the game process.
/// </summary>
/// <remarks>
/// <c>UseShellExecute = true</c> runs Windows <c>ShellExecuteEx</c> inside the game. The game's main thread
/// is not an STA thread, which ShellExecuteEx requires, and it loads the PC's Explorer shell extensions
/// (cloud drives, antivirus, archivers) into the game. On some PCs that froze the game and then closed it
/// when the player pressed FOLDER, and no exception reached managed code. Starting <c>explorer.exe</c>
/// (or <c>open</c> / <c>xdg-open</c>) as a separate process keeps that work out of the game.
/// </remarks>
public static class ShellLauncher
{
    /// <summary>Opens <paramref name="path"/> (a folder or a file). Returns false and logs when it cannot.</summary>
    public static bool Open(string path)
    {
        try
        {
            using Process? process = Process.Start(CreateStartInfo(path, CurrentOs()));
            return true;
        }
        catch (Exception ex)
        {
            Console.WriteLine($"[ShellLauncher] Cannot open '{path}': {ex.Message}");
            return false;
        }
    }

    /// <summary>The operating systems <see cref="CreateStartInfo"/> distinguishes.</summary>
    public enum HostOs { Windows, MacOs, Linux }

    /// <summary>Builds the out-of-process launch for <paramref name="path"/> on <paramref name="os"/>.</summary>
    public static ProcessStartInfo CreateStartInfo(string path, HostOs os)
    {
        if (string.IsNullOrWhiteSpace(path))
            throw new ArgumentException("A path is required.", nameof(path));

        string program = os switch
        {
            HostOs.Windows => "explorer.exe",
            HostOs.MacOs => "open",
            _ => "xdg-open",
        };

        // ArgumentList keeps a path with spaces ("Application Support", "Program Files") as one argument.
        var info = new ProcessStartInfo(program) { UseShellExecute = false, CreateNoWindow = true };
        info.ArgumentList.Add(path);
        return info;
    }

    private static HostOs CurrentOs() =>
        OperatingSystem.IsWindows() ? HostOs.Windows
        : OperatingSystem.IsMacOS() ? HostOs.MacOs
        : HostOs.Linux;
}
