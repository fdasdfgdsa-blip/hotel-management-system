using System.Net;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;

namespace HotelManagement.Api;

internal static class LanAccess
{
    internal const int Port = 8443;

    public static void Configure(WebApplicationBuilder builder, string keyDirectory)
    {
        string? address = builder.Configuration["Hotel:LanAddress"];
        if (string.IsNullOrWhiteSpace(address))
        {
            return;
        }

        if (!IPAddress.TryParse(address, out var ip) || ip.GetAddressBytes() is not
            ([10, _, _, _] or [172, >= 16 and <= 31, _, _] or [192, 168, _, _]))
        {
            throw new InvalidOperationException("Hotel:LanAddress должен быть частным IPv4-адресом ПК.");
        }

        Directory.CreateDirectory(keyDirectory);
        string file = Path.Combine(keyDirectory, $"lan-{ip}.pfx");
        var certificate = LoadOrCreate(file, ip);
        Console.WriteLine($"LAN HTTPS {ip} SHA256 {certificate.GetCertHashString(HashAlgorithmName.SHA256)}");
        builder.WebHost.ConfigureKestrel(server =>
        {
            server.ListenAnyIP(8080);
            server.ListenAnyIP(Port, endpoint => endpoint.UseHttps(certificate));
        });
    }

    private static X509Certificate2 LoadOrCreate(string file, IPAddress ip)
    {
        if (File.Exists(file))
        {
            var existing = X509CertificateLoader.LoadPkcs12FromFile(file, null);
            if (existing.NotAfter.ToUniversalTime() > DateTime.UtcNow.AddDays(1))
            {
                return existing;
            }
            existing.Dispose();
        }

        using var key = RSA.Create(3072);
        var request = new CertificateRequest($"CN={ip}", key, HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1);
        var names = new SubjectAlternativeNameBuilder();
        names.AddIpAddress(ip);
        request.CertificateExtensions.Add(names.Build());
        request.CertificateExtensions.Add(new X509BasicConstraintsExtension(false, false, 0, true));
        request.CertificateExtensions.Add(new X509EnhancedKeyUsageExtension(
            new OidCollection { new("1.3.6.1.5.5.7.3.1") }, false));
        var now = DateTimeOffset.UtcNow;
        using var issued = request.CreateSelfSigned(now.AddMinutes(-5), now.AddDays(90));
        var bytes = issued.Export(X509ContentType.Pfx);
        File.WriteAllBytes(file, bytes);
        if (!OperatingSystem.IsWindows())
        {
            File.SetUnixFileMode(file, UnixFileMode.UserRead | UnixFileMode.UserWrite);
        }
        return X509CertificateLoader.LoadPkcs12(bytes, null);
    }
}
