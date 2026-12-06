using System.Text.Json;
using ArquitecturaBaseMultitenant.Application.Models.Capabilities;
using ArquitecturaBaseMultitenant.Application.Modules.Assistant.Models;
using ArquitecturaBaseMultitenant.Application.Services.Capabilities;
using ArquitecturaBaseMultitenant.Domain.Results;
using ArquitecturaBaseMultitenant.Domain.Users;

namespace ArquitecturaBaseMultitenant.Application.Modules.Assistant.Tools;

/// <summary>Una herramienta de lectura que todavía no es una <c>ReadCapability</c>: corre por <see cref="CapabilityInvoker"/> igual.</summary>
internal abstract class AssistantTool(CapabilityInvoker invoker) : IAssistantTool
{
    public abstract string Key { get; }
    public abstract Access? Access { get; }
    public abstract IReadOnlyList<string> Permissions { get; }
    public string DescriptionKey => "Tool." + Key;
    protected abstract IReadOnlyList<CapabilityParameter> Parameters { get; }
    public JsonElement Schema => CapabilitySchema.Of(Parameters);
    private ReadCapability Capability => new(Key, 1, Access, Permissions, null, Parameters);

    public Task<bool> IsAvailableAsync(CancellationToken cancellationToken) => invoker.IsAvailableAsync(Capability, cancellationToken);

    public async Task<Result<AssistantToolData>> ExecuteAsync(JsonElement arguments, CancellationToken cancellationToken) =>
        AssistantCapabilityTool.Translate(await invoker.InvokeAsync<AssistantToolData>(Capability, arguments, ExecuteCoreAsync, cancellationToken));

    protected abstract Task<Result<AssistantToolData>> ExecuteCoreAsync(CapabilityArguments arguments, CancellationToken ct);
    protected static CapabilityParameter Page => new("page", "integer", true);
    protected static CapabilityParameter PageSize => new("pageSize", "integer", true);
}
