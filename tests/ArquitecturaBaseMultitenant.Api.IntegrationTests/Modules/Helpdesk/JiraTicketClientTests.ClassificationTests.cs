using System.Net;
using System.Text;
using System.Text.Json.Nodes;
using ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Models;
using ArquitecturaBaseMultitenant.Infrastructure.Modules.Helpdesk;
using Microsoft.Extensions.Options;
using Microsoft.Extensions.Time.Testing;

namespace ArquitecturaBaseMultitenant.Api.IntegrationTests.Modules.Helpdesk;

/// <summary>El rechazo exclusivo de opciones permite quitar ambas en el mismo despacho de Soporte.</summary>
public sealed partial class JiraTicketClientTests
{
    private static HelpdeskTicketDraft Classified => Draft with { Classification = new("21", "43") };

    [Theory]
    [InlineData("""{"errors":{"priority":"Inválida"}}""")]
    [InlineData("""{"errorMessages":[],"errors":{"components":"No disponible"}}""")]
    [InlineData("""{"errors":{"components":"Inactivo","priority":"Inactiva"},"errorMessages":[]}""")]
    public async Task Only_rejected_classification_fields_are_removed_in_the_same_creation(string rejection)
    {
        var posts = new List<JsonObject>();
        using var scene = new Scene((call, request) =>
        {
            Assert.Equal(HttpMethod.Post, request.Method);
            Assert.Equal("/rest/api/3/issue", request.Path);
            posts.Add(JsonNode.Parse(request.Body)!.AsObject());
            return call == 1
                ? ErrorResponse(rejection)
                : Json(new { id = "123", key = "SOP-4", self = Self }, HttpStatusCode.Created);
        });
        using var http = new HttpClient(scene, disposeHandler: false);
        var client = new JiraTicketClient(http, Options.Create(scene.Configuration), new FakeTimeProvider(), Service);

        var result = await client.CreateAsync(Classified, Ct);

        Assert.Equal(HelpdeskTicketOutcome.Linked, result.Outcome);
        Assert.Equal("123", result.JiraId);
        Assert.Equal("SOP-4", result.JiraKey);
        Assert.Equal(2, posts.Count);
        var fields = posts[0]["fields"]!.AsObject();
        Assert.False(fields.ContainsKey("reporter"));
        Assert.Equal("21", fields["priority"]!["id"]!.GetValue<string>());
        Assert.Equal("43", fields["components"]![0]!["id"]!.GetValue<string>());
        fields.Remove("priority");
        fields.Remove("components");
        Assert.True(JsonNode.DeepEquals(posts[0], posts[1]));
    }

    [Theory]
    [InlineData("")]
    [InlineData("null")]
    [InlineData("{")]
    [InlineData("""{"errors":{}}""")]
    [InlineData("""{"errorMessages":["priority"]}""")]
    [InlineData("""{"errors":{"Priority":"Inválida"}}""")]
    [InlineData("""{"errors":{"priority":""}}""")]
    [InlineData("""{"errors":{"components":null}}""")]
    [InlineData("""{"errors":{"priority":["Error"]}}""")]
    [InlineData("""{"errors":{"components":"Error","reporter":"Obligatorio"}}""")]
    [InlineData("""{"errors":{"priority":"Error"},"errorMessages":["Otro error"]}""")]
    [InlineData("""{"errors":{"priority":"Error"},"errorMessages":null}""")]
    [InlineData("""{"errors":{"priority":"Error"},"detail":"Otro error"}""")]
    [InlineData("""{"errors":{"reporter":"Obligatorio"},"errors":{"priority":"Error"}}""")]
    [InlineData("""{"errors":{"priority":"Error","priority":"Otro error"}}""")]
    [InlineData("""{"errorMessages":[],"errors":{"customfield_10050":"Equipo es obligatorio"}}""")]
    public async Task An_incomplete_ambiguous_or_mixed_rejection_never_repeats_the_post(string body)
    {
        using var scene = new Scene(_ => ErrorResponse(body));

        var result = await scene.Client.CreateAsync(Classified, Ct);

        Assert.Equal(HelpdeskTicketOutcome.Rejected, result.Outcome);
        Assert.Equal(1, scene.Calls);
    }

    [Theory]
    [InlineData(400, false, HelpdeskTicketOutcome.Rejected)]
    [InlineData(422, true, HelpdeskTicketOutcome.Rejected)]
    [InlineData(429, true, HelpdeskTicketOutcome.Unavailable)]
    [InlineData(503, true, HelpdeskTicketOutcome.Uncertain)]
    [InlineData(201, true, HelpdeskTicketOutcome.Uncertain)]
    public async Task Only_a_400_for_options_actually_sent_can_trigger_a_second_post(
        int status, bool classified, HelpdeskTicketOutcome expected)
    {
        using var scene = new Scene(_ => ErrorResponse("""{"errors":{"priority":"Error"}}""", (HttpStatusCode)status));

        var result = await scene.Client.CreateAsync(classified ? Classified : Draft, Ct);

        Assert.Equal(expected, result.Outcome);
        Assert.Equal(1, scene.Calls);
    }

    [Theory]
    [InlineData(true, HelpdeskTicketOutcome.Uncertain)]
    [InlineData(false, HelpdeskTicketOutcome.Rejected)]
    public async Task A_lost_or_rejected_second_reply_never_triggers_a_third_post(
        bool lost, HelpdeskTicketOutcome expected)
    {
        using var scene = new Scene(call => call == 2 && lost
            ? throw new HttpRequestException("privado")
            : ErrorResponse("""{"errors":{"components":"privado"}}"""));

        var result = await scene.Client.CreateAsync(Classified, Ct);

        Assert.Equal(2, scene.Calls);
        Assert.Equal(expected, result.Outcome);
        Assert.DoesNotContain("privado", result.ToString());
    }

    private static HttpResponseMessage ErrorResponse(string body, HttpStatusCode status = HttpStatusCode.BadRequest) =>
        new(status) { Content = new StringContent(body, Encoding.UTF8, "application/json") };
}
