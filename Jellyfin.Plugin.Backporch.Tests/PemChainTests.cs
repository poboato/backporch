using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using Jellyfin.Plugin.Backporch.Acme;
using Xunit;

namespace Jellyfin.Plugin.Backporch.Tests;

/// <summary>
/// The PEM chain is read by a reverse proxy through OpenSSL, which is stricter than .NET:
/// a marker that does not start its own line ends the file as far as OpenSSL is concerned.
/// </summary>
public class PemChainTests
{
    /// <summary>
    /// Checks a PEM file the way OpenSSL reads it: every marker alone on its line, and a
    /// line break after the last one.
    /// </summary>
    /// <param name="pem">The file's text.</param>
    /// <param name="expectedBlocks">How many blocks the file should hold.</param>
    internal static void AssertWellFormedPem(string pem, int expectedBlocks)
    {
        Assert.EndsWith("-----\n", pem, StringComparison.Ordinal);
        Assert.DoesNotContain("\r", pem, StringComparison.Ordinal);

        var markers = 0;
        foreach (var line in pem.TrimEnd('\n').Split('\n'))
        {
            if (!line.Contains("-----", StringComparison.Ordinal))
            {
                continue;
            }

            Assert.Matches("^-----(BEGIN|END) [A-Z ]+-----$", line);
            markers++;
        }

        Assert.Equal(expectedBlocks * 2, markers);
    }

    private static string SelfSignedPem(string name)
    {
        using var key = ECDsa.Create(ECCurve.NamedCurves.nistP256);
        var request = new CertificateRequest("CN=" + name, key, HashAlgorithmName.SHA256);
        using var cert = request.CreateSelfSigned(DateTimeOffset.UtcNow, DateTimeOffset.UtcNow.AddDays(1));
        return cert.ExportCertificatePem();
    }

    /// <summary>
    /// Certes hands back each block with no trailing newline, which is how the two
    /// certificates ended up joined on one line. Reproduce that exactly.
    /// </summary>
    [Fact]
    public void BlocksWithoutTrailingNewlines_EachStartTheirOwnLine()
    {
        var leaf = SelfSignedPem("leaf.test");
        var issuer = SelfSignedPem("issuer.test");
        Assert.False(leaf.EndsWith('\n'), "the fixture should mimic Certes' output");

        var pem = AcmeService.JoinPem(new[] { leaf, issuer });

        AssertWellFormedPem(pem, 2);
        Assert.DoesNotContain("----------", pem, StringComparison.Ordinal);

        var loaded = new X509Certificate2Collection();
        loaded.ImportFromPem(pem);
        Assert.Equal(2, loaded.Count);
        Assert.Equal("CN=leaf.test", loaded[0].Subject);
    }

    /// <summary>
    /// A block that already ends in a line break, or in Windows line endings, must not
    /// gain blank lines or carriage returns.
    /// </summary>
    [Fact]
    public void BlocksWithTrailingNewlines_AreNotDoubled()
    {
        var leaf = SelfSignedPem("leaf.test") + "\n";
        var issuer = SelfSignedPem("issuer.test").Replace("\n", "\r\n", StringComparison.Ordinal) + "\r\n";

        var pem = AcmeService.JoinPem(new[] { leaf, issuer });

        AssertWellFormedPem(pem, 2);
        Assert.DoesNotContain("\n\n", pem, StringComparison.Ordinal);
    }
}
