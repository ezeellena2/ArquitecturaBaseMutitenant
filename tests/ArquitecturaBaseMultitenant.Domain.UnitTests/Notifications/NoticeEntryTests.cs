using ArquitecturaBaseMultitenant.Domain.Notifications;

namespace ArquitecturaBaseMultitenant.Domain.UnitTests.Notifications;

/// <summary>La lectura y el guardado son personales y nunca cambian la fecha de retiro.</summary>
public sealed class NoticeEntryTests
{
    private static readonly DateTime Start = DateTime.UnixEpoch;

    [Fact]
    public void A_second_read_and_saving_do_not_extend_the_original_deadline()
    {
        var entry = Create(90);
        Assert.Null(entry.ReadAtUtc);
        Assert.Null(entry.SavedAtUtc);
        Assert.True(entry.MarkRead(Start.AddMinutes(1)));
        Assert.False(entry.MarkRead(Start.AddMinutes(2)));
        Assert.Equal(Start.AddMinutes(1), entry.ReadAtUtc);
        Assert.True(entry.SetSaved(true, Start.AddDays(2)));
        Assert.False(entry.SetSaved(true, Start.AddDays(3)));
        Assert.Equal(Start.AddDays(2), entry.SavedAtUtc);
        Assert.True(entry.SetSaved(false, Start.AddDays(4)));
        Assert.Null(entry.SavedAtUtc);
        Assert.True(entry.SetSaved(true, Start.AddDays(89)));
        Assert.Equal(Start.AddDays(90), entry.ExpiresAtUtc);
        Assert.Equal(Start.AddDays(30), Create(30).ExpiresAtUtc);
    }

    [Fact]
    public void Expiration_is_exclusive_and_the_row_is_not_mutable_outside_its_lifetime()
    {
        var entry = Create(30);
        Assert.False(entry.MarkRead(Start.AddSeconds(-1)));
        Assert.False(entry.SetSaved(true, entry.ExpiresAtUtc));
        Assert.False(entry.MarkRead(entry.ExpiresAtUtc.AddSeconds(1)));
        Assert.Null(entry.SavedAtUtc);
        Assert.Null(entry.ReadAtUtc);
    }

    [Theory]
    [InlineData(20)]
    [InlineData(400)]
    public void Invalid_retention_is_not_silently_replaced(int days) =>
        Assert.Throws<ArgumentOutOfRangeException>(() => Create(days));

    [Fact]
    public void The_period_time_and_kind_cannot_be_guessed()
    {
        Assert.Throws<ArgumentException>(() => Create(30, Guid.Empty));
        Assert.Throws<ArgumentException>(() => Create(30, occurred: DateTime.SpecifyKind(Start, DateTimeKind.Unspecified)));
        Assert.Throws<ArgumentException>(() => Create(30, kind: "decision:other"));
    }

    private static NoticeEntry Create(int days, Guid? period = null, DateTime? occurred = null, string kind = "decision") =>
        NoticeEntry.Create(period ?? Guid.CreateVersion7(), kind, Guid.CreateVersion7(), Guid.CreateVersion7(),
            Guid.CreateVersion7(), occurred ?? Start, days, "Solicitud", "S-000082");
}
