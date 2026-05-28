using System.Collections.Immutable;
using System.IO;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Diagnostics;

namespace UnityNamespaceAnalyzer
{
    /// <summary>
    /// Warns when a C# namespace does not match the folder structure as anchored by
    /// a <c>.namespace</c> file (or a <c>*.asmdef</c> file).
    ///
    /// <para>
    /// <b>Resolution order (walks upward from the source file):</b>
    /// <list type="number">
    ///   <item>
    ///     <c>.namespace</c> file – its content is the root namespace.
    ///     If the file is empty, the <c>dotnet_diagnostic.uns001.base_namespace</c>
    ///     value from <c>.editorconfig</c> is used instead.
    ///   </item>
    ///   <item>
    ///     <c>*.asmdef</c> file – the <c>name</c> JSON property becomes the root namespace.
    ///   </item>
    ///   <item>
    ///     If neither file is found the file is <b>not checked</b>.
    ///   </item>
    /// </list>
    /// </para>
    ///
    /// <para>
    /// <b>.editorconfig configuration:</b>
    /// <code>
    /// [*.cs]
    /// dotnet_diagnostic.uns001.base_namespace = MyGame
    /// </code>
    /// </para>
    /// </summary>
    [DiagnosticAnalyzer(LanguageNames.CSharp)]
    public class UnityNamespaceAnalyzer : DiagnosticAnalyzer
    {
        // ── Public constants ──────────────────────────────────────────────────────────

        public const string DiagnosticId         = "UNS001";
        public const string ExpectedNamespaceKey = "ExpectedNamespace";

        // Key used in .editorconfig to supply a fallback base namespace
        private const string EditorConfigKey = "dotnet_diagnostic.uns001.base_namespace";

        // ── Diagnostic descriptor ─────────────────────────────────────────────────────

        private static readonly DiagnosticDescriptor Rule = new(
            id:                 DiagnosticId,
            title:              "Namespace does not match folder structure",
            messageFormat:      "Namespace '{0}' does not match expected namespace '{1}'",
            category:           "Naming",
            defaultSeverity:    DiagnosticSeverity.Warning,
            isEnabledByDefault: true,
            description:
                "The namespace should reflect the folder hierarchy relative to the " +
                "nearest .namespace or .asmdef file. " +
                "Configure the base namespace in .editorconfig with " +
                "'dotnet_diagnostic.uns001.base_namespace = <value>'.");

        public override ImmutableArray<DiagnosticDescriptor> SupportedDiagnostics =>
            ImmutableArray.Create(Rule);

        // ── Initialization ────────────────────────────────────────────────────────────

        public override void Initialize(AnalysisContext context)
        {
            context.ConfigureGeneratedCodeAnalysis(GeneratedCodeAnalysisFlags.None);
            context.EnableConcurrentExecution();
            context.RegisterSyntaxTreeAction(Analyze);
        }

        // ── Core analysis ─────────────────────────────────────────────────────────────

        private static void Analyze(SyntaxTreeAnalysisContext ctx)
        {
            string filePath = ctx.Tree.FilePath;
            if (string.IsNullOrEmpty(filePath))
                return;

            string? fileDir = Path.GetDirectoryName(filePath);
            if (string.IsNullOrEmpty(fileDir))
                return;

            // Optional base namespace from .editorconfig
            ctx.Options.AnalyzerConfigOptionsProvider
               .GetOptions(ctx.Tree)
               .TryGetValue(EditorConfigKey, out string? baseNamespace);

            // Walk up looking for .namespace / .asmdef
            (string? rootDir, string? rootNamespace) = NamespaceHelper.FindRoot(fileDir, baseNamespace);
            if (rootDir is null || rootNamespace is null)
                return; // No anchor file found – skip this file entirely

            string expected = NamespaceHelper.ComputeExpectedNamespace(rootDir, rootNamespace, fileDir);

            // Check every namespace declaration in the file (block-style and file-scoped)
            SyntaxNode syntaxRoot = ctx.Tree.GetRoot(ctx.CancellationToken);

            foreach (SyntaxNode? node in syntaxRoot.DescendantNodes())
            {
                string?   actual   = null;
                Location? location = null;

                switch (node)
                {
                    case NamespaceDeclarationSyntax blockNs:
                        actual   = blockNs.Name.ToString();
                        location = blockNs.Name.GetLocation();
                        break;

                    case FileScopedNamespaceDeclarationSyntax fileNs:
                        actual   = fileNs.Name.ToString();
                        location = fileNs.Name.GetLocation();
                        break;
                }

                if (actual is null || location is null)
                    continue;

                if (actual == expected)
                    continue;

                // Stash the expected namespace in the diagnostic properties so the
                // code-fix provider can read it without re-running the analysis.
                ImmutableDictionary<string, string?> props = ImmutableDictionary<string, string?>.Empty
                    .Add(ExpectedNamespaceKey, expected);

                ctx.ReportDiagnostic(Diagnostic.Create(
                    Rule,
                    location,
                    props,
                    actual,
                    expected));
            }
        }
    }
}
