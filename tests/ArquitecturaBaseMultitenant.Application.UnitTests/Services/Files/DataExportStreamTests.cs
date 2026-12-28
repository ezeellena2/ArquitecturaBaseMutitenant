using ArquitecturaBaseMultitenant.Application.Models.Files;

namespace ArquitecturaBaseMultitenant.Application.UnitTests.Services.Files;

public sealed class DataExportStreamTests
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Revocation_after_the_first_block_interrupts_the_download_without_exposing_the_next_block()
    {
        var source = new MemoryStream([1, 2, 3, 4, 5]);
        var positions = new List<long>();
        await using var download = new DataExportStream(source, token =>
        {
            Assert.Equal(Ct, token);
            positions.Add(source.Position);
            return Task.FromResult(positions.Count == 1);
        });

        var buffer = new byte[2];
        Assert.Equal(2, await download.ReadAsync(buffer.AsMemory(), Ct));
        Assert.Equal(new byte[] { 1, 2 }, buffer);
        await Assert.ThrowsAsync<OperationCanceledException>(() => download.ReadAsync(buffer, 0, buffer.Length, Ct));
        Assert.Equal([2L, 4L], positions);
        Assert.Equal(new byte[] { 1, 2 }, buffer);
        Assert.False(source.CanRead);
        Assert.False(download.CanRead);
    }

    [Fact]
    public async Task An_authorized_download_reaches_eof_and_disposes_the_source()
    {
        var source = new MemoryStream([10, 20, 30]);
        var checks = 0;
        await using (var download = new DataExportStream(source, _ =>
        {
            checks++;
            return Task.FromResult(true);
        }))
        {
            var buffer = new byte[4];
            Assert.Equal(2, await download.ReadAsync(buffer.AsMemory(1, 2), Ct));
            Assert.Equal(1, await download.ReadAsync(buffer.AsMemory(3), Ct));
            Assert.Equal(0, await download.ReadAsync(buffer.AsMemory(), Ct));
            Assert.Equal(new byte[] { 0, 10, 20, 30 }, buffer);
            Assert.Equal(2, checks);
        }
        Assert.False(source.CanRead);
    }

    [Fact]
    public void Synchronous_read_cannot_bypass_the_check_and_disposal_closes_the_source()
    {
        var source = new MemoryStream([1]);
        using (var download = new DataExportStream(source, _ => Task.FromResult(false)))
        {
            Assert.Throws<NotSupportedException>(() => download.ReadByte());
            Assert.Equal(0, source.Position);
        }
        Assert.False(source.CanRead);
    }
}
