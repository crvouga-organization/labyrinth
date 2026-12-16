using static Labyrinth.Bootstrap.Wire;

namespace Labyrinth.Bootstrap;

// The installed entry point never accepts a key, channel or directory override.
internal static class Program
{
    internal const string Unsupported = "Unsupported installer request. Application and saves unchanged.";

    internal static Build VerifyFiles(string proof, string zip, IVerification verifier)
    {
        var release = Channel.Verify(Disk.Read(proof, Channel.MaxProof), verifier);
        Disk.Check(zip);
        using var archive = File.OpenRead(zip);
        Packages.VerifyArchive(archive, release.Package);
        return release.Build;
    }

    private static int Main(string[] args)
    {
        if (args is ["--verify-channel", var proof, var zip])
        {
            try
            {
                Production.CheckPins();
                var build = VerifyFiles(proof, zip, new Production());
                Console.OpenStandardOutput().Write(Encode(build));
                return 0;
            }
            catch (Exception)
            {
                Console.Error.WriteLine("Desktop release verification failed.");
                return 1;
            }
        }
        if (args is ["--policy"])
        {
            Console.WriteLine(Channel.Current);
            Console.WriteLine(Channel.Archives);
            Console.WriteLine(Channel.Workflow);
            Console.WriteLine(Channel.Issuer);
            Console.WriteLine(Channel.BundleId);
            Console.WriteLine("Cosign " + Production.CosignVersion);
        }
        else
        {
            Startup request;
            try { request = Startup.Parse(args); }
            catch (InvalidDataException) { Console.Error.WriteLine(Unsupported); return 1; }
            try { return Installed.Start(request); }
            catch (NotSupportedException) { }
            catch (Exception)
            {
                Console.Error.WriteLine("Unable to start a verified desktop session.");
                return 1;
            }
        }
        Console.Error.WriteLine(Production.Trust);
        Console.Error.WriteLine(Production.Apple);
        Console.Error.WriteLine("Installed activation is disabled.");
        return 1;
    }
}
