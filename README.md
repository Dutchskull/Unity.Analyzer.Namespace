# UnityNamespaceAnalyzer

A Roslyn analyzer and code-fix provider that enforces namespace conventions
based on folder structure, anchored by `.namespace` or `*.asmdef` files.

---

## Quick start

```sh
# 1. Build the analyzer
dotnet build src/UnityNamespaceAnalyzer -c Release

# 2. Reference the DLL in your project
#    Add to your .csproj or Directory.Build.props:
#    <Analyzer Include="path/to/UnityNamespaceAnalyzer.dll" />

# 3. Place a .namespace anchor file in your source folder:
#    echo "MyGame" > Assets/Scripts/.namespace

# 4. Files under Assets/Scripts/ are now checked.
#    Assets/Scripts/Player.cs with namespace "MyGame.Scripts.Player" is correct.
#    Assets/Scripts/Player.cs with namespace "Wrong" triggers UNS001.
```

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
<root_namespace>[.<AnchorFolder>][.<SubFolder>…]
```

where `<AnchorFolder>` is the folder containing the anchor file (always present
for `.namespace`; omitted for `.asmdef`), and `<SubFolder>…` is the path below
it.

### Example

```
Assets/
├── Game.Core.asmdef          ← root namespace: "Game.Core"
├── Scripts/
│   ├── .namespace            ← content: "MyGame"
│   └── Player/
│       └── PlayerController.cs  ← expected: MyGame.Scripts.Player
└── UI/
    └── HUD/
        └── HudView.cs        ← from asmdef: expected Game.Core.UI.HUD
```

---

## Installation

### Option 1 – Direct DLL reference

Build the analyzer and reference it in any C# project (game, library, editor tool):

```sh
dotnet build src/UnityNamespaceAnalyzer -c Release
```

Add to your `.csproj` or a shared `Directory.Build.props`:

```xml
<ItemGroup>
  <Analyzer Include="path/to/UnityNamespaceAnalyzer.dll" />
</ItemGroup>
```

### Option 2 – NuGet package

```sh
dotnet pack src/UnityNamespaceAnalyzer -c Release
```

Reference from a local feed or NuGet.org:

```xml
<PackageReference Include="UnityNamespaceAnalyzer" Version="1.0.0">
  <PrivateAssets>all</PrivateAssets>
  <IncludeAssets>runtime; build; native; contentfiles; analyzers; buildtransitive</IncludeAssets>
</PackageReference>
```

### Option 3 – Unity project

Unity generates `.csproj` files for each assembly definition.  To apply the
analyzer to every assembly, create a `Directory.Build.props` at the root of
your Unity project:

```xml
<Project>
  <ItemGroup>
    <Analyzer Include="$(MSBuildThisFileDirectory)Tools/UnityNamespaceAnalyzer.dll" />
  </ItemGroup>
</Project>
```

Build and deploy in one step:

```sh
dotnet build src/UnityNamespaceAnalyzer -c Release -p:DeployToUnity=true
```

This copies `UnityNamespaceAnalyzer.dll` and `.pdb` into `Tools/` beside your
`Directory.Build.props`.  Re-run whenever you update the analyzer.

---

## Configuration

Once the analyzer is referenced, choose how to declare the root namespace for
each folder tree.

### Option A – `.namespace` file (recommended)

Place a `.namespace` file in any folder.  Its content is the root namespace for
everything inside that folder and its subfolders:

```
# Assets/Scripts/.namespace
MyGame
```

Expected namespaces for files under `Assets/Scripts/`:
- `Assets/Scripts/Player.cs` → `MyGame.Scripts.Player`
- `Assets/Scripts/UI/HudView.cs` → `MyGame.Scripts.UI.HudView`

Leave the file **empty** to inherit from `.editorconfig` (Option C below).

### Option B – `.asmdef` file

Unity assembly-definition files are picked up automatically.  The `"name"` JSON
field is used as the root namespace.  The `.asmdef` folder itself is **not**
appended as a namespace segment:

```json
// Assets/Game.Core.asmdef
{ "name": "Game.Core" }
```

Expected namespaces:
- `Assets/Player.cs` → `Game.Core.Player`
- `Assets/UI/HudView.cs` → `Game.Core.UI.HudView`

### Option C – base namespace in `.editorconfig`

Used when a `.namespace` file exists but is **empty**.  The value comes from
the `uns001.base_namespace` entry:

```ini
[*.cs]
dotnet_diagnostic.uns001.base_namespace = MyGame
```

A folder with an empty `.namespace` triggers the fallback and still contributes
its folder name to the expected namespace.

> **Note:** Changes to `.namespace` or `.asmdef` files do not automatically
> re-trigger analysis.  Save (touch) any `.cs` file in the affected folder,
> or restart the IDE language server.

---

## Diagnostic

| ID | Severity | Message |
|---|---|---|
| `UNS001` | Warning | `Namespace 'X' does not match expected namespace 'Y'` |

Handles both classic `namespace X { }` and C# 10 file-scoped `namespace X;`.

---

## Code fix

Hovering over the warning in Visual Studio / Rider offers:

> **Change namespace to 'Game.Core.Player'**

"Fix all" is supported — fix one file, a project, or the whole solution at once.

---

## Running the tests

```sh
dotnet test src/UnityNamespaceAnalyzer.Tests
```

---

## Manual testing in Unity

The repository includes a pre-configured Unity project at
`src/NamespaceAnalyzer.Unity/` with test scripts to verify the analyzer
inside the Unity IDE.

### Prerequisites

- Unity 6000.4.x (or later)
- .NET 8.0+ SDK

### Setup

```sh
# 1. Deploy the analyzer to the Unity project
dotnet build src/UnityNamespaceAnalyzer -c Release -p:DeployToUnity=true

# 2. Open src/NamespaceAnalyzer.Unity/ in Unity Hub
#    Unity generates .csproj files automatically on first open.

# 3. Open in Rider or Visual Studio
#    Directory.Build.props loads the analyzer for every assembly.
```

### Verify

Open the test files and confirm the expected behavior:

| File | Anchor | Root namespace | Namespace declared | Expected result |
|---|---|---|---|---|
| `Tests/CorrectNamespace.cs` | `.namespace` (content: `MyGame`) | `MyGame` | `MyGame.Tests` | No warning |
| `Tests/WrongNamespace.cs` | `.namespace` (content: `MyGame`) | `MyGame` | `Something.Else` | **UNS001** |
| `Tests/SubDir/CorrectNamespace.cs` | `.namespace` (parent) | `MyGame` | `MyGame.Tests.SubDir` | No warning |
| `Tests/SubDir/WrongNamespace.cs` | `.namespace` (parent) | `MyGame` | `Wrong` | **UNS001** |
| `Tests_Asmdef/CorrectNamespace.cs` | `MyGame.Animations.asmdef` | `MyGame.Animations` | `MyGame.Animations` | No warning |
| `Tests_Asmdef/WrongNamespace.cs` | `MyGame.Animations.asmdef` | `MyGame.Animations` | `Bad` | **UNS001** |
| `Tests_Asmdef/SubDir/CorrectNamespace.cs` | `.asmdef` (parent) | `MyGame.Animations` | `MyGame.Animations.SubDir` | No warning |
| `Tests_EditorConfig/CorrectNamespace.cs` | `.namespace` (empty) + `.editorconfig` | `MyGame` | `MyGame.Tests_EditorConfig` | No warning |
| `Tests_EditorConfig/WrongNamespace.cs` | `.namespace` (empty) + `.editorconfig` | `MyGame` | `Wrong` | **UNS001** |
| `Tests_EditorConfig/SubDir/CorrectNamespace.cs` | `.namespace` (parent, empty) | `MyGame` | `MyGame.Tests_EditorConfig.SubDir` | No warning |

After modifying a `.namespace` or `.asmdef` file, save any `.cs` file in the
affected folder (or restart the IDE language server) to trigger re-analysis.

---

## Project structure

```
UnityNamespaceAnalyzer/
├── UnityNamespaceAnalyzer.sln
├── README.md
├── src/
│   ├── UnityNamespaceAnalyzer/                    ← Roslyn analyzer DLL
│   │   ├── UnityNamespaceAnalyzer.csproj
│   │   ├── NamespaceHelper.cs                     file-system logic
│   │   ├── UnityNamespaceAnalyzer.cs              DiagnosticAnalyzer (UNS001)
│   │   └── UnityNamespaceCodeFixProvider.cs
│   ├── UnityNamespaceAnalyzer.Tests/              ← dotnet tests
│   │   ├── UnityNamespaceAnalyzer.Tests.csproj
│   │   └── AnalyzerTests.cs
│   └── NamespaceAnalyzer.Unity/                   ← Unity project for manual testing
│       ├── Directory.Build.props                  references the analyzer DLL
│       ├── .editorconfig                          base namespace fallback
│       ├── Tools/                                 deployed analyzer DLL (gitignored)
│       └── Assets/
│           ├── Tests/                             .namespace anchor + scripts
│           │   ├── .namespace
│           │   ├── CorrectNamespace.cs
│           │   ├── WrongNamespace.cs
│           │   └── SubDir/
│           ├── Tests_Asmdef/                      .asmdef anchor + scripts
│           │   ├── MyGame.Animations.asmdef
│           │   ├── CorrectNamespace.cs
│           │   ├── WrongNamespace.cs
│           │   └── SubDir/
│           └── Tests_EditorConfig/                empty .namespace + .editorconfig
│               ├── .namespace
│               ├── CorrectNamespace.cs
│               ├── WrongNamespace.cs
│               └── SubDir/
```
