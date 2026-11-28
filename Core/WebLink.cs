using System;
using System.Diagnostics;

namespace VectorRumble
{
    /// <summary>
    /// Opens a web page in the default browser. Desktop does it here; a phone project sets <see cref="PlatformOpener"/>
    /// (an Android intent), because the shared code cannot start the browser itself there.
    /// </summary>
    public static class WebLink
    {
        public static Action<string> PlatformOpener { get; set; }

        /// <summary>Does nothing where opening is not supported, and never throws.</summary>
        public static void Open(string url)
        {
            try
            {
                if (PlatformOpener != null)
                    PlatformOpener(url);
                else if (VectorEngine.Platform.IsDesktop)
                    // without the shell, .NET takes the address for a program to run and fails
                    Process.Start(new ProcessStartInfo(url) { UseShellExecute = true });
            }
            catch (Exception ex)
            {
                Debug.WriteLine($"[WebLink] Could not open {url}: {ex.Message}");
            }
        }
    }
}
