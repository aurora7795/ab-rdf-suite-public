using System.Text;
using Xunit;

namespace AbRdfSuite.AppCore.Tests;

public sealed class MacCredentialStoreDiagnosticTests
{
    [RealCredentialStoreTests.RealStoreFact(RealCredentialStoreTests.Platform.MacOS)]
    public void Diagnose()
    {
        var report = new StringBuilder();
        foreach (var secret in new[] { "plain", "with space", "q\"uote", "back\\slash", "é", "p\"w\\1 é" })
        {
            var key = "diag:" + Guid.NewGuid().ToString("N");
            var hex = Convert.ToHexString(Encoding.UTF8.GetBytes(secret));
            var (c1, o1) = OsCredentialStores.Run("/usr/bin/security", ["-i"], "add-generic-password -U -s \"AbRdfSuite\" -a \"" + key + "\" -X " + hex + "\n");
            var (c2, o2) = OsCredentialStores.Run("/usr/bin/security", ["find-generic-password", "-s", "AbRdfSuite", "-a", key, "-w"], null);
            var (c3, o3) = OsCredentialStores.Run("/usr/bin/security", ["find-generic-password", "-s", "AbRdfSuite", "-a", key, "-g"], null);
            report.AppendLine("[" + secret + "] hex=" + hex + " add=" + c1 + ":" + o1.Trim() + " find-w=" + c2 + ":" + o2.Trim() + " find-g=" + c3 + ":" + o3.Trim());
            OsCredentialStores.Run("/usr/bin/security", ["delete-generic-password", "-s", "AbRdfSuite", "-a", key], null);
        }

        Assert.Fail(report.ToString());
    }
}
