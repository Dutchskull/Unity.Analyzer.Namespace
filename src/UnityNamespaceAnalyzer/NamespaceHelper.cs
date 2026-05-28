using System;
using System.IO;
using System.Text.RegularExpressions;

namespace UnityNamespaceAnalyzer
{
    /// <summary>
    /// Helpers for locating the namespace root and computing expected namespaces
    /// by walking the directory tree looking for <c>.namespace</c> or <c>*.asmdef</c> files.
    /// </summary>
    internal static class NamespaceHelper
    {
        // Matches: "name" : "Some.Value"  (handles optional whitespace)
        private static readonly Regex AsmdefNameRegex =
            new("""
                "name"\s*:\s*"([^"]+)"
                """, RegexOptions.Compiled);

        /// <summary>
        /// Walk up the directory tree starting at <paramref name="fileDirectory"/>.
        /// <list type="bullet">
        ///   <item>If a <c>.namespace</c> file is found, its contents are used as the root
        ///         namespace (or <paramref name="baseNamespace"/> when the file is empty).</item>
        ///   <item>If a <c>*.asmdef</c> file is found, its <c>name</c> property is used.</item>
        ///   <item>If neither is found, returns <c>(null, null)</c> – nothing is checked.</item>
        /// </list>
        /// </summary>
        public static (string? RootDir, string? RootNamespace) FindRoot(
            string fileDirectory,
            string? baseNamespace)
        {
            string current = Path.GetFullPath(fileDirectory);

            while (!string.IsNullOrEmpty(current))
            {
                // ── .namespace takes priority over .asmdef ──────────────────────────────
                string nsFile = Path.Combine(current, ".namespace");
#pragma warning disable RS1035
                if (File.Exists(nsFile))
#pragma warning restore RS1035
                {
                    try
                    {
#pragma warning disable RS1035
                        string content = File.ReadAllText(nsFile).Trim();
#pragma warning restore RS1035
                        string? ns = string.IsNullOrEmpty(content) ? baseNamespace : content;
                        // If we have an empty .namespace file and no baseNamespace we cannot
                        // determine the expected namespace – skip analysis.
                        if (ns is null)
                            return (null, null);
                        // Return the parent directory so that the .namespace folder name
                        // becomes a path segment in the expected namespace.
                        string? nsParent = Path.GetDirectoryName(current);
                        return (nsParent ?? current, ns);
                    }
                    catch
                    {
                        // Unreadable file – keep walking up
                    }
                }

                // ── *.asmdef ────────────────────────────────────────────────────────────
                try
                {
#pragma warning disable RS1035
                    foreach (string asmdef in Directory.GetFiles(current, "*.asmdef"))
#pragma warning restore RS1035
                    {
                        string? name = TryParseAsmdefName(asmdef);
                        if (name != null)
                            return (current, name);
                    }
                }
                catch
                {
                    // Directory not accessible – keep walking up
                }

                string? parent = Path.GetDirectoryName(current);
                if (parent is null || parent == current)
                    break; // Reached filesystem root

                current = parent;
            }

            return (null, null);
        }

        /// <summary>
        /// Build the expected namespace from the root namespace and the relative path
        /// between <paramref name="rootDir"/> and <paramref name="fileDirectory"/>.
        /// </summary>
        public static string ComputeExpectedNamespace(
            string rootDir,
            string rootNamespace,
            string fileDirectory)
        {
            rootDir       = Path.GetFullPath(rootDir);
            fileDirectory = Path.GetFullPath(fileDirectory);

            if (string.Equals(rootDir, fileDirectory, StringComparison.OrdinalIgnoreCase))
                return rootNamespace;

            string fromWithSep = rootDir.TrimEnd(
                                     Path.DirectorySeparatorChar,
                                     Path.AltDirectorySeparatorChar)
                                 + Path.DirectorySeparatorChar;

            if (!fileDirectory.StartsWith(fromWithSep, StringComparison.OrdinalIgnoreCase))
                return rootNamespace; // Safety fallback

            string relativePart = fileDirectory
                .Substring(fromWithSep.Length)
                .TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);

            if (string.IsNullOrEmpty(relativePart))
                return rootNamespace;

            string[] segments = relativePart.Split(
                [Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar],
                StringSplitOptions.RemoveEmptyEntries);

            return rootNamespace + "." + string.Join(".", segments);
        }

        // ── Private helpers ─────────────────────────────────────────────────────────────

        private static string? TryParseAsmdefName(string filePath)
        {
            try
            {
#pragma warning disable RS1035
                string content = File.ReadAllText(filePath);
#pragma warning restore RS1035
                Match match   = AsmdefNameRegex.Match(content);
                return match.Success ? match.Groups[1].Value : null;
            }
            catch
            {
                return null;
            }
        }
    }
}
