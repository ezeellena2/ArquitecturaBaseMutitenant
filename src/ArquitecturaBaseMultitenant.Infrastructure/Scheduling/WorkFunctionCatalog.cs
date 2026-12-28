using System.Globalization;
using System.Resources;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Messaging;
using ArquitecturaBaseMultitenant.Application.Models.Messaging;
using ArquitecturaBaseMultitenant.Application.Resources;
using ArquitecturaBaseMultitenant.Infrastructure.Queues;

namespace ArquitecturaBaseMultitenant.Infrastructure.Scheduling;

/// <summary>
/// Vincula las funciones instaladas con cada trabajo y mensaje. Solo lo que dejó otra versión
/// o un módulo retirado se muestra en Otros. Las declaraciones incompletas impiden arrancar.
/// </summary>
public sealed class WorkFunctionCatalog
{
    private static readonly WorkFunction Other = new("other", false, WorkTexts.ResourceManager);
    private static readonly string[] FunctionFields = ["Name", "Includes", "Meanwhile", "NextStep", "UnitOne", "Unit", "Measurement"];
    private static readonly string[] JobFields = ["Name", "Purpose", "Meanwhile", "NotEditableReason", "UnitOne", "Unit", "Result", "Zero"];

    private readonly Dictionary<string, WorkFunction> _functions = new(StringComparer.Ordinal);
    private readonly Dictionary<string, WorkFunction> _byJob = new(StringComparer.Ordinal);
    private readonly Dictionary<string, WorkFunction> _byMessage = new(StringComparer.Ordinal);

    public WorkFunctionCatalog(
        IEnumerable<IWorkFunctionContributor> contributors,
        QueuedMessageCatalog messages,
        IEnumerable<ScheduledJobDescriptor> jobs)
    {
        ArgumentNullException.ThrowIfNull(contributors);
        ArgumentNullException.ThrowIfNull(messages);
        ArgumentNullException.ThrowIfNull(jobs);

        ValidateTexts(Other);
        foreach (var function in contributors.SelectMany(contributor => contributor.Functions))
        {
            if (string.IsNullOrWhiteSpace(function.Key) || function.Key == Other.Key
                || !_functions.TryAdd(function.Key, function))
            {
                throw new InvalidOperationException($"Invalid or duplicate work function '{function.Key}'.");
            }

            ValidateTexts(function);
        }

        foreach (var message in messages.All)
        {
            if (!Enum.IsDefined(message.ResolvedBy))
            {
                throw new InvalidOperationException($"Unknown resolution for '{message.Identity}'.");
            }

            _byMessage.Add(message.Identity, RequireFunction(message.Identity, message.Function));
        }

        foreach (var job in jobs)
        {
            _byJob.Add(job.Id, RequireFunction(job.Id, job.Function));
            ValidateTexts(job.Texts, $"Job.{job.Id}", JobFields);
        }
    }

    public IReadOnlyCollection<WorkFunction> All => _functions.Values;

    public WorkFunction ForMessage(string identity) => _byMessage.GetValueOrDefault(identity, Other);

    public WorkFunction ForJob(string id) => _byJob.GetValueOrDefault(id, Other);

    private WorkFunction RequireFunction(string id, string key) =>
        !string.IsNullOrWhiteSpace(key) && _functions.TryGetValue(key, out var function)
            ? function
            : throw new InvalidOperationException($"Unknown work function '{key}' for '{id}'.");

    private static void ValidateTexts(WorkFunction function) =>
        ValidateTexts(function.Texts, $"WorkFunction.{function.Key}", FunctionFields);

    private static void ValidateTexts(ResourceManager texts, string prefix, string[] fields)
    {
        ArgumentNullException.ThrowIfNull(texts);
        // No aceptar el texto neutro como traducción si falta la clave en inglés.
        foreach (var culture in new[] { CultureInfo.InvariantCulture, CultureInfo.GetCultureInfo("en") })
        {
            var resources = texts.GetResourceSet(culture, createIfNotExists: true, tryParents: false);
            foreach (var field in fields)
            {
                var key = $"{prefix}.{field}";
                if (string.IsNullOrWhiteSpace(resources?.GetString(key)))
                {
                    throw new InvalidOperationException($"Missing '{key}' in '{texts.BaseName}' ({culture.Name}).");
                }
            }
        }
    }
}
