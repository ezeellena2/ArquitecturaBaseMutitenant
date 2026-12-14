using System.Net;
using System.Reflection;
using ArquitecturaBaseMultitenant.Api;
using ArquitecturaBaseMultitenant.Api.Hosting;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Hosting.Server;
using Microsoft.AspNetCore.Hosting.Server.Features;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Routing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace ArquitecturaBaseMultitenant.ArchitectureTests;

/// <summary>
/// KAN-685: cada ruta que recibe datos tiene un tope. Kestrel corta toda ruta en <see cref="RequestBodyLimits.Default"/> y la
/// que recibe un archivo declara el suyo con <c>[RequestSizeLimit]</c>; ninguna lo apaga.
/// </summary>
public sealed class RequestBodyLimitTests
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Theory]
    [InlineData(RequestBodyLimits.Default, HttpStatusCode.OK)]
    [InlineData(RequestBodyLimits.Default + 1, HttpStatusCode.RequestEntityTooLarge)]
    public async Task Kestrel_cuts_a_route_without_its_own_limit_at_the_default(long bytes, HttpStatusCode expected)
    {
        var builder = WebApplication.CreateSlimBuilder();
        builder.Logging.ClearProviders();
        builder.Services.AddPresentation();
        builder.WebHost.UseUrls("http://127.0.0.1:0");
        await using var app = builder.Build();
        app.Run(context => context.Request.Body.CopyToAsync(Stream.Null, context.RequestAborted));
        await app.StartAsync(Ct);
        var address = app.Services.GetRequiredService<IServer>().Features.Get<IServerAddressesFeature>()!.Addresses.Single();

        using var client = new HttpClient { BaseAddress = new Uri(address) };
        using var request = new HttpRequestMessage(HttpMethod.Post, "/") { Content = new ByteArrayContent(new byte[bytes]) };
        // El servidor contesta antes de que el cliente mande el cuerpo que no va a leer.
        request.Headers.ExpectContinue = true;
        using var response = await client.SendAsync(request, Ct);

        Assert.Equal(expected, response.StatusCode);
    }

    [Fact]
    public void Every_route_that_receives_a_file_declares_its_own_limit()
    {
        var actions = Actions(typeof(RequestBodyLimits).Assembly.GetTypes()).ToArray();

        Assert.Contains(actions, action => ReceivesFile(action.Method));
        Assert.Empty(actions.Where(action => ReceivesFile(action.Method) && !Declares<RequestSizeLimitAttribute>(action))
            .Select(Name));
    }

    [Fact]
    public void No_route_turns_the_limit_off() =>
        Assert.Empty(Actions(typeof(RequestBodyLimits).Assembly.GetTypes())
            .Where(Declares<DisableRequestSizeLimitAttribute>).Select(Name));

    [Theory]
    [InlineData(nameof(ProbeController.Single), true)]
    [InlineData(nameof(ProbeController.Wrapped), true)]
    [InlineData(nameof(ProbeController.Multipart), true)]
    [InlineData(nameof(ProbeController.Json), false)]
    public void The_control_sees_a_file_route(string method, bool receives) =>
        Assert.Equal(receives, ReceivesFile(typeof(ProbeController).GetMethod(method)!));

    private static IEnumerable<(Type Controller, MethodInfo Method)> Actions(IEnumerable<Type> types) =>
        types.Where(type => !type.IsAbstract && type.IsSubclassOf(typeof(ControllerBase)))
            .SelectMany(type => type.GetMethods(BindingFlags.Instance | BindingFlags.Public)
                .Where(method => method.GetCustomAttributes<HttpMethodAttribute>().Any())
                .Select(method => (type, method)));

    private static bool ReceivesFile(MethodInfo method) =>
        method.GetCustomAttribute<ConsumesAttribute>()?.ContentTypes.Contains("multipart/form-data") == true
        || method.GetParameters().Any(parameter => IsFile(parameter.ParameterType)
            || parameter.ParameterType.GetProperties().Any(property => IsFile(property.PropertyType)));

    private static bool IsFile(Type type) =>
        typeof(IFormFile).IsAssignableFrom(type) || typeof(IEnumerable<IFormFile>).IsAssignableFrom(type);

    private static bool Declares<TAttribute>((Type Controller, MethodInfo Method) action) where TAttribute : Attribute =>
        action.Method.IsDefined(typeof(TAttribute), true) || action.Controller.IsDefined(typeof(TAttribute), true);

    private static string Name((Type Controller, MethodInfo Method) action) =>
        $"{action.Controller.Name}.{action.Method.Name}";

#pragma warning disable CA1822 // Se miran con reflexión, como las acciones de un controller.
    private sealed record ProbeRequest(IFormFile? Attachment);

    private sealed class ProbeController : ControllerBase
    {
        public void Single(IFormFile file) { }

        public void Wrapped(ProbeRequest request) { }

        [Consumes("multipart/form-data")]
        public void Multipart() { }

        public void Json(string name) { }
    }
#pragma warning restore CA1822
}
