namespace Wrong
{
    public partial class WrongNamespace
    {
        // Expected: UNS001 warning — namespace should be MyGame.Tests_EditorConfig
        // Root namespace comes from .editorconfig (empty .namespace triggers fallback)
    }
}
