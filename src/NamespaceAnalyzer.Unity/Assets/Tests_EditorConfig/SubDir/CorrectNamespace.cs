namespace MyGame.Tests_EditorConfig.SubDir
{
    public static class CorrectNamespace
    {
        // Expected: no UNS001 warning
        // Root namespace comes from .editorconfig (empty .namespace triggers fallback)
    }
}
