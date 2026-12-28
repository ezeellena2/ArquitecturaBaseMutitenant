using System.Collections.ObjectModel;
using System.Text;
using System.Text.Json;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Capabilities;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.StructuredData;
using ArquitecturaBaseMultitenant.Application.Models.StructuredData;
using ArquitecturaBaseMultitenant.Application.Modules.Assistant.Models;
using ArquitecturaBaseMultitenant.Application.Modules.Assistant.Services;
using ArquitecturaBaseMultitenant.Domain.Assistant;
using ArquitecturaBaseMultitenant.Domain.Authorization;
using ArquitecturaBaseMultitenant.Domain.Results;
using ArquitecturaBaseMultitenant.Domain.Users;

namespace ArquitecturaBaseMultitenant.Application.Modules.Assistant.Tools.Business;

/// <summary>Las herramientas preparadas para el turno de autoría sellado por el motor. Las validaciones corren en READ ONLY.</summary>
internal sealed class AssistantAuthoringTools(ICapabilityReadOnlyScope readOnly, AssistantAccessPolicy access)
{
    internal const string ReadForms = "read_forms";
    internal const string ReadCatalogs = "read_catalogs";
    internal const string ProposeForm = "propose_form";
    internal const string ProposeCatalog = "propose_catalog";
    internal const string Decline = "decline_authoring";
    private const string SealPrefix = "authoring:";
    private const int MaxArgumentsBytes = 64 * 1024;

    private static readonly (string Key, string Permission)[] HomeKeys =
    [
        (ReadForms, Permissions.Forms.Read),
        (ReadCatalogs, Permissions.Forms.CatalogsRead),
        (ProposeForm, Permissions.Forms.Manage),
        (ProposeCatalog, Permissions.Forms.CatalogsManage),
    ];

    internal static bool Handles(string key) => key is ReadForms or ReadCatalogs or ProposeForm or ProposeCatalog or Decline;

    internal static IReadOnlyList<string> WithoutAuthoring(IEnumerable<string> keys) =>
        [.. keys.Where(key => !key.StartsWith(SealPrefix, StringComparison.Ordinal))];

    internal static IReadOnlySet<string> ReadSealed(IEnumerable<string> keys) =>
        new HashSet<string>(keys.Where(key => key.StartsWith(SealPrefix, StringComparison.Ordinal))
            .Select(key => key[SealPrefix.Length..]).Where(Handles), StringComparer.Ordinal);

    internal static bool WasOffered(IAssistantTurn turn) => turn is AssistantTurn local && ReadSealed(local.ReadOfferedActions()).Count > 0;

    internal static IEnumerable<string> Seal(IEnumerable<string> keys) => keys.Select(key => SealPrefix + key);

    internal async Task<IReadOnlySet<string>> HomeOfferedAsync(CancellationToken ct)
    {
        var keys = await PermittedAsync(ct);
        if (keys.Contains(ProposeForm) || keys.Contains(ProposeCatalog)) return keys;
        return new HashSet<string>(StringComparer.Ordinal);
    }

    internal async Task<IReadOnlySet<string>> ChannelOfferedAsync(CancellationToken ct)
    {
        var keys = await PermittedAsync(ct);
        if (await access.CanExecuteAsync(Access.Business, [], null, ct, "forms")) keys.Add(Decline);
        return keys;
    }

    private async Task<HashSet<string>> PermittedAsync(CancellationToken ct)
    {
        var keys = new HashSet<string>(StringComparer.Ordinal);
        foreach (var (key, permission) in HomeKeys)
            if (await access.CanExecuteAsync(Access.Business, [permission], null, ct, "forms")) keys.Add(key);
        return keys;
    }

    internal static JsonElement Schema(string key)
    {
        using var document = JsonDocument.Parse(SchemaFor(key));
        return document.RootElement.Clone();
    }

    private static string SchemaFor(string key) => key switch
    {
        ReadForms or ReadCatalogs => """
            {"type":"object","additionalProperties":false,"properties":{"page":{"type":"integer","minimum":1},"search":{"type":"string","maxLength":100}}}
            """,
        ProposeForm => """
            {"type":"object","additionalProperties":false,"required":["name","audience","questions"],"properties":{
                "name":{"type":"string"},"prefix":{"type":"string"},
                "audience":{"enum":["employees","customers","both"]},"submitLabel":{"type":"string"},
                "questions":{"type":"array","items":{"type":"object","required":["type","label","required"],"properties":{
                    "type":{"enum":["shortText","longText","number","date","yesNo","choice","multiChoice","photo","document","calculation","rows","email"]},
                    "clientFieldId":{"type":"string","format":"uuid","description":"For a correction, use the previous question fieldId as this local alias. Omit if a new question is not referenced."},
                    "label":{"type":"string"},"required":{"type":"boolean"},"help":{"type":"string"},"catalogId":{"type":"string","format":"uuid"},
                    "options":{"type":"array","items":{"type":"object","required":["label"],"properties":{
                        "label":{"type":"string"},"clientChoiceId":{"type":"string","format":"uuid","description":"For a correction, use the previous choiceId as this local alias."}}}}
                }}},"titles":{"type":"array","items":{"type":"object","properties":{"text":{"type":"string"},"start":{"type":"integer"}}}},
                "reading":{"type":"object","description":"Recognition and field mapping for an attached example."},
                "samples":{"type":"array","items":{"type":"object","additionalProperties":false,"required":["fieldId"],"properties":{
                    "fieldId":{"type":"string","format":"uuid"},"text":{"type":"string"},"number":{"type":"number"},
                    "date":{"type":"string","format":"date"},"bool":{"type":"boolean"}}}},
                "similarTemplateId":{"type":"string","format":"uuid"}
            }}
            """,
        ProposeCatalog => """
            {"type":"object","additionalProperties":false,"anyOf":[{"required":["name","source"]},{"required":["catalogId","columns"]}],"properties":{
                "name":{"type":"string"},"description":{"type":"string"},"source":{"enum":["manual","members"]},
                "catalogId":{"type":"string","format":"uuid","description":"Existing manual catalog for a reviewed import."},
                "columns":{"type":"object","additionalProperties":{"type":"integer","minimum":1},
                  "description":"Map a fixed catalog column or a field key to its 1-based column in the supplied spreadsheet. Provide code and text. They may use the same column."},
                "hasHeaderRow":{"type":"boolean","description":"Set false if the first row is data rather than headings. Defaults to true."},
                "valueType":{"type":"string"},"fields":{"type":"array","items":{"type":"object"}},
                "filters":{"type":"object"},"presentation":{"type":"object"},
                "items":{"type":"array","items":{"type":"object","required":["localId","text","isActive"],"properties":{
                    "localId":{"type":"string"},"code":{"type":"string"},"text":{"type":"string"},"detail":{"type":"string"},
                    "value":{"type":"string"},"isActive":{"type":"boolean"}
                }}}
            }}
            """,
        Decline => """
            {"type":"object","additionalProperties":false,"required":["kind","reason"],"properties":{
                "kind":{"enum":["form","catalog"]},"reason":{"enum":["permission","existing"]},"existingId":{"type":"string","format":"uuid"}
            }}
            """,
        _ => throw new ArgumentOutOfRangeException(nameof(key)),
    };

    internal Task<Result<AssistantToolExecution>> ExecuteAsync(string key, JsonElement arguments, IReadOnlySet<string> offered,
        bool alreadyProposed, CancellationToken ct, StructuredAuthoringSpreadsheetInput? spreadsheet = null,
        StructuredAuthoringExampleOffer? example = null) => readOnly.RunAsync<IStructuredAuthoring, Result<AssistantToolExecution>>(
            (port, token) => ExecuteInScopeAsync(port, key, arguments, offered, alreadyProposed, spreadsheet, token, example), ct);

    internal static Task<Result<AssistantToolExecution>> ExecuteInScopeAsync(IStructuredAuthoring port, string key, JsonElement arguments,
        IReadOnlySet<string> offered, bool alreadyProposed, StructuredAuthoringSpreadsheetInput? spreadsheet, CancellationToken ct,
        StructuredAuthoringExampleOffer? example = null)
    {
        if (!offered.Contains(key)) return Task.FromResult<Result<AssistantToolExecution>>(AssistantErrors.QuickQueryNotAvailable);
        if (arguments.ValueKind != JsonValueKind.Object || Encoding.UTF8.GetByteCount(arguments.GetRawText()) > MaxArgumentsBytes)
            return Task.FromResult<Result<AssistantToolExecution>>(Reject(AssistantErrors.ActionInvalidCode, "arguments"));

        return key switch
        {
            ReadForms => ReadAsync(port, StructuredAuthoringKind.Form, arguments, ct),
            ReadCatalogs => ReadAsync(port, StructuredAuthoringKind.Catalog, arguments, ct),
            ProposeForm => ProposeAsync(port, StructuredAuthoringKind.Form, arguments, alreadyProposed, null, ct, example),
            ProposeCatalog => ProposeAsync(port,
                arguments.TryGetProperty("catalogId", out _) ? StructuredAuthoringKind.CatalogImport : StructuredAuthoringKind.Catalog,
                arguments, alreadyProposed, spreadsheet, ct),
            Decline => DeclineAsync(port, arguments, ct),
            _ => Task.FromResult<Result<AssistantToolExecution>>(AssistantErrors.QuickQueryNotAvailable),
        };
    }

    private static async Task<Result<AssistantToolExecution>> ReadAsync(IStructuredAuthoring port, StructuredAuthoringKind kind,
        JsonElement arguments, CancellationToken ct)
    {
        var page = 1;
        if (arguments.TryGetProperty("page", out var number)
            && (number.ValueKind != JsonValueKind.Number || !number.TryGetInt32(out page)))
            return Reject(AssistantErrors.ActionInvalidCode, "page");
        string? search = null;
        if (arguments.TryGetProperty("search", out var text))
        {
            if (text.ValueKind != JsonValueKind.String) return Reject(AssistantErrors.ActionInvalidCode, "search");
            search = text.GetString();
        }
        var read = await port.ReadAsync(new StructuredAuthoringRead(kind, page, search), ct);
        if (read.IsFailure) return Rejected(read.Error);
        var permission = kind == StructuredAuthoringKind.Form ? Permissions.Forms.Read : Permissions.Forms.CatalogsRead;
        return Data(read.Value) with { Requirement = new([permission], [], "forms", ReadOnlySet<Guid>.Empty) };
    }

    private static async Task<Result<AssistantToolExecution>> ProposeAsync(IStructuredAuthoring port, StructuredAuthoringKind kind,
        JsonElement arguments, bool alreadyProposed, StructuredAuthoringSpreadsheetInput? spreadsheet, CancellationToken ct,
        StructuredAuthoringExampleOffer? example = null)
    {
        if (alreadyProposed) return Rejected(AssistantErrors.ActionOnePerTurn);
        var result = await port.ProposeAsync(new StructuredAuthoringRequest(kind, arguments)
        {
            Spreadsheet = spreadsheet,
            Example = example,
        }, ct);
        if (result.IsFailure) return Rejected(result.Error);
        var id = Guid.CreateVersion7();
        return Data(new { outcome = "accepted", proposalId = id, correctedPrefix = result.Value.CorrectedPrefix }) with
        {
            Authoring = new AssistantAuthoringToolDraft(id, result.Value),
        };
    }

    private static async Task<Result<AssistantToolExecution>> DeclineAsync(IStructuredAuthoring port, JsonElement args,
        CancellationToken ct)
    {
        var kind = Text(args, "kind") switch
        {
            "form" => StructuredAuthoringKind.Form,
            "catalog" => StructuredAuthoringKind.Catalog,
            _ => (StructuredAuthoringKind?)null,
        };
        if (kind is null) return Reject(AssistantErrors.ActionInvalidCode, "kind");
        var reason = Text(args, "reason") switch
        {
            "permission" => StructuredAuthoringDeclineReason.Permission,
            "existing" => StructuredAuthoringDeclineReason.Existing,
            _ => (StructuredAuthoringDeclineReason?)null,
        };
        if (reason is null) return Reject(AssistantErrors.ActionInvalidCode, "reason");
        Guid? target = null;
        if (args.TryGetProperty("existingId", out var raw))
        {
            if (raw.ValueKind != JsonValueKind.String || !raw.TryGetGuid(out var id) || id == Guid.Empty)
                return Reject(AssistantErrors.ActionInvalidCode, "existingId");
            target = id;
        }
        var requested = new StructuredAuthoringDecline(kind.Value, reason.Value, target);
        var decline = await port.CheckDeclineAsync(requested, ct);
        return decline.IsSuccess ? Data(new { outcome = "accepted" }) with { VerifiedDecline = requested } : Rejected(decline.Error);
    }

    private static string? Text(JsonElement args, string key) =>
        args.TryGetProperty(key, out var value) && value.ValueKind == JsonValueKind.String ? value.GetString() : null;

    private static AssistantToolExecution Data(object result) => new(AssistantProviderJson.Serialize(result), []);

    private static AssistantToolExecution Rejected(Error error) =>
        Data(new { outcome = "rejected", code = error.Code, fields = (error as ValidationError)?.Errors });

    private static AssistantToolExecution Reject(string code, string path) =>
        Data(new { outcome = "rejected", code, fields = new Dictionary<string, string[]> { [path] = [code] } });
}
