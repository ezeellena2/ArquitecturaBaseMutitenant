using ArquitecturaBaseMultitenant.Domain.Legal;

namespace ArquitecturaBaseMultitenant.Domain.UnitTests.Legal;

/// <summary>Vencimiento, reentrega del mensaje y carreras con la baja.</summary>
public sealed class DataExportTests
{
    private static readonly DateTime Now = new(2026, 12, 28, 14, 0, 0, DateTimeKind.Utc);

    [Fact]
    public void Confirmation_belongs_only_to_the_pending_copy()
    {
        var export = DataExport.Request(Guid.NewGuid(), "first", Now);
        Assert.Equal("first", export.RecipientKey);
        Assert.True(export.TryStart());
        Assert.True(export.TryReconfirm("second"));
        Assert.Equal("second", export.RecipientKey);
        Assert.True(export.TryComplete(Guid.NewGuid(), Now));
        Assert.False(export.TryReconfirm("third"));
        Assert.Null(export.RecipientKey);
    }

    [Fact]
    public void A_redelivery_can_resume_but_only_the_first_publication_wins()
    {
        var export = DataExport.Request(Guid.NewGuid(), "confirmed", Now);
        var file = Guid.NewGuid();
        Assert.True(export.TryStart());
        Assert.True(export.TryStart());
        var resumed = Now.AddSeconds(30);
        Assert.True(export.TryComplete(file, resumed));
        Assert.False(export.TryComplete(Guid.NewGuid(), resumed));
        export.Fail();
        Assert.False(export.TryStart());
        Assert.Equal(file, export.FileId);
        Assert.Null(export.DownloadError(resumed.AddHours(48).AddTicks(-1)));
        Assert.Equal(DataExportErrors.Expired, export.DownloadError(resumed.AddHours(48)));
        Assert.NotNull(export.DetachExpiredFile(resumed.AddHours(48)));
        Assert.Null(export.DetachExpiredFile(resumed.AddHours(48)));
        Assert.Equal(DataExportErrors.Expired, export.DownloadError(resumed.AddHours(49)));
    }

    [Fact]
    public void Revocation_wins_during_preparation_and_after_publication()
    {
        foreach (var ready in new[] { false, true })
        {
            var export = DataExport.Request(Guid.NewGuid(), "confirmed", Now);
            var file = Guid.NewGuid();
            Assert.True(export.TryStart());
            if (ready) Assert.True(export.TryComplete(file, Now));
            export.Revoke();
            Assert.Null(export.RecipientKey);
            export.Fail();
            Assert.False(export.TryComplete(file, Now));
            Assert.Equal(DataExportErrors.NotFound, export.DownloadError(Now));
            Assert.Equal(ready ? file : (Guid?)null, export.DetachExpiredFile(Now));
        }
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Exhaustion_prevents_late_publication(bool started)
    {
        var export = DataExport.Request(Guid.NewGuid(), "confirmed", Now);
        if (started) Assert.True(export.TryStart());
        Assert.Equal(DataExportErrors.NotReady, export.DownloadError(Now));
        export.Fail();
        export.Fail();
        Assert.False(export.TryStart());
        Assert.False(export.TryComplete(Guid.NewGuid(), Now));
        Assert.Equal(DataExportState.Failed, export.State);
        Assert.Null(export.RecipientKey);
        Assert.Equal(DataExportErrors.Failed, export.DownloadError(Now.AddDays(10)));
    }
}
