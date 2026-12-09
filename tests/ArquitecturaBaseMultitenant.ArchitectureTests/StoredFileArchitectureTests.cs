using System.Reflection;
using ArquitecturaBaseMultitenant.Domain.Common;
using ArquitecturaBaseMultitenant.Domain.Files;

namespace ArquitecturaBaseMultitenant.ArchitectureTests;

public sealed class StoredFileArchitectureTests
{
    private static readonly HashSet<string> ExistingAssistantAttachments = new(StringComparer.Ordinal)
    {
        "ArquitecturaBaseMultitenant.Domain.Assistant.AssistantAttachmentBase",
        "ArquitecturaBaseMultitenant.Domain.Assistant.AssistantFileCleanup",
        "ArquitecturaBaseMultitenant.Domain.Assistant.PlatformAssistantFileCleanup",
    };

    [Fact]
    public void Only_the_core_and_existing_assistant_attachment_registers_own_storage_keys()
    {
        var violations = typeof(Entity).Assembly.GetTypes()
            .Where(type => typeof(Entity).IsAssignableFrom(type))
            .Where(type => type.Namespace != typeof(StoredFileBase).Namespace && !ExistingAssistantAttachments.Contains(type.FullName!))
            .Where(type => type.GetProperties(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly)
                .Any(property => property.Name is "StorageKey" or "ThumbnailKey"));
        Assert.Empty(violations);
    }

    [Fact]
    public void Application_has_no_dependency_on_image_or_compound_file_parsers()
    {
        var application = Assembly.Load("ArquitecturaBaseMultitenant.Application");
        Assert.DoesNotContain(application.GetReferencedAssemblies(), assembly => assembly.Name is "SkiaSharp" or "OpenMcdf");
    }
}
