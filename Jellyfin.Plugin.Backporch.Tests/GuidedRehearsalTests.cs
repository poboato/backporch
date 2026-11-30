using System.Reflection;
using Jellyfin.Plugin.Backporch.Acme;
using Jellyfin.Plugin.Backporch.Configuration;
using Xunit;

namespace Jellyfin.Plugin.Backporch.Tests;

/// <summary>
/// The guided flow issues twice: once against staging to prove the setup costs nothing to
/// get wrong, then for real. Both runs work from copies of the same configuration, and the
/// rehearsal's leftovers are deleted afterwards — so what the copy shares with the original,
/// and what it deliberately does not, is load-bearing.
/// </summary>
public class GuidedRehearsalTests
{
    private static PluginConfiguration Rehearsal(PluginConfiguration config)
    {
        var method = typeof(AcmeService).GetMethod(
            "CloneForTestRun", BindingFlags.NonPublic | BindingFlags.Static)
            ?? throw new InvalidOperationException("CloneForTestRun is missing.");

        return (PluginConfiguration)method.Invoke(null, new object[] { config })!;
    }

    private static PluginConfiguration Live() => new()
    {
        Enabled = true,
        Challenge = ChallengeKind.Http,
        Domain = "jellyfin.example.com",
        AccountEmail = "someone@example.com",
        CertificatePath = "/data/backporch/certificate.pfx"
    };

    /// <summary>
    /// The guided run deletes the rehearsal's output in a <c>finally</c>, without checking
    /// what it is deleting. If the two runs ever shared an output path, a single press of
    /// "Get my certificate" would delete the certificate Jellyfin is currently serving —
    /// and the server would come back on a self-signed one at its next restart.
    /// </summary>
    [Fact]
    public void TheRehearsalNeverWritesWhereTheRealCertificateLives()
    {
        var config = Live();
        var rehearsal = Rehearsal(config);

        Assert.NotEqual(config.CertificatePath, rehearsal.CertificatePath);
        Assert.StartsWith(config.CertificatePath, rehearsal.CertificatePath, StringComparison.Ordinal);
        Assert.Equal("/data/backporch/certificate.pfx", config.CertificatePath);
    }

    /// <summary>
    /// A rehearsal that proved a different name has proved nothing useful: it exists to
    /// catch a failure before it costs a production rate limit.
    /// </summary>
    [Fact]
    public void TheRehearsalProvesTheNameTheRealRunWillAskFor()
    {
        var config = Live();

        Assert.Equal(config.Domain, Rehearsal(config).Domain);
    }
}
