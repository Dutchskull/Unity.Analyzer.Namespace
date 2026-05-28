using System.Collections.Immutable;
using System.Composition;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CodeActions;
using Microsoft.CodeAnalysis.CodeFixes;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace UnityNamespaceAnalyzer
{
    /// <summary>
    /// Code-fix provider that replaces an incorrect namespace with the expected one
    /// as reported by <see cref="UnityNamespaceAnalyzer"/>.
    /// </summary>
    [ExportCodeFixProvider(LanguageNames.CSharp, Name = nameof(UnityNamespaceCodeFixProvider)), Shared]
    public class UnityNamespaceCodeFixProvider : CodeFixProvider
    {
        public override ImmutableArray<string> FixableDiagnosticIds =>
            ImmutableArray.Create(UnityNamespaceAnalyzer.DiagnosticId);

        /// <summary>Supports "Fix all in document / project / solution".</summary>
        public override FixAllProvider GetFixAllProvider() =>
            WellKnownFixAllProviders.BatchFixer;

        public override async Task RegisterCodeFixesAsync(CodeFixContext context)
        {
            Diagnostic diagnostic = context.Diagnostics.First();

            // The expected namespace was stashed in the diagnostic properties by the analyzer.
            if (!diagnostic.Properties.TryGetValue(
                    UnityNamespaceAnalyzer.ExpectedNamespaceKey,
                    out string? expectedNamespace)
                || expectedNamespace is null)
            {
                return;
            }

            SyntaxNode? root = await context.Document
                .GetSyntaxRootAsync(context.CancellationToken)
                .ConfigureAwait(false);

            if (root is null) return;

            context.RegisterCodeFix(
                CodeAction.Create(
                    title:                $"Change namespace to '{expectedNamespace}'",
                    createChangedDocument: ct =>
                        ApplyFixAsync(context.Document, diagnostic, expectedNamespace, ct),
                    equivalenceKey:       $"{nameof(UnityNamespaceCodeFixProvider)}:{expectedNamespace}"),
                diagnostic);
        }

        // ── Fix implementation ────────────────────────────────────────────────────────

        private static async Task<Document> ApplyFixAsync(
            Document          document,
            Diagnostic        diagnostic,
            string            expectedNamespace,
            CancellationToken ct)
        {
            SyntaxNode? root = await document.GetSyntaxRootAsync(ct).ConfigureAwait(false);
            if (root is null) return document;

            // FindNode returns the smallest node covering the span – the Name node.
            SyntaxNode? nameNode = root.FindNode(diagnostic.Location.SourceSpan);
            if (nameNode is null) return document;

            // Parent is the namespace declaration (block or file-scoped).
            SyntaxNode? nsDeclaration = nameNode.Parent;
            if (nsDeclaration is null) return document;

            // Build the replacement name, preserving whitespace/trivia.
            NameSyntax newName = (NameSyntax)SyntaxFactory.ParseName(expectedNamespace)
                .WithLeadingTrivia(nameNode.GetLeadingTrivia())
                .WithTrailingTrivia(nameNode.GetTrailingTrivia());

            SyntaxNode? replacement = nsDeclaration switch
            {
                NamespaceDeclarationSyntax blockNs =>
                    blockNs.WithName(newName),

                FileScopedNamespaceDeclarationSyntax fileNs =>
                    fileNs.WithName(newName),

                _ => null
            };

            if (replacement is null) return document;

            SyntaxNode newRoot = root.ReplaceNode(nsDeclaration, replacement);
            return document.WithSyntaxRoot(newRoot);
        }
    }
}
