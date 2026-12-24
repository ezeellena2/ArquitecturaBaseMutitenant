namespace ArquitecturaBaseMultitenant.Api.IntegrationTests.Support;

/// <summary>La plantilla guardada se reusa solo si nada de lo que la arma cambió (<see cref="TemplateImage"/>).</summary>
public sealed class TemplateImageTests : IDisposable
{
    private readonly string _root = Directory.CreateTempSubdirectory("plantilla-").FullName;

    [Fact]
    public void The_key_changes_with_any_source_but_not_with_designers_guides_or_line_endings()
    {
        Write("Migrations/1_Uno.cs", "crear\ntabla");
        Write("Schemas.cs", "esquema");
        var original = Key();

        Write("Migrations/1_Uno.Designer.cs", "modelo");
        Write("Migrations/AGENTS.md", "guía");
        Write("Migrations/1_Uno.cs", "crear\r\ntabla");
        Assert.Equal(original, Key());

        Write("Migrations/2_Dos.cs", "otra");
        var added = Key();
        Assert.NotEqual(original, added);

        Write("Schemas.cs", "otro esquema");
        Assert.NotEqual(added, Key());
    }

    public void Dispose() => Directory.Delete(_root, recursive: true);

    private string Key() => TemplateImage.KeyOf(_root, ["Migrations", "Schemas.cs"]);

    private void Write(string path, string text)
    {
        var file = Path.Combine(_root, path);
        Directory.CreateDirectory(Path.GetDirectoryName(file)!);
        File.WriteAllText(file, text);
    }
}
