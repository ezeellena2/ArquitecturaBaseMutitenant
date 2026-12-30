using ArquitecturaBaseMultitenant.Api.Idempotency;
using ArquitecturaBaseMultitenant.Api.IntegrationTests.Support;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Idempotency;
using ArquitecturaBaseMultitenant.Application.Models.Idempotency;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;

namespace ArquitecturaBaseMultitenant.Api.IntegrationTests.Api;

/// <summary>El consumidor presta la clave al escritor solo durante un intento, sin mezclarla con HTTP ni con otra entrega.</summary>
[Collection(ApiTestGroup.Name)]
public sealed class IdempotentRequestScopeTests(ApiFactory factory)
{
    [Fact]
    public void A_retry_reuses_the_request_but_not_the_previous_receipt_even_after_failure()
    {
        using var scope = factory.Services.CreateScope();
        var consumer = scope.ServiceProvider.GetRequiredService<IIdempotentRequestScope>();
        var writer = scope.ServiceProvider.GetRequiredService<IIdempotentRequestContext>();
        var request = new IdempotentRequest(Guid.NewGuid(), "digest", "fixture:save");
        var id = Guid.NewGuid();
        void InterruptedAttempt()
        {
            using var attempt = consumer.Enter(request);
            Assert.Same(request, writer.Request);
            writer.CommitBinding("fixture", id);
            Assert.Equal(("fixture", id), consumer.CommittedBinding);
            Assert.Throws<InvalidOperationException>(() => consumer.Enter(request with { Key = Guid.NewGuid() }));
            Assert.Same(request, writer.Request);
            Assert.Equal(("fixture", id), consumer.CommittedBinding);
            throw new OperationCanceledException();
        }
        Assert.Throws<OperationCanceledException>(InterruptedAttempt);
        Assert.Null(writer.Request);
        Assert.Null(consumer.CommittedBinding);
        using (consumer.Enter(request))
        {
            Assert.Same(request, writer.Request);
            Assert.Null(consumer.CommittedBinding);
        }
        Assert.Null(writer.Request);
    }

    [Fact]
    public void Two_consumers_keep_their_keys_separate_and_disposing_twice_does_not_clear_a_later_attempt()
    {
        using var first = factory.Services.CreateScope();
        using var second = factory.Services.CreateScope();
        var consumer = first.ServiceProvider.GetRequiredService<IIdempotentRequestScope>();
        var request = new IdempotentRequest(Guid.NewGuid(), "digest", "fixture:save");
        var other = request with { Key = Guid.NewGuid() };
        Assert.Throws<ArgumentException>(() => consumer.Enter(request with { Key = Guid.Empty }));
        var previous = consumer.Enter(request);
        using var parallel = second.ServiceProvider.GetRequiredService<IIdempotentRequestScope>().Enter(other);
        Assert.Same(request, first.ServiceProvider.GetRequiredService<IIdempotentRequestContext>().Request);
        Assert.Same(other, second.ServiceProvider.GetRequiredService<IIdempotentRequestContext>().Request);
        previous.Dispose();
        using var current = consumer.Enter(other);
        previous.Dispose();
        Assert.Same(other, first.ServiceProvider.GetRequiredService<IIdempotentRequestContext>().Request);
    }

    [Fact]
    public void A_consumer_cannot_replace_an_http_request_or_its_receipt()
    {
        using var scope = factory.Services.CreateScope();
        var consumer = scope.ServiceProvider.GetRequiredService<IIdempotentRequestScope>();
        var binding = scope.ServiceProvider.GetRequiredService<IdempotentRequestContext>();
        var accessor = scope.ServiceProvider.GetRequiredService<IHttpContextAccessor>();
        var request = new IdempotentRequest(Guid.NewGuid(), "digest", "fixture:save");
        var original = accessor.HttpContext;
        try
        {
            accessor.HttpContext = new DefaultHttpContext();
            Assert.Throws<InvalidOperationException>(() => consumer.Enter(request));
        }
        finally
        {
            accessor.HttpContext = original;
        }
        binding.Request = request;
        binding.ReservationId = Guid.NewGuid();
        binding.HasReference = true;
        var id = Guid.NewGuid();
        binding.CommitBinding("fixture", id);
        Assert.Throws<InvalidOperationException>(() => consumer.Enter(request));
        Assert.Same(request, binding.Request);
        Assert.Equal(("fixture", id), binding.CommittedBinding);
        Assert.True(binding.HasReference);
        Assert.NotNull(binding.ReservationId);
    }
}
