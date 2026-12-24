using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;

namespace OpsPilot.Api.Authentication;

internal sealed class KeyCertificates
{
    private KeyCertificates(X509Certificate2? current, X509Certificate2[] previous, bool areValid)
    {
        this.Current = current;
        this.All = current is null ? previous : [current, .. previous];
        this.AreValid = areValid;
    }

    public X509Certificate2? Current { get; }

    public X509Certificate2[] All { get; }

    public bool AreValid { get; }

    public static KeyCertificates Load(IConfigurationSection section)
    {
        KeyStorageOptions options = section.Get<KeyStorageOptions>() ?? new KeyStorageOptions();
        IConfigurationSection previousSection = section.GetSection(nameof(KeyStorageOptions.PreviousCertificates));
        // The binder skips a path given directly instead of under Path, which would leave the keys unencrypted.
        bool isMisplaced = new[] { section.GetSection(nameof(KeyStorageOptions.Certificate)), previousSection }
            .Concat(previousSection.GetChildren())
            .Any(x => !string.IsNullOrEmpty(x.Value));

        X509Certificate2? current = options.Certificate is null ? null : Load(options.Certificate);
        X509Certificate2?[] previous = [.. options.PreviousCertificates.Select(Load)];

        return new KeyCertificates(
            current,
            [.. previous.OfType<X509Certificate2>()],
            !isMisplaced && (options.Certificate is null || current is not null) && previous.All(x => x is not null)
        );
    }

    private static X509Certificate2? Load(KeyCertificateOptions options)
    {
        if (string.IsNullOrWhiteSpace(options.Path))
        {
            return null;
        }

        X509Certificate2 certificate;
        try
        {
            certificate = X509CertificateLoader.LoadPkcs12FromFile(options.Path, options.Password);
        }
        catch (Exception exception) when (exception is CryptographicException or IOException or UnauthorizedAccessException)
        {
            // Startup validation reports it, without the path or the password.
            return null;
        }

        using RSA? key = certificate.GetRSAPrivateKey();
        if (key is not null)
        {
            return certificate;
        }

        certificate.Dispose();

        return null;
    }
}
