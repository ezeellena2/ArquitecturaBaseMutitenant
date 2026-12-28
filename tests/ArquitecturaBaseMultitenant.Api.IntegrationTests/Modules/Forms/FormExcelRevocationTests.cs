using System.Net;
using System.Net.Http.Json;
using System.Runtime.CompilerServices;
using System.Text.Json;
using ArquitecturaBaseMultitenant.Api.IntegrationTests.Support;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Interfaces.Integrations;
using ArquitecturaBaseMultitenant.Domain.Authorization;
using ArquitecturaBaseMultitenant.Domain.Tenancy;
using ClosedXML.Excel;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;

namespace ArquitecturaBaseMultitenant.Api.IntegrationTests.Modules.Forms;

[Collection(ApiTestGroup.Name)]
public sealed class FormExcelRevocationTests(ApiFactory factory, ITestOutputHelper output)
{
    private const string Marker = "Fila privada H21";
    private const string Excel = "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet";
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Theory]
    [InlineData(Permissions.Forms.RecordsExport)]
    [InlineData(Permissions.Forms.CatalogsRead)]
    public async Task Revocation_while_writing_prevents_delivery_of_the_workbook(string permission)
    {
        var (admin, tenantId, ownerId) = await FormsTestData.BusinessAsync(factory, "Excel H21");
        using var owner = admin;
        var records = permission == Permissions.Forms.RecordsExport;
        var route = records
            ? $"{FormsTestData.Forms}/{(await FormsTestData.SeedPublishedFormAsync(factory, tenantId, ownerId, "Visita", "VIS",
                1, new DateTime(2026, 12, 1, 12, 0, 0, DateTimeKind.Utc), Marker)).FormId}/records/export"
            : $"{FormsTestData.Catalogs}/{(await FormsTestData.CreateManualAsync(factory, tenantId, "Opciones", ("A", Marker))).Id}/export";

        // Dos hosts con la misma base y Redis. Solo se intercepta la enumeración de filas en el host del miembro.
        var writer = new PausedWriter(factory.Services.GetRequiredService<IFormRecordSpreadsheet>(),
            factory.Services.GetRequiredService<IFormCatalogSpreadsheet>());
        await using var replica = factory.WithWebHostBuilder(builder => builder.ConfigureTestServices(services =>
        {
            services.AddSingleton<IFormRecordSpreadsheet>(writer);
            services.AddSingleton<IFormCatalogSpreadsheet>(writer);
        }));
        using var member = await FormsTestData.MemberAsync(factory, replica, tenantId, Permissions.Forms.RecordsRead, permission);
        Task<HttpResponseMessage> ExportAsync() => records
            ? member.PostAsJsonAsync(route, new { }, Ct)
            : member.GetAsync(route, Ct);

        using var control = await ExportAsync();
        Assert.Equal(HttpStatusCode.OK, control.StatusCode);
        Assert.Equal(Excel, control.Content.Headers.ContentType?.MediaType);
        var original = await control.Content.ReadAsByteArrayAsync(Ct);
        Assert.True(ContainsMarker(original));
        output.WriteLine($"Control {permission}: HTTP 200, {original.Length} bytes, fila verificada.");

        var roles = await owner.GetFromJsonAsync<JsonElement>("/api/roles/paged?scope=Organization", Ct);
        var role = Assert.Single(roles.GetProperty("items").EnumerateArray(), item => !item.GetProperty("isSystemRole").GetBoolean());
        var path = $"/api/roles/{role.GetProperty("id").GetGuid():D}";
        var detail = await owner.GetFromJsonAsync<JsonElement>(path, Ct);

        writer.Pause = true;
        var pending = ExportAsync();
        try
        {
            await Task.WhenAny(pending, writer.FirstRow.Task).WaitAsync(TimeSpan.FromSeconds(30), Ct);
            Assert.True(writer.FirstRow.Task.IsCompletedSuccessfully, "El pedido no llegó al escritor.");
            using var update = await owner.PutAsJsonAsync(path, new
            {
                name = detail.GetProperty("name").GetString(),
                scope = "Organization",
                permissions = new[] { Permissions.Forms.RecordsRead },
                version = detail.GetProperty("version").GetUInt32(),
            }, Ct);
            Assert.Equal(HttpStatusCode.OK, update.StatusCode);
            var me = await member.GetFromJsonAsync<JsonElement>("/api/me", Ct);
            var current = me.GetProperty("effectivePermissions").GetProperty("organization").EnumerateArray()
                .Select(item => item.GetString()).ToArray();
            Assert.Contains(Permissions.Forms.RecordsRead, current);
            Assert.DoesNotContain(permission, current);
            using var denied = await ExportAsync();
            Assert.Equal(HttpStatusCode.Forbidden, denied.StatusCode);
            Assert.False(pending.IsCompleted);
            output.WriteLine("Rol actualizado: HTTP 200. Permiso retirado en /api/me. Nueva exportación: HTTP 403.");
        }
        finally
        {
            writer.Resume.TrySetResult();
        }

        using var response = await pending;
        var body = await response.Content.ReadAsByteArrayAsync(Ct);
        var file = response.Content.Headers.ContentType?.MediaType == Excel || body.AsSpan().StartsWith("PK"u8);
        var marker = file && ContainsMarker(body);
        var evidence = $"{permission}: control 200 ({original.Length} bytes), retiro 200, nuevo pedido 403, " +
            $"pedido en curso {(int)response.StatusCode}, cuerpo {body.Length} bytes, Excel {file}, fila privada {marker}.";
        output.WriteLine(evidence);
        // Un ProblemDetails puede tener cuerpo. Nunca se puede entregar el archivo.
        Assert.True(!file && response.StatusCode == HttpStatusCode.Forbidden, evidence);
        Assert.Null(response.Content.Headers.ContentDisposition);
        using var problem = JsonDocument.Parse(body);
        Assert.Equal(AccessErrors.WrongCode, problem.RootElement.GetProperty("code").GetString());
        Assert.False(string.IsNullOrWhiteSpace(problem.RootElement.GetProperty("traceId").GetString()));
        if (records) Assert.True(writer.LastRecordStreamDisposed, "El stream temporal de respuestas debe cerrarse si se revoca el permiso.");
    }

    private static bool ContainsMarker(byte[] bytes)
    {
        using var stream = new MemoryStream(bytes);
        using var book = new XLWorkbook(stream);
        return book.Worksheets.SelectMany(sheet => sheet.CellsUsed()).Any(cell => cell.GetString() == Marker);
    }

    private sealed class PausedWriter(IFormRecordSpreadsheet records, IFormCatalogSpreadsheet catalogs)
        : IFormRecordSpreadsheet, IFormCatalogSpreadsheet
    {
        public bool Pause { get; set; }
        public bool LastRecordStreamDisposed { get; private set; }
        public TaskCompletionSource FirstRow { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
        public TaskCompletionSource Resume { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

        public async Task<Stream> WriteAsync(FormRecordSheetLayout layout, IAsyncEnumerable<IReadOnlyList<FormRecordCell>> rows,
            CancellationToken ct)
        {
            var stream = await records.WriteAsync(layout, HoldAsync(rows, ct), ct);
            LastRecordStreamDisposed = false;
            return new TrackedStream(stream, () => LastRecordStreamDisposed = true);
        }

        public Task<byte[]> WriteAsync(FormCatalogSheetLayout layout, IAsyncEnumerable<IReadOnlyList<FormCatalogCell>> rows,
            CancellationToken ct) => catalogs.WriteAsync(layout, HoldAsync(rows, ct), ct);

        public Task<FormCatalogSheetRead> ReadAsync(string? fileName, Stream content, FormCatalogFileLimits limits,
            CancellationToken ct) => catalogs.ReadAsync(fileName, content, limits, ct);

        private async IAsyncEnumerable<T> HoldAsync<T>(IAsyncEnumerable<T> rows, [EnumeratorCancellation] CancellationToken ct)
        {
            await foreach (var row in rows.WithCancellation(ct))
            {
                yield return row;
                // El escritor ya cargó la fila en la hoja y todavía no cerró el paquete.
                if (Pause && FirstRow.TrySetResult()) await Resume.Task.WaitAsync(ct);
            }
        }

        private sealed class TrackedStream(Stream inner, Action onDisposed) : Stream
        {
            public override bool CanRead => inner.CanRead;
            public override bool CanSeek => inner.CanSeek;
            public override bool CanWrite => inner.CanWrite;
            public override long Length => inner.Length;
            public override long Position { get => inner.Position; set => inner.Position = value; }
            public override void Flush() => inner.Flush();
            public override int Read(byte[] buffer, int offset, int count) => inner.Read(buffer, offset, count);
            public override ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default) =>
                inner.ReadAsync(buffer, cancellationToken);
            public override long Seek(long offset, SeekOrigin origin) => inner.Seek(offset, origin);
            public override void SetLength(long value) => inner.SetLength(value);
            public override void Write(byte[] buffer, int offset, int count) => inner.Write(buffer, offset, count);

            protected override void Dispose(bool disposing)
            {
                if (disposing)
                {
                    inner.Dispose();
                    onDisposed();
                }
                base.Dispose(disposing);
            }

            public override async ValueTask DisposeAsync()
            {
                await inner.DisposeAsync();
                onDisposed();
                await base.DisposeAsync();
            }
        }
    }
}
