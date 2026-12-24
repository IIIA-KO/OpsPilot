using System.Net;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.Configuration;
using OpsPilot.Api.Tests.Infrastructure;

namespace OpsPilot.Api.Tests.Accounts;

public sealed class KeyRingTests : IClassFixture<InvestigationApiFactory>
{
    private const string CertificatePassword = "test-certificate-password";

    private readonly InvestigationApiFactory _factory;

    public KeyRingTests(InvestigationApiFactory factory)
    {
        this._factory = factory;
    }

    [Theory]
    [InlineData(true, HttpStatusCode.OK)]
    [InlineData(false, HttpStatusCode.Unauthorized)]
    public async Task Session_ShouldSurviveARestartOnlyWithTheSameKeyRing(bool sameKeys, HttpStatusCode expected)
    {
        using var browser = new Browser(this._factory);
        await browser.SignInAsync(await this._factory.AddUserAsync());
        string other = Directory.CreateTempSubdirectory("opspilot-other-keys-").FullName;
        try
        {
            using WebApplicationFactory<Program> restarted = this._factory.WithWebHostBuilder(builder =>
                builder.ConfigureAppConfiguration(configuration =>
                {
                    if (!sameKeys)
                    {
                        configuration.AddInMemoryCollection(
                            new Dictionary<string, string?> { ["DataProtection:KeysPath"] = other });
                    }
                }));
            using var after = new Browser(restarted);
            after.Cookies[Browser.AuthCookie] = browser.Cookies[Browser.AuthCookie];

            using HttpResponseMessage response = await after.MeAsync();

            Assert.Equal(expected, response.StatusCode);
            Assert.NotEmpty(Directory.GetFiles(this._factory.KeysPath, "key-*.xml"));
        }
        finally
        {
            Directory.Delete(other, recursive: true);
        }
    }

    [Fact]
    public async Task Keys_ShouldBeEncryptedAndStayReadableAfterRotation_WhenACertificateIsSet()
    {
        string directory = Directory.CreateTempSubdirectory("opspilot-certificates-").FullName;
        string keys = Directory.CreateDirectory(Path.Combine(directory, "keys")).FullName;
        string first = WriteCertificate(directory, "first");
        string second = WriteCertificate(directory, "second");
        try
        {
            Guid id = await this._factory.AddUserAsync();
            string cookie;
            using (WebApplicationFactory<Program> encrypted = this.WithKeys(keys, ("Certificate", first)))
            {
                using var browser = new Browser(encrypted);
                await browser.SignInAsync(id);
                cookie = browser.Cookies[Browser.AuthCookie];
            }

            string key = await File.ReadAllTextAsync(
                Assert.Single(Directory.GetFiles(keys, "key-*.xml")),
                TestContext.Current.CancellationToken
            );
            Assert.Contains("EncryptedData", key, StringComparison.Ordinal);
            Assert.DoesNotContain("<masterKey", key, StringComparison.Ordinal);

            using WebApplicationFactory<Program> rotated =
                this.WithKeys(keys, ("Certificate", second), ("PreviousCertificates:0", first));
            using WebApplicationFactory<Program> replaced = this.WithKeys(keys, ("Certificate", second));
            Assert.Equal(HttpStatusCode.OK, await StatusAsync(rotated, cookie));
            Assert.Equal(HttpStatusCode.Unauthorized, await StatusAsync(replaced, cookie));
        }
        finally
        {
            Directory.Delete(directory, recursive: true);
        }
    }

    [Fact]
    public async Task Development_ShouldKeepKeysUnderTheContentRoot_WhenNoPathIsSet()
    {
        string contentRoot = Directory.CreateTempSubdirectory("opspilot-content-").FullName;
        try
        {
            using (WebApplicationFactory<Program> factory = this._factory.WithWebHostBuilder(builder =>
            {
                builder.UseEnvironment("Development");
                builder.UseContentRoot(contentRoot);
                builder.ConfigureAppConfiguration(configuration => configuration.AddInMemoryCollection(
                    new Dictionary<string, string?> { ["DataProtection:KeysPath"] = null }));
            }))
            {
                using var browser = new Browser(factory);
                await browser.RefreshTokenAsync();
            }

            Assert.NotEmpty(Directory.GetFiles(Path.Combine(contentRoot, ".keys"), "key-*.xml"));
        }
        finally
        {
            Directory.Delete(contentRoot, recursive: true);
        }
    }

    private static async Task<HttpStatusCode> StatusAsync(WebApplicationFactory<Program> factory, string cookie)
    {
        using var browser = new Browser(factory);
        browser.Cookies[Browser.AuthCookie] = cookie;
        using HttpResponseMessage response = await browser.MeAsync();

        return response.StatusCode;
    }

    private static string WriteCertificate(string directory, string name)
    {
        using var key = RSA.Create(2048);
        var request = new CertificateRequest($"CN={name}", key, HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1);
        using X509Certificate2 certificate =
            request.CreateSelfSigned(DateTimeOffset.UtcNow.AddDays(-1), DateTimeOffset.UtcNow.AddDays(1));
        string path = Path.Combine(directory, $"{name}.pfx");
        File.WriteAllBytes(path, certificate.Export(X509ContentType.Pkcs12, CertificatePassword));

        return path;
    }

    private WebApplicationFactory<Program> WithKeys(string keys, params (string Setting, string Path)[] certificates) =>
        this._factory.WithWebHostBuilder(builder =>
        {
            foreach ((string setting, string path) in certificates)
            {
                builder.UseSetting($"DataProtection:{setting}:Path", path);
                builder.UseSetting($"DataProtection:{setting}:Password", CertificatePassword);
            }

            builder.ConfigureAppConfiguration(configuration => configuration.AddInMemoryCollection(
                new Dictionary<string, string?> { ["DataProtection:KeysPath"] = keys }));
        });
}
