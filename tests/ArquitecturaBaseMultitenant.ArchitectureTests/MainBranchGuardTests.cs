namespace ArquitecturaBaseMultitenant.ArchitectureTests;

/// <summary>
/// Comprueba el formato local, la separación de la sincronización opcional y el aviso de CI en main.
/// </summary>
public sealed class MainBranchGuardTests
{
    private static string Hook(string name) => File.ReadAllText(Path.Combine(SolutionRoot.FullPath, "scripts", "hooks", name));

    [Fact]
    public void The_pre_commit_hook_checks_the_format_the_ci_checks_on_the_staged_files()
    {
        var hook = Hook("pre-commit");

        const string formatter = "scripts/arneses/reglas/indice.mjs";
        Assert.Contains("node " + formatter, hook, StringComparison.Ordinal);
        var script = File.ReadAllText(Path.Combine(SolutionRoot.FullPath, formatter));
        Assert.Contains("'diff','--cached','--name-only','--diff-filter=ACMR','-z','--','*.cs'", script, StringComparison.Ordinal);
        Assert.Contains("'checkout-index'", script, StringComparison.Ordinal);
        Assert.Contains("'dotnet',['format','whitespace','.','--folder','--verify-no-changes']", script, StringComparison.Ordinal);
    }

    [Fact]
    public void Quality_hooks_never_publish_and_synchronization_is_installed_separately()
    {
        Assert.False(File.Exists(Path.Combine(SolutionRoot.FullPath, "scripts", "hooks", "post-commit")));
        Assert.DoesNotContain("Register-ScheduledTask", Hook("instalar.ps1"), StringComparison.Ordinal);
        Assert.Contains("Register-ScheduledTask", Hook("instalar-sincronizacion.ps1"), StringComparison.Ordinal);
        Assert.Contains("scripts/hooks/sincronizar-main.sh", Hook("instalar-sincronizacion.ps1"), StringComparison.Ordinal);

        var sync = Hook("sincronizar-main.sh");
        Assert.Contains("git merge --ff-only", sync, StringComparison.Ordinal);
        Assert.Contains("git merge-tree --write-tree", sync, StringComparison.Ordinal);
        Assert.Contains("git update-ref refs/heads/main \"$mezcla\" \"$local_\"", sync, StringComparison.Ordinal);
        Assert.Contains("git push --quiet origin main", sync, StringComparison.Ordinal);
        Assert.DoesNotContain("--force", sync, StringComparison.Ordinal);
        Assert.DoesNotContain("git reset", sync, StringComparison.Ordinal);
        Assert.DoesNotContain("git stash", sync, StringComparison.Ordinal);
    }

    [Fact]
    public void The_ci_opens_the_main_is_red_issue_when_main_fails()
    {
        var workflow = File.ReadAllText(Path.Combine(SolutionRoot.FullPath, ".github", "workflows", "ci.yml"));
        var job = workflow[workflow.IndexOf("  aviso-main:", StringComparison.Ordinal)..];

        Assert.Contains("needs: [alcance, build-and-test]", job, StringComparison.Ordinal);
        Assert.Contains("if: always() && github.event_name != 'pull_request' && github.ref == 'refs/heads/main'", job, StringComparison.Ordinal);
        Assert.Contains("issues: write", job, StringComparison.Ordinal);
        // Cuándo se abre y qué verde lo cierra lo prueba scripts/tocado/ci.test.mjs.
        Assert.Contains("run: node scripts/tocado/aviso-main.mjs", job, StringComparison.Ordinal);
    }
}
