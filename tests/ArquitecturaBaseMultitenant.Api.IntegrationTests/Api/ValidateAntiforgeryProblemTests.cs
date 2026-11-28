using ArquitecturaBaseMultitenant.Api.Authentication;
using ArquitecturaBaseMultitenant.Api.ErrorHandling;
using ArquitecturaBaseMultitenant.Api.Idempotency;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Request;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Resources;
using ArquitecturaBaseMultitenant.Domain.Results;
using ArquitecturaBaseMultitenant.Domain.Tenancy;
using ArquitecturaBaseMultitenant.Domain.Users;
using Microsoft.AspNetCore.Antiforgery;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Abstractions;
using Microsoft.AspNetCore.Mvc.Filters;
using Microsoft.AspNetCore.Mvc.Infrastructure;
using Microsoft.AspNetCore.Mvc.ModelBinding;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;

namespace ArquitecturaBaseMultitenant.Api.IntegrationTests.Api;

public sealed class ValidateAntiforgeryProblemTests
{
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Invalid_antiforgery_returns_standard_validation_problem_and_honors_no_store(bool noStore)
    {
        var attribute = new ValidateAntiforgeryProblemAttribute { NoStore = noStore };
        using var provider = Services(isValid: false);
        var filter = Assert.IsAssignableFrom<IAsyncActionFilter>(attribute.CreateInstance(provider));
        var http = new DefaultHttpContext { TraceIdentifier = "trace-123" };
        var context = ActionContextFor(http);
        var nextCalled = false;

        await filter.OnActionExecutionAsync(context, () =>
        {
            nextCalled = true;
            return Task.FromResult(new ActionExecutedContext(context, [], controller: null!));
        });

        Assert.False(nextCalled);
        var result = Assert.IsType<ObjectResult>(context.Result);
        Assert.Equal(StatusCodes.Status400BadRequest, result.StatusCode);
        var problem = Assert.IsType<ProblemDetails>(result.Value);
        Assert.Equal(ValidationError.ErrorCode, problem.Extensions["code"]);
        Assert.Equal("trace-123", problem.Extensions["traceId"]);
        var errors = Assert.IsAssignableFrom<IReadOnlyDictionary<string, string[]>>(problem.Extensions["errors"]);
        Assert.Equal([ValidationTexts.Required], errors["requestVerificationToken"]);
        Assert.Equal(noStore ? "no-store" : string.Empty, http.Response.Headers.CacheControl.ToString());
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Valid_antiforgery_delegates_to_action_and_honors_no_store(bool noStore)
    {
        var attribute = new ValidateAntiforgeryProblemAttribute { NoStore = noStore };
        using var provider = Services(isValid: true);
        var filter = Assert.IsAssignableFrom<IAsyncActionFilter>(attribute.CreateInstance(provider));
        var http = new DefaultHttpContext();
        var context = ActionContextFor(http);
        var nextCalled = false;

        await filter.OnActionExecutionAsync(context, () =>
        {
            nextCalled = true;
            return Task.FromResult(new ActionExecutedContext(context, [], controller: null!));
        });

        Assert.True(nextCalled);
        Assert.Null(context.Result);
        Assert.Equal(noStore ? "no-store" : string.Empty, http.Response.Headers.CacheControl.ToString());
    }

    [Fact]
    public async Task Idempotency_filter_exposes_validated_key_to_controller_extensions()
    {
        var expected = Guid.CreateVersion7();
        var http = new DefaultHttpContext();
        http.Request.Headers["Idempotency-Key"] = expected.ToString("D");
        http.Request.Body = new MemoryStream("{}"u8.ToArray());
        http.Response.Body = new MemoryStream();
        var action = new ActionContext(http, new RouteData(),
            new ActionDescriptor { EndpointMetadata = [new IdempotentAttribute()] }, new ModelStateDictionary());
        var resource = new ResourceExecutingContext(action, [], []);
        var controller = new TestStubController { ControllerContext = new ControllerContext { HttpContext = http } };

        Assert.Throws<InvalidOperationException>(() => controller.GetIdempotencyKey());
        var observed = Guid.Empty;
        await new IdempotencyFilter(new StubStore(), new StubUser(), new StubTenant(), new StubSite())
            .OnResourceExecutionAsync(resource, () =>
            {
                observed = controller.GetIdempotencyKey();
                return Task.FromResult(new ResourceExecutedContext(resource, []));
            });

        Assert.Equal(expected, observed);
    }

    [Fact]
    public void Result_extensions_map_success_and_created_results_without_invoking_mapper_on_failure()
    {
        var http = new DefaultHttpContext { TraceIdentifier = "trace-map" };
        var controller = new TestStubController
        {
            ControllerContext = new ControllerContext { HttpContext = http },
            ProblemDetailsFactory = new StubProblemDetailsFactory(),
        };

        var mapped = Assert.IsType<JsonResult>(Result.Success(21).ToActionResult(controller, n => n * 2));
        Assert.Equal(StatusCodes.Status200OK, mapped.StatusCode);
        Assert.Equal(42, mapped.Value);

        var mapperCalled = false;
        var failed = Assert.IsType<ObjectResult>(Result.Failure<int>(Error.NotFound("Test.Missing", "Missing."))
            .ToActionResult(controller, n => { mapperCalled = true; return n; }));
        Assert.False(mapperCalled);
        Assert.Equal(StatusCodes.Status404NotFound, failed.StatusCode);

        var createdNoLocation = Assert.IsType<ObjectResult>(Result.Success("ok").ToCreatedResult(controller));
        Assert.Equal(StatusCodes.Status201Created, createdNoLocation.StatusCode);
        Assert.Equal("ok", createdNoLocation.Value);

        var createdWithLocation = Assert.IsType<CreatedResult>(Result.Success("abc")
            .ToCreatedResult(controller, id => $"/items/{id}"));
        Assert.Equal("/items/abc", createdWithLocation.Location);
        Assert.Equal("abc", createdWithLocation.Value);
    }

    private static ActionExecutingContext ActionContextFor(HttpContext http) =>
        new(new ActionContext(http, new RouteData(), new ActionDescriptor(), new ModelStateDictionary()),
            [], new Dictionary<string, object?>(), controller: null!);

    private static ServiceProvider Services(bool isValid)
    {
        var services = new ServiceCollection();
        services.AddSingleton<IAntiforgery>(new StubAntiforgery(isValid));
        services.AddSingleton<ProblemDetailsFactory>(new StubProblemDetailsFactory());
        return services.BuildServiceProvider();
    }

    private sealed class TestStubController : ControllerBase;

    private sealed class StubAntiforgery(bool isValid) : IAntiforgery
    {
        public AntiforgeryTokenSet GetAndStoreTokens(HttpContext httpContext) => throw new NotSupportedException();
        public AntiforgeryTokenSet GetTokens(HttpContext httpContext) => throw new NotSupportedException();
        public Task<bool> IsRequestValidAsync(HttpContext httpContext) => Task.FromResult(isValid);
        public void SetCookieTokenAndHeader(HttpContext httpContext) => throw new NotSupportedException();
        public Task ValidateRequestAsync(HttpContext httpContext) => throw new NotSupportedException();
    }

    private sealed class StubProblemDetailsFactory : ProblemDetailsFactory
    {
        public override ProblemDetails CreateProblemDetails(HttpContext httpContext, int? statusCode = null,
            string? title = null, string? type = null, string? detail = null, string? instance = null) =>
            new() { Status = statusCode, Title = title, Type = type, Detail = detail, Instance = instance };

        public override ValidationProblemDetails CreateValidationProblemDetails(HttpContext httpContext,
            ModelStateDictionary modelStateDictionary, int? statusCode = null, string? title = null,
            string? type = null, string? detail = null, string? instance = null) =>
            new(modelStateDictionary) { Status = statusCode, Title = title, Type = type, Detail = detail, Instance = instance };
    }

    private sealed class StubStore : IIdempotencyStore
    {
        public Task<IdempotencyReservation> ReserveAsync(Guid? tenantId, Guid userId, Guid key, string bodyHash, string route, CancellationToken cancellationToken) =>
            Task.FromResult(new IdempotencyReservation(Guid.CreateVersion7(), IdempotencyReservationState.Reserved));
        public Task CompleteAsync(Guid id, int statusCode, string responseBody, string? responseLocation, CancellationToken cancellationToken) => Task.CompletedTask;
        public Task ReleaseAsync(Guid id, CancellationToken cancellationToken) => Task.CompletedTask;
        public Task<int> CleanupExpiredAsync(CancellationToken cancellationToken) => Task.CompletedTask.ContinueWith(_ => 0, cancellationToken, TaskContinuationOptions.None, TaskScheduler.Default);
    }

    private sealed class StubUser : ICurrentUser { public Guid? UserId => Guid.Empty; public Access? Access => Domain.Users.Access.Consumer; }
    private sealed class StubTenant : ITenantContext { public Guid? TenantId => Guid.Empty; public TenantKind? TenantKind => Domain.Tenancy.TenantKind.Personal; public Guid RequiredTenantId => Guid.Empty; }
    private sealed class StubSite : IPublicSiteContext { public Guid? BusinessTenantId => null; public string? Slug => null; }
}
