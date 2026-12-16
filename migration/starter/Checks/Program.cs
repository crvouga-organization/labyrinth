using System.Security.Cryptography;
using StarterChecks;

if (Path.GetFileName(Environment.ProcessPath) is "server" or "client" or "launcher")
    return Site.Role(args);
if (args.Length != 0 || !OperatingSystem.IsLinux() || string.IsNullOrEmpty(Environment.GetEnvironmentVariable("DOTNET_ROOT")))
{
    Console.Error.WriteLine("Run the no-argument Linux rehearsal with a private .NET 10 build.");
    return 2;
}

var temp = Directory.CreateTempSubdirectory("lab-starter-rehearsal-");
try
{
    using var key = ECDsa.Create(ECCurve.NamedCurves.nistP256);
    new Suite(new Site(temp.FullName), key).Run();
    return 0;
}
finally { temp.Delete(recursive: true); }
