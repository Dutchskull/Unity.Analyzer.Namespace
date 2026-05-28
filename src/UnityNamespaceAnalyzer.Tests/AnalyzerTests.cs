using System;
using System.Collections.Immutable;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.Diagnostics;
using Microsoft.CodeAnalysis.Text;
using Xunit;
using NS = UnityNamespaceAnalyzer.NamespaceHelper;

namespace UnityNamespaceAnalyzer.Tests
{
    // ── NamespaceHelper unit tests ────────────────────────────────────────────────────

    public class NamespaceHelperTests : IDisposable
    {
        private readonly string _root;

        public NamespaceHelperTests()
        {
            _root = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString());
            Directory.CreateDirectory(_root);
        }

        public void Dispose() => Directory.Delete(_root, recursive: true);

        // ── FindRoot ─────────────────────────────────────────────────────────────────

        [Fact]
        public void FindRoot_NoAnchorFile_ReturnsNull()
        {
            string dir = CreateDir("A", "B");
            (string? rootDir, string? ns) = NS.FindRoot(dir, baseNamespace: null);
            Assert.Null(rootDir);
            Assert.Null(ns);
        }

        [Fact]
        public void FindRoot_DotNamespaceInSameDir_ReturnsContent()
        {
            string dir = CreateDir("Scripts");
            WriteFile(dir, ".namespace", "MyGame");

            (string? rootDir, string? ns) = NS.FindRoot(dir, baseNamespace: null);

            Assert.Equal(rootDir, dir, StringComparer.OrdinalIgnoreCase);
            Assert.Equal("MyGame", ns);
        }

        [Fact]
        public void FindRoot_DotNamespaceInParentDir_WalksUp()
        {
            WriteFile(_root, ".namespace", "MyGame");
            string deep = CreateDir("Assets", "Scripts", "Player");

            (string? rootDir, string? ns) = NS.FindRoot(deep, baseNamespace: null);

            Assert.Equal(_root, rootDir, StringComparer.OrdinalIgnoreCase);
            Assert.Equal("MyGame", ns);
        }

        [Fact]
        public void FindRoot_EmptyDotNamespace_UsesBaseNamespace()
        {
            string dir = CreateDir("Scripts");
            WriteFile(dir, ".namespace", "");

            (string? rootDir, string? ns) = NS.FindRoot(dir, baseNamespace: "Fallback");

            Assert.Equal(dir, rootDir, StringComparer.OrdinalIgnoreCase);
            Assert.Equal("Fallback", ns);
        }

        [Fact]
        public void FindRoot_EmptyDotNamespaceNoBase_ReturnsNull()
        {
            string dir = CreateDir("Scripts");
            WriteFile(dir, ".namespace", "");

            (string? rootDir, string? ns) = NS.FindRoot(dir, baseNamespace: null);

            Assert.Null(rootDir);
            Assert.Null(ns);
        }

        [Fact]
        public void FindRoot_AsmdefFile_UsesNameProperty()
        {
            string dir = CreateDir("MyAssembly");
            WriteFile(dir, "MyAssembly.asmdef", """{ "name": "Com.Example.MyAssembly" }""");

            (string? rootDir, string? ns) = NS.FindRoot(dir, baseNamespace: null);

            Assert.Equal(dir, rootDir, StringComparer.OrdinalIgnoreCase);
            Assert.Equal("Com.Example.MyAssembly", ns);
        }

        [Fact]
        public void FindRoot_DotNamespaceTakesPriorityOverAsmdef()
        {
            string dir = CreateDir("Scripts");
            WriteFile(dir, ".namespace", "Override");
            WriteFile(dir, "Game.asmdef", """{ "name": "Game.Assembly" }""");

            (_, string? ns) = NS.FindRoot(dir, baseNamespace: null);

            Assert.Equal("Override", ns);
        }

        // ── ComputeExpectedNamespace ──────────────────────────────────────────────────

        [Fact]
        public void Compute_SameDirectory_ReturnsRootNamespace()
        {
            string result = NS.ComputeExpectedNamespace(_root, "MyGame", _root);
            Assert.Equal("MyGame", result);
        }

        [Fact]
        public void Compute_OneLevel_AppendsFolder()
        {
            string sub = CreateDir("Player");
            string result = NS.ComputeExpectedNamespace(_root, "MyGame", sub);
            Assert.Equal("MyGame.Player", result);
        }

        [Fact]
        public void Compute_DeepPath_AppendsAllSegments()
        {
            string deep = CreateDir("Assets", "Scripts", "Player", "Movement");
            string result = NS.ComputeExpectedNamespace(_root, "MyGame", deep);
            Assert.Equal("MyGame.Assets.Scripts.Player.Movement", result);
        }

        // ── Helpers ──────────────────────────────────────────────────────────────────

        private string CreateDir(params string[] segments)
        {
            string path = Path.Combine(new[] { _root }.Concat(segments).ToArray());
            Directory.CreateDirectory(path);
            return path;
        }

        private static void WriteFile(string dir, string name, string content) =>
            File.WriteAllText(Path.Combine(dir, name), content);
    }

    // ── Analyzer integration tests ────────────────────────────────────────────────────

    public class AnalyzerIntegrationTests : IDisposable
    {
        private readonly string _root;

        public AnalyzerIntegrationTests()
        {
            _root = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString());
            Directory.CreateDirectory(_root);
        }

        public void Dispose()
        {
            GC.SuppressFinalize(this);
            Directory.Delete(_root, recursive: true);
        }

        [Fact]
        public async Task NoAnchorFile_NoDiagnostics()
        {
            string dir = Path.Combine(_root, "Scripts");
            Directory.CreateDirectory(dir);

            string code = "namespace Wrong.Namespace { }";
            ImmutableArray<Diagnostic> diags = await RunAnalyzerAsync(code, Path.Combine(dir, "Test.cs"));

            Assert.Empty(diags);
        }

        [Fact]
        public async Task CorrectNamespace_NoDiagnostics()
        {
            await File.WriteAllTextAsync(Path.Combine(_root, ".namespace"), "MyGame");
            string dir = Path.Combine(_root, "Player");
            Directory.CreateDirectory(dir);

            string code = "namespace MyGame.Player { class Foo {} }";
            ImmutableArray<Diagnostic> diags = await RunAnalyzerAsync(code, Path.Combine(dir, "Foo.cs"));

            Assert.Empty(diags);
        }

        [Fact]
        public async Task WrongNamespace_BlockStyle_OneDiagnostic()
        {
            await File.WriteAllTextAsync(Path.Combine(_root, ".namespace"), "MyGame");
            string dir = Path.Combine(_root, "Player");
            Directory.CreateDirectory(dir);

            string code = "namespace Wrong.Namespace { class Foo {} }";
            ImmutableArray<Diagnostic> diags = await RunAnalyzerAsync(code, Path.Combine(dir, "Foo.cs"));

            Diagnostic d = Assert.Single(diags);
            Assert.Equal(UnityNamespaceAnalyzer.DiagnosticId, d.Id);
            Assert.True(d.Properties.TryGetValue(
                UnityNamespaceAnalyzer.ExpectedNamespaceKey, out string? exp));
            Assert.Equal("MyGame.Player", exp);
        }

        [Fact]
        public async Task WrongNamespace_FileScopedStyle_OneDiagnostic()
        {
            await File.WriteAllTextAsync(Path.Combine(_root, ".namespace"), "MyGame");
            string dir = Path.Combine(_root, "UI");
            Directory.CreateDirectory(dir);

            string code = "namespace Wrong.Namespace;";
            ImmutableArray<Diagnostic> diags = await RunAnalyzerAsync(code, Path.Combine(dir, "HudView.cs"));

            Diagnostic d = Assert.Single(diags);
            Assert.Equal("MyGame.UI", d.Properties[UnityNamespaceAnalyzer.ExpectedNamespaceKey]);
        }

        [Fact]
        public async Task AsmdefFile_WrongNamespace_OneDiagnostic()
        {
            await File.WriteAllTextAsync(
                Path.Combine(_root, "Game.Core.asmdef"),
                """{ "name": "Game.Core" }""");

            string dir = Path.Combine(_root, "Services");
            Directory.CreateDirectory(dir);

            const string code = "namespace Whatever { }";
            ImmutableArray<Diagnostic> diags = await RunAnalyzerAsync(code, Path.Combine(dir, "Service.cs"));

            Diagnostic d = Assert.Single(diags);
            Assert.Equal("Game.Core.Services",
                d.Properties[UnityNamespaceAnalyzer.ExpectedNamespaceKey]);
        }

        [Fact]
        public async Task AsmdefFile_InSubDir_WalksUp()
        {
            // .asmdef is one level above the file
            await File.WriteAllTextAsync(
                Path.Combine(_root, "MyLib.asmdef"),
                """{ "name": "MyLib" }""");

            string dir = Path.Combine(_root, "Utils", "Math");
            Directory.CreateDirectory(dir);

            const string code = "namespace Wrong { }";
            ImmutableArray<Diagnostic> diags = await RunAnalyzerAsync(code, Path.Combine(dir, "MathHelper.cs"));

            Diagnostic d = Assert.Single(diags);
            Assert.Equal("MyLib.Utils.Math",
                d.Properties[UnityNamespaceAnalyzer.ExpectedNamespaceKey]);
        }

        // ── Helper ────────────────────────────────────────────────────────────────────

        private static async Task<ImmutableArray<Diagnostic>> RunAnalyzerAsync(
            string code,
            string filePath)
        {
            SyntaxTree tree = CSharpSyntaxTree.ParseText(
                SourceText.From(code),
                path: filePath);

            CSharpCompilation compilation = CSharpCompilation.Create(
                assemblyName: "TestAssembly",
                syntaxTrees: [tree],
                references: [MetadataReference.CreateFromFile(typeof(object).Assembly.Location)],
                options:      new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary));

            UnityNamespaceAnalyzer analyzer = new();
            AnalyzerOptions analyzerOptions = new(
                ImmutableArray<AdditionalText>.Empty);

            CompilationWithAnalyzers compilationWithAnalyzers = compilation.WithAnalyzers(
                [analyzer],
                analyzerOptions);

            return await compilationWithAnalyzers
                .GetAnalyzerDiagnosticsAsync(CancellationToken.None);
        }
    }
}
