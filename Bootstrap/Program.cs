using System.Text.Json;

namespace Labyrinth.Bootstrap;

// The installed entry point never accepts a key, channel or directory override.
internal sealed class Production : IVerification
{
    internal const string Trust = "Unavailable: production Sigstore root, workflow identity and transparency verification.";
    internal const string Apple = "Unavailable: Developer ID, hardened runtime, notarization, stapling and Gatekeeper verification.";
    internal const string Unsupported = "Unsupported installer request. Application and saves unchanged.";

    public Publisher Authenticate(byte[] message, JsonElement bundle) => throw new NotSupportedException(Trust);
    public void VerifyApplication(string directory, string platform) =>
        throw new NotSupportedException(platform.StartsWith("macos-", StringComparison.Ordinal) ?
            Apple : "Unavailable: verified native distribution.");

    private static int Main(string[] args)
    {
        if (args is [] or ["--install"] or ["--policy"])
        {
            if (args is ["--policy"])
            {
                Console.WriteLine(Channel.Current);
                Console.WriteLine(Channel.Archives);
                Console.WriteLine(Channel.Workflow);
                Console.WriteLine(Channel.Issuer);
                Console.WriteLine(Channel.BundleId);
            }
            Console.Error.WriteLine(Trust);
            Console.Error.WriteLine(Apple);
            Console.Error.WriteLine("Installed activation is disabled.");
        }
        else Console.Error.WriteLine(Unsupported);
        return 1;
    }
}
