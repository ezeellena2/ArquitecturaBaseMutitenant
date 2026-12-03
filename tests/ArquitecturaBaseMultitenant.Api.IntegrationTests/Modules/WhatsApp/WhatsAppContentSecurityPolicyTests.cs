using ArquitecturaBaseMultitenant.Api.IntegrationTests.Support;

namespace ArquitecturaBaseMultitenant.Api.IntegrationTests.Modules.WhatsApp;

/// <summary>
/// El alta embebida de números (E9): con el módulo instalado, la CSP del SPA permite el SDK de Meta, sus marcos de
/// facebook.com y las conexiones del SDK, y nada más. Sin scripts en línea ni eval. Sale con el módulo.
/// </summary>
[Collection(ApiTestGroup.Name)]
public sealed class WhatsAppContentSecurityPolicyTests(ApiFactory factory)
{
    [Fact]
    public async Task The_spa_policy_allows_the_meta_sdk_and_its_frames_without_inline_scripts()
    {
        using var client = factory.CreateClient();

        using var response = await client.GetAsync("/alive", TestContext.Current.CancellationToken);

        var policy = Assert.Single(response.Headers.GetValues("Content-Security-Policy"));
        Assert.Equal(["'self'", "https://connect.facebook.net"], Directive(policy, "script-src"));
        Assert.Equal(["'self'", "https://facebook.com", "https://*.facebook.com"], Directive(policy, "frame-src"));
        Assert.Equal(["'self'", "https://connect.facebook.net", "https://facebook.com", "https://*.facebook.com"],
            Directive(policy, "connect-src"));
    }

    [Fact]
    public async Task The_spa_policy_allows_the_official_flow_preview_on_business_facebook_com_in_frame_src()
    {
        using var client = factory.CreateClient();

        using var response = await client.GetAsync("/alive", TestContext.Current.CancellationToken);

        var policy = Assert.Single(response.Headers.GetValues("Content-Security-Policy"));
        var frameSources = Directive(policy, "frame-src");

        Assert.True(AllowsFrameOrigin(frameSources, new Uri("https://business.facebook.com/wa/manage/flows/998877/preview/")));
        Assert.False(AllowsFrameOrigin(frameSources, new Uri("http://business.facebook.com/wa/manage/flows/998877/preview/")));
        Assert.False(AllowsFrameOrigin(frameSources, new Uri("https://evilfacebook.com/wa/manage/flows/998877/preview/")));
    }

    private static bool AllowsFrameOrigin(IEnumerable<string> sources, Uri target)
    {
        foreach (var source in sources)
        {
            if (source.StartsWith('\'')) continue;
            var parts = source.Split("://", 2, StringSplitOptions.None);
            if (parts.Length != 2) continue;
            if (!string.Equals(parts[0], target.Scheme, StringComparison.OrdinalIgnoreCase)) continue;

            var hostPattern = parts[1];
            if (hostPattern.StartsWith("*.", StringComparison.Ordinal))
            {
                var suffix = hostPattern[1..]; // ".facebook.com"
                if (target.Host.EndsWith(suffix, StringComparison.OrdinalIgnoreCase) && target.Host.Length > suffix.Length)
                    return true;
            }
            else if (string.Equals(hostPattern, target.Host, StringComparison.OrdinalIgnoreCase))
            {
                return true;
            }
        }

        return false;
    }

    private static string[] Directive(string policy, string name) =>
        policy.Split(';', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries)
            .Select(part => part.Split(' ', StringSplitOptions.RemoveEmptyEntries))
            .Single(part => part[0] == name)[1..];
}
