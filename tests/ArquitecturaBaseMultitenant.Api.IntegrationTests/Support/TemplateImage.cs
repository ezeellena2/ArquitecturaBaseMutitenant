using System.Diagnostics;
using System.Security.Cryptography;
using System.Text;

namespace ArquitecturaBaseMultitenant.Api.IntegrationTests.Support;

/// <summary>
/// La plantilla ya migrada de <see cref="SharedPostgres"/>, guardada como imagen local de Docker. Migrarla lleva más de un
/// minuto y cada corrida en la PC lo pagaba, aunque probara una sola clase. El nombre de la imagen sale del contenido de todo
/// lo que arma la plantilla (<see cref="Sources"/>): una migración, una semilla o un permiso distinto la vuelve a armar.
/// Es solo para la PC: el CI migra siempre desde cero, y lo que falle acá deja la corrida como antes, sin imagen.
/// </summary>
internal static class TemplateImage
{
    // Fuera del volumen que declara la imagen de PostgreSQL: lo que está en un volumen no entra en la imagen.
    private const string Backup = "/plantilla";

    /// <summary>
    /// Antes de arrancar pasa la copia al volumen. PostgreSQL no puede trabajar sobre los archivos de la imagen: Docker los
    /// duplica recién al escribirlos y, con muchas conexiones a la vez, abrirlos falla con «Interrupted system call».
    /// </summary>
    internal static readonly string[] Entrypoint =
    [
        "sh", "-c", $"mkdir -p \"$(dirname \"$PGDATA\")\" && cp -a {Backup} \"$PGDATA\" && exec docker-entrypoint.sh \"$@\"", "sh",
    ];

    private const string Repository = "abmt-plantilla-de-pruebas";
    private const int Kept = 3;

    // Lo que decide qué queda en la base antes de copiarla. Los *.Designer.cs no: solo describen el modelo de cada migración.
    private static readonly string[] Sources =
    [
        "Directory.Packages.props",
        "src/ArquitecturaBaseMultitenant.Domain/Authorization",
        "src/ArquitecturaBaseMultitenant.Domain/Common",
        "src/ArquitecturaBaseMultitenant.Infrastructure/Persistence/DatabaseBootstrapExtensions.cs",
        "src/ArquitecturaBaseMultitenant.Infrastructure/Persistence/Extensions",
        "src/ArquitecturaBaseMultitenant.Infrastructure/Persistence/Migrations",
        "src/ArquitecturaBaseMultitenant.Infrastructure/Persistence/Rls",
        "src/ArquitecturaBaseMultitenant.Infrastructure/Persistence/Schemas.cs",
        "src/ArquitecturaBaseMultitenant.Infrastructure/Persistence/Seed",
        "src/ArquitecturaBaseMultitenant.Infrastructure/Scheduling",
        "tests/ArquitecturaBaseMultitenant.Api.IntegrationTests/Support/SharedPostgres.cs",
        "tests/ArquitecturaBaseMultitenant.Api.IntegrationTests/Support/TemplateImage.cs",
        "tests/ArquitecturaBaseMultitenant.Api.IntegrationTests/TestFeatures/Isolation/IsolationSchema.cs",
    ];

    /// <summary>El nombre que le toca a la plantilla de este código, o <c>null</c> si no se guarda.</summary>
    internal static string? Name()
    {
        if (Environment.GetEnvironmentVariable("CI") is { Length: > 0 }
            || Environment.GetEnvironmentVariable("ABMT_PRUEBAS_SIN_PLANTILLA") is { Length: > 0 }
            || RepositoryRoot() is not { } root)
        {
            return null;
        }

        return $"{Repository}:{KeyOf(root, Sources)}";
    }

    /// <summary>La huella del contenido: no depende de la carpeta ni de los finales de línea del checkout.</summary>
    internal static string KeyOf(string root, IEnumerable<string> sources)
    {
        using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        foreach (var source in sources)
        {
            var path = Path.Combine(root, source);
            var files = Directory.Exists(path)
                ? Directory.EnumerateFiles(path, "*", SearchOption.AllDirectories)
                    .Where(file => !file.EndsWith(".md", StringComparison.Ordinal) && !file.EndsWith(".Designer.cs", StringComparison.Ordinal))
                : [path];
            foreach (var file in files.Select(file => (Name: Path.GetRelativePath(root, file).Replace('\\', '/'), Path: file))
                .OrderBy(file => file.Name, StringComparer.Ordinal))
            {
                hash.AppendData(Encoding.UTF8.GetBytes($"{file.Name}\n{File.ReadAllText(file.Path).ReplaceLineEndings("\n")}\0"));
            }
        }

        return Convert.ToHexStringLower(hash.GetHashAndReset())[..16];
    }

    internal static async Task<bool> ExistsAsync(string image, CancellationToken ct) =>
        await DockerAsync(ct, "image", "inspect", "--format", "{{.Id}}", image) is not null;

    /// <summary>
    /// Copia el servidor en una imagen y borra las viejas. Ryuk limpia por etiqueta todo lo de Testcontainers, también las
    /// imágenes: por eso se las saca.
    /// </summary>
    internal static async Task SaveAsync(string containerId, string image, CancellationToken ct)
    {
        if (await DockerAsync(ct, "exec", "--user", "root", containerId, "install", "-d", "-o", "postgres", "-m", "700", Backup) is null
            || await DockerAsync(ct, "exec", "--user", "postgres", containerId, "pg_basebackup", "-D", Backup, "-X", "stream", "-c", "fast") is null)
        {
            return;
        }

        await DockerAsync(ct, "commit",
            "--change", "LABEL org.testcontainers=false org.testcontainers.session-id=ninguna org.testcontainers.resource-reaper-session=ninguna", containerId, image);
        var saved = await DockerAsync(ct, "images", Repository, "--format", "{{.Repository}}:{{.Tag}}");
        // Docker las lista de la más nueva a la más vieja. Una que esté en uso no se borra.
        foreach (var old in (saved ?? "").Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).Skip(Kept))
            await DockerAsync(ct, "rmi", old);
    }

    /// <summary>La salida del comando, o <c>null</c> si falló o no hay cliente de Docker.</summary>
    private static async Task<string?> DockerAsync(CancellationToken ct, params string[] arguments)
    {
        try
        {
            using var process = Process.Start(new ProcessStartInfo("docker", arguments)
            {
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                UseShellExecute = false,
                CreateNoWindow = true,
            });
            if (process is null) return null;
            var errors = process.StandardError.ReadToEndAsync(ct);
            var output = await process.StandardOutput.ReadToEndAsync(ct);
            await errors;
            await process.WaitForExitAsync(ct);
            return process.ExitCode == 0 ? output : null;
        }
        catch (System.ComponentModel.Win32Exception)
        {
            return null;
        }
    }

    private static string? RepositoryRoot()
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (directory is not null && !File.Exists(Path.Combine(directory.FullName, "ArquitecturaBaseMultitenant.slnx")))
            directory = directory.Parent;
        return directory?.FullName;
    }
}
