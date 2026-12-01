using ArquitecturaBaseMultitenant.Application.Common.Pagination;
using ArquitecturaBaseMultitenant.Application.Modules.Assistant.Models;
using ArquitecturaBaseMultitenant.Application.Modules.Assistant.Resources;
using ArquitecturaBaseMultitenant.Application.Modules.Assistant.Validation;
using ArquitecturaBaseMultitenant.Domain.Common;
using ArquitecturaBaseMultitenant.Domain.ValueObjects;
using FluentValidation.Results;

namespace ArquitecturaBaseMultitenant.Application.UnitTests.Modules.Assistant;

/// <summary>
/// El alta y la edición de un modelo, el uso y la clave de la configuración valen igual en los dos pedidos de cada par:
/// los mismos campos del error, en el mismo orden y con los mismos textos.
/// </summary>
public sealed class AssistantSharedValidationTests
{
    private static readonly Money Budget = new(100m, CurrencyCode.Create("USD").Value);
    private static string Required => AssistantTexts.Get("Assistant.Validation.Required");
    private static string Selection => AssistantTexts.Get("Assistant.Validation.SelectionInvalid");
    private static string Price => AssistantTexts.Get("Assistant.Validation.PriceInvalid");
    private static string Limits => AssistantTexts.Get("Assistant.Validation.LimitsInvalid");
    private static string Page => AssistantTexts.Get("Assistant.Validation.PageInvalid");
    private static string VersionRequired => AssistantTexts.Get("Assistant.Validation.VersionRequired");

    [Fact]
    public void Creating_and_editing_a_model_report_the_same_fields_and_editing_adds_the_version()
    {
        string[] fields = [$"Name: {Required}", $"Provider: {Selection}", $"ProviderModelId: {Required}",
            $"InputPricePerMillion: {Price}", $"OutputPricePerMillion: {Price}", $"Technical: {Required}", $"IsActive: {Required}"];

        Assert.Equal(fields, Errors(new CreateAssistantModelRequestValidator().Validate(new CreateAssistantModelRequest(null, null, null, null, null, null))));
        Assert.Equal([.. fields, $"Version: {VersionRequired}"],
            Errors(new UpdateAssistantModelRequestValidator().Validate(new UpdateAssistantModelRequest(null, null, null, null, null, null, null))));
    }

    [Fact]
    public void Creating_and_editing_a_model_cut_the_same_long_texts()
    {
        var text = new string('a', TextLimits.Description + 1);
        var technical = AssistantSettingsTests.Technical();
        string[] fields = [$"Name: {Limits}", $"ProviderModelId: {Limits}"];

        Assert.Equal(fields, Errors(new CreateAssistantModelRequestValidator().Validate(
            new CreateAssistantModelRequest(text, AssistantProvider.Anthropic, text, Budget, Budget, true, technical))));
        Assert.Equal(fields, Errors(new UpdateAssistantModelRequestValidator().Validate(
            new UpdateAssistantModelRequest(text, AssistantProvider.Anthropic, text, Budget, Budget, true, 1, technical))));
    }

    [Fact]
    public void Usage_reports_the_month_and_the_page_on_both_sides_and_the_organization_adds_its_grouping()
    {
        var month = $"Month: {AssistantTexts.Get("Assistant.Validation.MonthInvalid")}";
        var page = PagedRequest.MaxPage + 1;

        Assert.Equal([month, $"Page: {Page}", $"PageSize: {Page}"],
            Errors(new PlatformAssistantUsageRequestValidator().Validate(new PlatformAssistantUsageRequest("2026-13", page, 7))));
        Assert.Equal([month, $"GroupBy: {Selection}", $"Page: {Page}", $"PageSize: {Page}"],
            Errors(new OrganizationAssistantUsageRequestValidator().Validate(new OrganizationAssistantUsageRequest("2026-13", (AssistantUsageGrouping)99, page, 7))));
        Assert.Empty(Errors(new PlatformAssistantUsageRequestValidator().Validate(new PlatformAssistantUsageRequest("2026-02", null, null))));
        Assert.Empty(Errors(new OrganizationAssistantUsageRequestValidator().Validate(new OrganizationAssistantUsageRequest("2026-02", null, null, null))));
    }

    [Fact]
    public void Both_settings_report_the_key_and_the_version_in_the_same_order()
    {
        var key = new string('k', TextLimits.LongText + 1);

        Assert.All(SettingsBoth(null, key, null), errors => Assert.Equal(
        [
            $"KeyAction: {Selection}",
            $"ApiKey: {AssistantTexts.Get("Assistant.Validation.KeyTooLong")}",
            $"Version: {VersionRequired}",
            $"ApiKey: {AssistantTexts.Get("Assistant.Validation.KeyUnexpected")}",
        ], errors));
    }

    [Theory]
    [InlineData(AssistantKeyAction.Replace, "sk-test", true)]
    [InlineData(AssistantKeyAction.Replace, "  ", false)]
    [InlineData(AssistantKeyAction.Replace, null, false)]
    [InlineData(AssistantKeyAction.Keep, null, true)]
    [InlineData(AssistantKeyAction.Clear, "sk-test", false)]
    public void Both_settings_take_a_key_only_to_replace_it(AssistantKeyAction action, string? key, bool valid)
    {
        string[] expected = valid ? [] : [$"ApiKey: {AssistantTexts.Get("Assistant.Validation.KeyUnexpected")}"];

        Assert.All(SettingsBoth(action, key, 1), errors => Assert.Equal(expected, errors));
    }

    private static string[][] SettingsBoth(AssistantKeyAction? action, string? key, uint? version)
    {
        var model = Guid.CreateVersion7();
        return
        [
            Errors(new UpdateOrganizationAssistantSettingsRequestValidator().Validate(new UpdateOrganizationAssistantSettingsRequest(
                AssistantMode.OwnKey, model, AssistantEffort.Low, 50, Budget, action, key, version))),
            Errors(new UpdatePlatformAssistantSettingsRequestValidator().Validate(new UpdatePlatformAssistantSettingsRequest(
                model, [model], AssistantEffort.Low, 50, Budget, Budget, false, 30, action, key, version))),
        ];
    }

    private static string[] Errors(ValidationResult result) =>
        [.. result.Errors.Select(error => $"{error.PropertyName}: {error.ErrorMessage}")];
}
