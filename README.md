# UnityNamespaceAnalyzer

A Roslyn analyzer and code-fix provider that enforces namespace conventions based on
folder structure, anchored by `.namespace` or `*.asmdef` files.

---

## How it works

When analysing a `.cs` file the analyzer walks **up** the directory tree looking for
an anchor file:

| Anchor file | Root namespace used |
|---|---|
| `.namespace` (with content) | The file's content |
| `.namespace` (empty) | `base_namespace` from `.editorconfig` |
| `*.asmdef` | The JSON `"name"` field |
| Neither found | **File is skipped – no check performed** |

Once the root directory and root namespace are resolved the expected namespace is:

```
<root_namespace>[.<Folder>.<SubFolder>…]
```

where `<Folder>.<SubFolder>…` is the path from the anchor directory to the file's directory.

### Example

```
Assets/
├── Game.Core.asmdef          ← { "name": "Game.Core" }
├── Player/
│   └── PlayerController.cs   ← expected namespace: Game.Core.Player
└── UI/
    └── HUD/
        └── HudView.cs        ← expected namespace: Game.Core.UI.HUD
```

---

## Configuration

### Option A – `.namespace` file

Place a `.namespace` file in any folder.  Its content is the root namespace for
everything inside that folder (recursively).

```
MyGame.Features.Combat
```

Leave it **empty** to inherit the base namespace from `.editorconfig` (see below).

### Option B – `.asmdef` file

Unity assembly definition files are supported automatically.  The `"name"` field is
used as the root namespace.

### Option C – base namespace in `.editorconfig`

Used when a `.namespace` file exists but is empty:

```ini
[*.cs]
dotnet_diagnostic.uns001.base_namespace = MyGame
```

---

## Diagnostic

| ID | Severity | Message |
|---|---|---|
| `UNS001` | Warning | `Namespace 'X' does not match expected namespace 'Y'` |

The analyzer handles both classic block namespaces and C# 10 file-scoped namespaces.

---

## Code fix

Hovering over the warning in Visual Studio / Rider offers:

> **Change namespace to 'Game.Core.Player'**

"Fix all" is supported for the entire document, project, or solution.

---

## Installation

### As an analyzer DLL (direct reference)

Build the project in Release:

```sh
dotnet build src/UnityNamespaceAnalyzer -c Release
```

Then add an `<Analyzer>` reference in your game project's `.csproj` (or
`Directory.Build.props`):

```xml
<ItemGroup>
  <Analyzer Include="path/to/UnityNamespaceAnalyzer.dll" />
</ItemGroup>
```

### As a NuGet package

```sh
dotnet pack src/UnityNamespaceAnalyzer -c Release
```

Then reference the resulting `.nupkg` from a local feed, or publish to NuGet.org and
reference it normally:

```xml
<PackageReference Include="UnityNamespaceAnalyzer" Version="1.0.0">
  <PrivateAssets>all</PrivateAssets>
  <IncludeAssets>runtime; build; native; contentfiles; analyzers; buildtransitive</IncludeAssets>
</PackageReference>
```

### Unity

Unity generates `.csproj` files for each assembly definition.  Create a
`Directory.Build.props` at the root of your Unity project:

```xml
<Project>
  <ItemGroup>
    <Analyzer Include="$(MSBuildThisFileDirectory)Tools/UnityNamespaceAnalyzer.dll" />
  </ItemGroup>
</Project>
```

> **Note:** Changes to `.namespace` or `.asmdef` files will not automatically
> re-trigger analysis in Rider/VS.  Touch (save) any `.cs` file in the affected
> folder to force re-analysis, or restart the IDE language server.

---

## Running the tests

```sh
dotnet test tests/UnityNamespaceAnalyzer.Tests
```

---

## Project structure

```
UnityNamespaceAnalyzer/
├── UnityNamespaceAnalyzer.sln
├── README.md
├── src/
│   └── UnityNamespaceAnalyzer/
│       ├── UnityNamespaceAnalyzer.csproj
│       ├── NamespaceHelper.cs           ← file-system logic (FindRoot, ComputeExpectedNamespace)
│       ├── UnityNamespaceAnalyzer.cs    ← DiagnosticAnalyzer (UNS001)
│       └── UnityNamespaceCodeFixProvider.cs
└── tests/
    └── UnityNamespaceAnalyzer.Tests/
        ├── UnityNamespaceAnalyzer.Tests.csproj
        └── AnalyzerTests.cs
```
