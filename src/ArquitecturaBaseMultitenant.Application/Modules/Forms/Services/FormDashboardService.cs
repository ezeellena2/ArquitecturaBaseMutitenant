using ArquitecturaBaseMultitenant.Application.Common.Logging;
using ArquitecturaBaseMultitenant.Application.Common.Validation;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Request;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Interfaces.Services;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Models;
using ArquitecturaBaseMultitenant.Domain.Forms;
using ArquitecturaBaseMultitenant.Domain.Results;
using Microsoft.Extensions.Logging;

namespace ArquitecturaBaseMultitenant.Application.Modules.Forms.Services;

/// <summary>
/// El tablero de respuestas y los ajustes de quien lo mira (E15, B9). El tablero decide los filtros como la planilla
/// (<see cref="FormRecordQueryResolver"/>), con la zona del perfil, y lo arma <see cref="FormDashboardBuilder"/>; solo lee, sin UoW.
/// Los ajustes son de cada cuenta: se leen sin lo que ya no existe, y el <c>PUT</c> los reemplaza enteros en una UoW, con un candado
/// por cuenta y formulario. No compara con el período anterior ni guarda los filtros. Un formulario ajeno o inexistente da
/// <see cref="FormDefinitionErrors.NotFound"/>. Los logs no llevan filtros, valores ni personas.
/// </summary>
internal sealed class FormDashboardService(
    FormRecordQueryResolver resolver,
    FormDashboardBuilder builder,
    IFormRecordReader reader,
    IFormReader forms,
    IFormDashboardSettingsRepository settings,
    ICurrentUser user,
    IRequestValidator validator,
    IUnitOfWork unitOfWork,
    TimeProvider clock,
    ILogger<FormDashboardService> logger) : IFormDashboardService
{
    public Task<Result<FormDashboardResponse>> GetAsync(Guid formId, FormDashboardRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        return OperationLog.RunAsync<FormDashboardResponse>(logger, clock, "GetFormDashboard", async () =>
        {
            if (await validator.ValidateAsync(request, cancellationToken) is { } invalid) return invalid;
            if (await resolver.LoadSchemaAsync(formId, cancellationToken) is not { } schema) return FormDefinitionErrors.NotFound;
            var decided = await resolver.DecideAsync(schema, request.Filters, sort: null, zoneWanted: true, cancellationToken);
            if (decided.IsFailure) return decided.Error;
            return await builder.BuildAsync(schema, decided.Value.Query, request.Period ?? FormDashboardPeriod.Day,
                decided.Value.TimeZoneId ?? TimeZoneInfo.Utc.Id, cancellationToken);
        });
    }

    public Task<Result<FormDashboardSettingsResponse>> GetSettingsAsync(Guid formId, CancellationToken cancellationToken) =>
        OperationLog.RunAsync<FormDashboardSettingsResponse>(logger, clock, "GetFormDashboardSettings", async () =>
        {
            if (await resolver.LoadSchemaAsync(formId, cancellationToken) is not { } schema) return FormDefinitionErrors.NotFound;
            var stored = await reader.FindDashboardSettingsAsync(UserId(), formId, cancellationToken);
            return FormDashboardBuilder.Settings(schema, FormDashboardSettings.Read(stored));
        });

    public Task<Result> UpdateSettingsAsync(Guid formId, UpdateFormDashboardSettingsRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        return OperationLog.RunAsync(logger, clock, "UpdateFormDashboardSettings", async () =>
        {
            if (await validator.ValidateAsync(request, cancellationToken) is { } invalid) return invalid;
            var (hiddenCards, countBy) = (request.HiddenCards!, request.CountBy!);
            var userId = UserId();
            return await unitOfWork.ExecuteInTransactionAsync(async ct =>
            {
                await settings.LockAsync(userId, formId, ct);
                if (!await forms.ExistsAsync(formId, ct)) return Result.Failure(FormDefinitionErrors.NotFound);

                var nowUtc = clock.GetUtcNow().UtcDateTime;
                if (await settings.GetAsync(userId, formId, ct) is { } current) return current.Replace(hiddenCards, countBy, nowUtc);
                var created = FormDashboardSettings.Create(userId, formId, hiddenCards, countBy, nowUtc);
                if (created.IsFailure) return Result.Failure(created.Error);
                settings.Add(created.Value);
                return Result.Success();
            }, CommitPolicy.OnSuccess, cancellationToken);
        });
    }

    private Guid UserId() => user.UserId ?? throw new InvalidOperationException("The dashboard settings need a signed-in person.");
}
