#if UNITY_EDITOR
using System;
using System.IO;

// Copy this file into the Unity project's Assets/Editor alongside the export script.
// Set MILIRAXIAN_MOD_ROOT to the absolute path of the source checkout before starting Unity.
internal static class MiliraXianExportPaths
{
    private const string RootVariable = "MILIRAXIAN_MOD_ROOT";

    internal static string ModRoot => TryGetRoot(out string root) ? root
        : throw new InvalidOperationException("Set " + RootVariable + " to the absolute path of the MiliraXian source checkout before starting Unity.");

    internal static string WindowsBundleDirectory => Path.Combine(ModRoot, "Content", "AssetBundles", "Windows");

    internal static bool TryGetRoot(out string root)
    {
        root = null;
        string requested = Environment.GetEnvironmentVariable(RootVariable);
        if (string.IsNullOrWhiteSpace(requested) || !Path.IsPathRooted(requested)
            || !File.Exists(Path.Combine(requested, "MiliraXian_NeiyuLaw.sln"))
            || !File.Exists(Path.Combine(requested, "LoadFolders.xml"))) return false;

        root = Path.GetFullPath(requested);
        return true;
    }
}
#endif
