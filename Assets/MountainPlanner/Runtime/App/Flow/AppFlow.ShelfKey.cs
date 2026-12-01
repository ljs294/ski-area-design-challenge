using System;
using System.IO;
using UnityEngine;

namespace MountainPlanner.App.Flow
{
    /// <summary>
    /// -shelfkey &lt;out.txt&gt; (task 4.34): writes the build's half of the benchmark shelf's key (the sidecar version, the
    /// pacing's hash, the Simulation and Domain assemblies) and quits, before any scene. The demo compares it with each shelf
    /// save's key before it opens one, and rebuilds the save first when they differ.
    /// </summary>
    public sealed partial class AppFlow
    {
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        static void ShelfKeyAtBoot()
        {
            var args = Environment.GetCommandLineArgs();
            int i = Array.IndexOf(args, "-shelfkey");
            if (i < 0) return;
            if (i + 1 >= args.Length || args[i + 1].StartsWith("-")) { Debug.LogWarning("[Shelf] -shelfkey needs a file"); Application.Quit(1); return; }
            string path = Path.GetFullPath(args[i + 1]);
            string dir = Path.GetDirectoryName(path);
            if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
            File.WriteAllText(path, MountainViewer.BuildKeyText());
            Debug.Log("[Shelf] the build's key went to " + path);
            Application.Quit(0);
        }
    }
}
