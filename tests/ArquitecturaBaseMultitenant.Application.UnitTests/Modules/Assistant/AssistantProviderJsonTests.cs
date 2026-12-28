using System.Text.Json.Nodes;
using ArquitecturaBaseMultitenant.Application.Modules.Assistant.Models;
using ArquitecturaBaseMultitenant.Domain.ValueObjects;

namespace ArquitecturaBaseMultitenant.Application.UnitTests.Modules.Assistant;

/// <summary>Lo que lee el modelo, con cada byte contado: los acentos tal cual y las filas sin sus campos vacíos.</summary>
public sealed class AssistantProviderJsonTests
{
    [Fact]
    public void Accents_and_symbols_are_written_as_they_are()
    {
        Assert.Equal("""{"text":"Invitó a «Lucía» · ve•••@ejemplo.com <&'> \"hoy\""}""",
            AssistantProviderJson.Serialize(new { Text = "Invitó a «Lucía» · ve•••@ejemplo.com <&'> \"hoy\"" }));
    }

    /// <summary>«Sin dato» contesta en el registro que se pidió; repetido en cada fila, solo ocupa. Un cero, un «no» y un texto vacío son datos.</summary>
    [Fact]
    public void Rows_leave_their_empty_fields_out_and_the_record_itself_keeps_them()
    {
        var json = AssistantProviderJson.Serialize(new
        {
            Name = "Remito",
            DeactivatedAtUtc = (DateTime?)null,
            Folder = new { Parent = (string?)null },
            Questions = new object[]
            {
                new { Label = "Nombre", Help = (string?)null, Required = false, Order = 0, Note = "" },
                new { Label = "Total", Rule = new { Min = (int?)null, Max = 5 }, Options = new[] { new { Text = "Sí", Code = (string?)null } } },
            },
        });

        Assert.Equal("""
            {"name":"Remito","deactivatedAtUtc":null,"folder":{"parent":null},"questions":[{"label":"Nombre","required":false,"order":0,"note":""},{"label":"Total","rule":{"max":5},"options":[{"text":"Sí"}]}]}
            """, json);
    }

    /// <summary>En la tabla de un reporte cada valor se lee por su lugar: un vacío no se puede sacar.</summary>
    [Fact]
    public void A_table_keeps_its_empty_cells_in_place()
    {
        Assert.Equal("""{"rows":[["Vendedores",null,3],[null,2]]}""",
            AssistantProviderJson.Serialize(new { Rows = new object?[][] { ["Vendedores", null, 3], [null, 2] } }));
    }

    [Fact]
    public void Money_and_states_keep_the_shape_of_the_turn_and_a_node_can_go_inside_other_data()
    {
        var usd = CurrencyCode.Create("USD").Value;
        Assert.Equal("""{"state":"applied","cost":{"amount":1.5,"currency":"USD"}}""",
            AssistantProviderJson.Serialize(new { State = AssistantProposalState.Applied, Cost = new Money(1.5m, usd) }));

        var node = AssistantProviderJson.ToNode(new { Items = new[] { new { Name = "Ana", Email = (string?)null } } });
        Assert.Equal("""{"items":[{"name":"Ana"}]}""", Assert.IsType<JsonObject>(node).ToJsonString());
    }
}
