using System.Collections;
using System.Data;
using System.Data.Common;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Request;
using ArquitecturaBaseMultitenant.Application.Modules.Assistant.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.Assistant.Models;
using ArquitecturaBaseMultitenant.Application.Modules.Assistant.Services;
using ArquitecturaBaseMultitenant.Application.Services.Capabilities;
using ArquitecturaBaseMultitenant.Domain.Assistant;
using ArquitecturaBaseMultitenant.Domain.Tenancy;
using ArquitecturaBaseMultitenant.Domain.Users;
using ArquitecturaBaseMultitenant.Infrastructure.Modules.Assistant.Persistence.Repositories;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence;
using ArquitecturaBaseMultitenant.Infrastructure.StructuredData;
using Microsoft.EntityFrameworkCore;

namespace ArquitecturaBaseMultitenant.Api.IntegrationTests.Modules.Assistant;

/// <summary>
/// KAN-87: tomar un turno por id con <c>forUpdate: true</c> (detener, completar, cargar, recuperar o cancelar una
/// conversación) espera el lock de fila con <c>FOR UPDATE</c> en vez de saltear filas tomadas con <c>SKIP LOCKED</c>,
/// evitando 404 espurios cuando otra transacción retiene <c>AssistantTurnWorks</c>. Al cancelar una conversación con
/// varios turnos, los toma en orden ascendente de <c>Id</c> para conservar el mismo orden de locks que la baja de cuenta.
/// Sin Docker: ejecuta las consultas reales de EF Core sobre una conexión falsa en memoria que captura el SQL generado.
/// </summary>
public sealed class AssistantTurnRepositoryLockTests
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task GetWork_for_update_waits_for_row_lock_without_skip_locked()
    {
        var connection = new CapturingDbConnection();
        await using var db = CreateDb(connection);
        connection.Columns = db.Model.FindEntityType(typeof(AssistantTurnWork))!
            .GetProperties().Select(property => property.GetColumnName()).ToArray();
        await using var tx = await db.Database.BeginTransactionAsync(Ct);
        var repository = new AssistantTurnRepository(db, [], new UnusedAttachments(), new TenantStub(),
            new AssistantReportTitleBuilder(new ReportQueryPolicy([])), new DisabledStructuredAuthoring());
        var turnId = Guid.CreateVersion7();

        var work = await repository.GetWorkAsync(turnId, forUpdate: true, Ct);

        Assert.Null(work);
        var query = Assert.Single(connection.Queries);
        Assert.Contains("AssistantTurnWorks", query.Sql, StringComparison.Ordinal);
        Assert.Contains("FOR UPDATE", query.Sql, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("SKIP LOCKED", query.Sql, StringComparison.OrdinalIgnoreCase);
        Assert.Equal([turnId], query.GuidParameters);
    }

    [Fact]
    public async Task CancelConversation_locks_turn_works_in_ascending_id_order_without_skip_locked()
    {
        var connection = new CapturingDbConnection();
        await using var db = CreateDb(connection);
        connection.Columns = db.Model.FindEntityType(typeof(AssistantTurnWork))!
            .GetProperties().Select(property => property.GetColumnName()).ToArray();
        await using var tx = await db.Database.BeginTransactionAsync(Ct);
        var low = Guid.Parse("00000000-0000-0000-0000-000000000001");
        var mid = Guid.Parse("00000000-0000-0000-0000-000000000002");
        var high = Guid.Parse("00000000-0000-0000-0000-000000000003");
        var store = new UnorderedTurnStore([high, low, mid]);
        var repository = new AssistantTurnRepository(db, [store], new UnusedAttachments(), new TenantStub(),
            new AssistantReportTitleBuilder(new ReportQueryPolicy([])), new DisabledStructuredAuthoring());

        await repository.CancelConversationAsync(Guid.CreateVersion7(), Access.Business, Guid.CreateVersion7(), Ct);

        Assert.Equal(3, connection.Queries.Count);
        Assert.All(connection.Queries, query =>
        {
            Assert.Contains("FOR UPDATE", query.Sql, StringComparison.OrdinalIgnoreCase);
            Assert.DoesNotContain("SKIP LOCKED", query.Sql, StringComparison.OrdinalIgnoreCase);
        });
        Assert.Equal([low, mid, high], connection.Queries.SelectMany(query => query.GuidParameters).ToArray());
    }

    [Fact]
    public async Task LockReady_uses_for_update_skip_locked_by_turn_id()
    {
        var connection = new CapturingDbConnection();
        await using var db = CreateDb(connection);
        connection.Columns = db.Model.FindEntityType(typeof(AssistantTurnWork))!
            .GetProperties().Select(property => property.GetColumnName()).ToArray();
        await using var tx = await db.Database.BeginTransactionAsync(Ct);
        var repository = new AssistantTurnRepository(db, [], new UnusedAttachments(), new TenantStub(),
            new AssistantReportTitleBuilder(new ReportQueryPolicy([])), new DisabledStructuredAuthoring());
        var nowUtc = new DateTime(2026, 11, 29, 12, 0, 0, DateTimeKind.Utc);
        var turnId = Guid.CreateVersion7();

        var row = await repository.LockReadyAsync(turnId, nowUtc, Ct);

        Assert.Null(row);
        var query = Assert.Single(connection.Queries);
        Assert.Contains("AssistantTurnWorks", query.Sql, StringComparison.Ordinal);
        Assert.Contains("FOR UPDATE", query.Sql, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("SKIP LOCKED", query.Sql, StringComparison.OrdinalIgnoreCase);
        Assert.Equal([turnId], query.GuidParameters);
    }

    private static ApplicationDbContext CreateDb(CapturingDbConnection connection)
    {
        var options = new DbContextOptionsBuilder<ApplicationDbContext>()
            .UseNpgsql(connection)
            .Options;
        return new ApplicationDbContext(options, new TenantStub());
    }

    private sealed record CapturedQuery(string Sql, Guid[] GuidParameters, int[] IntParameters);

    private sealed class CapturingDbConnection : DbConnection
    {
        private ConnectionState _state = ConnectionState.Closed;
        public List<CapturedQuery> Queries { get; } = [];
        public string[] Columns { get; set; } = [];
        [System.Diagnostics.CodeAnalysis.AllowNull]
        public override string ConnectionString { get; set; } = string.Empty;
        public override string Database => "unused";
        public override string DataSource => "unused";
        public override string ServerVersion => "18.0";
        public override ConnectionState State => _state;
        public override void ChangeDatabase(string databaseName) { }
        public override void Close() => _state = ConnectionState.Closed;
        public override void Open() => _state = ConnectionState.Open;
        public override Task OpenAsync(CancellationToken cancellationToken) { _state = ConnectionState.Open; return Task.CompletedTask; }
        protected override DbTransaction BeginDbTransaction(IsolationLevel isolationLevel) => new NoOpDbTransaction(this);
        protected override DbCommand CreateDbCommand() => new CapturingDbCommand(this);
    }

    private sealed class CapturingDbCommand(CapturingDbConnection connection) : DbCommand
    {
        private readonly CapturingParameterCollection _parameters = new();
        [System.Diagnostics.CodeAnalysis.AllowNull]
        public override string CommandText { get; set; } = string.Empty;
        public override int CommandTimeout { get; set; }
        public override CommandType CommandType { get; set; } = CommandType.Text;
        public override bool DesignTimeVisible { get; set; }
        public override UpdateRowSource UpdatedRowSource { get; set; }
        protected override DbConnection? DbConnection { get; set; } = connection;
        protected override DbParameterCollection DbParameterCollection => _parameters;
        protected override DbTransaction? DbTransaction { get; set; }
        public override void Cancel() { }
        public override int ExecuteNonQuery() => 0;
        public override object? ExecuteScalar() => null;
        public override void Prepare() { }
        protected override DbParameter CreateDbParameter() => new Npgsql.NpgsqlParameter();
        protected override DbDataReader ExecuteDbDataReader(CommandBehavior behavior)
        {
            var guids = _parameters.Items.Select(parameter => parameter.Value).OfType<Guid>().ToArray();
            var ints = _parameters.Items.Select(parameter => parameter.Value).OfType<int>().ToArray();
            connection.Queries.Add(new(CommandText, guids, ints));
            return new EmptyDbDataReader(connection.Columns);
        }
        protected override Task<DbDataReader> ExecuteDbDataReaderAsync(CommandBehavior behavior, CancellationToken cancellationToken) =>
            Task.FromResult(ExecuteDbDataReader(behavior));
    }

    private sealed class CapturingParameterCollection : DbParameterCollection
    {
        public List<DbParameter> Items { get; } = [];
        public override int Count => Items.Count;
        public override object SyncRoot => Items;
        public override int Add(object value) { Items.Add((DbParameter)value); return Items.Count - 1; }
        public override void AddRange(Array values) { foreach (var value in values) Add(value!); }
        public override void Clear() => Items.Clear();
        public override bool Contains(object value) => Items.Contains((DbParameter)value);
        public override bool Contains(string value) => Items.Any(parameter => parameter.ParameterName == value);
        public override void CopyTo(Array array, int index) => ((ICollection)Items).CopyTo(array, index);
        public override IEnumerator GetEnumerator() => Items.GetEnumerator();
        public override int IndexOf(object value) => Items.IndexOf((DbParameter)value);
        public override int IndexOf(string parameterName) => Items.FindIndex(parameter => parameter.ParameterName == parameterName);
        public override void Insert(int index, object value) => Items.Insert(index, (DbParameter)value);
        public override void Remove(object value) => Items.Remove((DbParameter)value);
        public override void RemoveAt(int index) => Items.RemoveAt(index);
        public override void RemoveAt(string parameterName) { var index = IndexOf(parameterName); if (index >= 0) Items.RemoveAt(index); }
        protected override DbParameter GetParameter(int index) => Items[index];
        protected override DbParameter GetParameter(string parameterName) => Items[IndexOf(parameterName)];
        protected override void SetParameter(int index, DbParameter value) => Items[index] = value;
        protected override void SetParameter(string parameterName, DbParameter value) => Items[IndexOf(parameterName)] = value;
    }

    private sealed class NoOpDbTransaction(DbConnection connection) : DbTransaction
    {
        public override IsolationLevel IsolationLevel => IsolationLevel.ReadCommitted;
        protected override DbConnection DbConnection => connection;
        public override void Commit() { }
        public override void Rollback() { }
    }

    private sealed class EmptyDbDataReader(string[] columns) : DbDataReader
    {
        public override int FieldCount => columns.Length;
        public override bool HasRows => false;
        public override bool IsClosed => false;
        public override int RecordsAffected => 0;
        public override int Depth => 0;
        public override object this[int ordinal] => throw new NotSupportedException();
        public override object this[string name] => throw new NotSupportedException();
        public override bool Read() => false;
        public override Task<bool> ReadAsync(CancellationToken cancellationToken) => Task.FromResult(false);
        public override bool NextResult() => false;
        public override Task<bool> NextResultAsync(CancellationToken cancellationToken) => Task.FromResult(false);
        public override bool GetBoolean(int ordinal) => throw new NotSupportedException();
        public override byte GetByte(int ordinal) => throw new NotSupportedException();
        public override long GetBytes(int ordinal, long dataOffset, byte[]? buffer, int bufferOffset, int length) => throw new NotSupportedException();
        public override char GetChar(int ordinal) => throw new NotSupportedException();
        public override long GetChars(int ordinal, long dataOffset, char[]? buffer, int bufferOffset, int length) => throw new NotSupportedException();
        public override string GetDataTypeName(int ordinal) => throw new NotSupportedException();
        public override DateTime GetDateTime(int ordinal) => throw new NotSupportedException();
        public override decimal GetDecimal(int ordinal) => throw new NotSupportedException();
        public override double GetDouble(int ordinal) => throw new NotSupportedException();
        public override Type GetFieldType(int ordinal) => throw new NotSupportedException();
        public override float GetFloat(int ordinal) => throw new NotSupportedException();
        public override Guid GetGuid(int ordinal) => throw new NotSupportedException();
        public override short GetInt16(int ordinal) => throw new NotSupportedException();
        public override int GetInt32(int ordinal) => throw new NotSupportedException();
        public override long GetInt64(int ordinal) => throw new NotSupportedException();
        public override string GetName(int ordinal) => columns[ordinal];
        public override int GetOrdinal(string name) => Array.IndexOf(columns, name);
        public override string GetString(int ordinal) => throw new NotSupportedException();
        public override object GetValue(int ordinal) => throw new NotSupportedException();
        public override int GetValues(object[] values) => 0;
        public override bool IsDBNull(int ordinal) => true;
        public override IEnumerator GetEnumerator() => Array.Empty<object>().GetEnumerator();
    }

    private sealed class UnorderedTurnStore(Guid[] turnIds) : AssistantTurnStore
    {
        public override bool Handles(Access access) => access == Access.Business;
        public override Task<Guid[]> ListTurnIdsAsync(Guid owner, Access access, Guid conversationId, CancellationToken ct) => Task.FromResult(turnIds);
        public override Task<AssistantTurnStreamRow?> ReadStreamAsync(Guid owner, Access access, Guid id, CancellationToken ct) => throw new NotSupportedException();
        public override Task<AssistantTurnTitleRow?> ReadTitleAsync(Guid owner, Access access, Guid id, CancellationToken ct) => throw new NotSupportedException();
        public override Task<bool> TurnExistsAsync(Guid owner, Access access, Guid id, CancellationToken ct) => throw new NotSupportedException();
        public override Task<AssistantTurnBase?> GetAsync(Guid owner, Access access, Guid id, bool forUpdate, CancellationToken ct) => throw new NotSupportedException();
        public override Task<Guid?> FindActiveAsync(Guid owner, Access access, Guid conversationId, CancellationToken ct) => throw new NotSupportedException();
        public override Task<AssistantConversationBase?> GetConversationAsync(Guid owner, Access access, Guid id, uint? version, CancellationToken ct) => throw new NotSupportedException();
        public override Task<AssistantMessageBase?> GetMessageAsync(Guid owner, Access access, Guid conversationId, Guid messageId, CancellationToken ct) => throw new NotSupportedException();
        public override Task<AssistantMessageBase?> GetMessageMetadataAsync(Guid owner, Access access, IAssistantTurn turn, CancellationToken ct) => throw new NotSupportedException();
        public override Task<AssistantMessageBase[]> ListMessagesAsync(Guid owner, Access access, Guid conversationId, IReadOnlyList<Guid>? ids, CancellationToken ct) => throw new NotSupportedException();
        public override Task<AssistantHistoryMessageRow[]> ListHistoryPrivacyAsync(Guid owner, Access access, Guid conversationId, CancellationToken ct) => throw new NotSupportedException();
        public override Task<AssistantStoredAttachmentRow[]> ListAttachmentsAsync(Guid conversationId, CancellationToken ct) => throw new NotSupportedException();
        public override Task<int> CountUnboundAttachmentsAsync(Guid conversationId, IReadOnlyList<Guid> ids, CancellationToken ct) => throw new NotSupportedException();
        public override AssistantTurnBase CreateTurn(Guid conversationId, DateTime nowUtc) => throw new NotSupportedException();
        public override AssistantMessageBase CreateMessage(Guid conversationId, string role, string status, string? text, DateTime nowUtc) => throw new NotSupportedException();
        public override Task<AssistantDurableOperationBase?> GetBindingAsync(Guid owner, Access access, Guid id, CancellationToken ct) => throw new NotSupportedException();
        public override Task<AssistantTurnBase?> GetBindingTurnAsync(Guid bindingId, Guid conversationId, CancellationToken ct) => throw new NotSupportedException();
    }

    private sealed class UnusedAttachments : IAssistantAttachmentRepository
    {
        public Task<AssistantAttachmentRow?> GetAsync(Guid owner, Access access, Guid conversationId, Guid attachmentId, CancellationToken ct) => throw new NotSupportedException();
        public Task<IReadOnlyList<AssistantAttachmentRow>> ListAsync(Guid owner, Access access, Guid conversationId, IReadOnlyList<Guid> ids, CancellationToken ct) => throw new NotSupportedException();
        public Task<int> CountUnboundAsync(Access access, Guid conversationId, DateTime sinceUtc, CancellationToken ct) => throw new NotSupportedException();
        public Domain.Common.IVersioned Add(Access access, Guid conversationId, string fileName, string mediaType, string storageKey, long length, DateTime nowUtc) => throw new NotSupportedException();
        public Task RemoveAsync(Guid owner, Access access, AssistantAttachmentRow attachment, uint expectedVersion, DateTime nowUtc, CancellationToken ct) => throw new NotSupportedException();
        public Task BindAsync(Guid owner, Access access, Guid conversationId, Guid messageId, IReadOnlyList<Guid> ids, CancellationToken ct) => throw new NotSupportedException();
    }

    private sealed class TenantStub : ITenantContext
    {
        public Guid? TenantId { get; } = Guid.CreateVersion7();
        public TenantKind? TenantKind => Domain.Tenancy.TenantKind.Business;
        public Guid RequiredTenantId => TenantId!.Value;
    }
}
