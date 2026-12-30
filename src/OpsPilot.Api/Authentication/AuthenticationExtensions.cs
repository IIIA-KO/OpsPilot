using Microsoft.AspNetCore.Antiforgery;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.DataProtection.KeyManagement;
using Microsoft.AspNetCore.DataProtection.Repositories;
using Microsoft.AspNetCore.DataProtection.XmlEncryption;
using Microsoft.Extensions.Options;
using OpsPilot.Api.Accounts;
using OpsPilot.Application.Abstractions;
using OpsPilot.Infrastructure;

namespace OpsPilot.Api.Authentication;

internal static class AuthenticationExtensions
{
    private const string DevelopmentKeysDirectory = ".keys";

    extension(WebApplicationBuilder builder)
    {
        public WebApplicationBuilder ConfigureAuthentication()
        {
            builder.Services
                .AddOptions<AccountAccessOptions>()
                .BindConfiguration(AccountAccessOptions.SectionName)
                .Validate(
                    options => options.Cookie.ExpireMinutes is >= 1 and <= 1440,
                    $"{AccountAccessOptions.SectionName}:Cookie:ExpireMinutes must be between 1 and 1440."
                )
                .Validate(
                    options => options.Cookie.AbsoluteExpirationHours is >= 1 and <= 720,
                    $"{AccountAccessOptions.SectionName}:Cookie:AbsoluteExpirationHours must be between 1 and 720."
                )
                .ValidateOnStart();

            builder.ConfigureKeyStorage();
            builder.ConfigureSessionCookie();
            builder.ConfigureAntiforgery();
            builder.Services.AddAuthorization();
            builder.Services.AddAccountAccess();
            builder.Services.AddScoped<AccountSignIn>();

            builder.Services.AddHttpContextAccessor();
            builder.Services.AddScoped<ICurrentUser, HttpCurrentUser>();

            return builder;
        }

        private void ConfigureKeyStorage()
        {
            // Data Protection accepts decryption certificates only while services are being registered.
            var certificates = KeyCertificates.Load(builder.Configuration.GetSection(KeyStorageOptions.SectionName));

            builder.Services
                .AddOptions<KeyStorageOptions>()
                .BindConfiguration(KeyStorageOptions.SectionName)
                .PostConfigure<IHostEnvironment>((options, environment) =>
                {
                    bool development = environment.IsDevelopment();
                    if (string.IsNullOrWhiteSpace(options.KeysPath))
                    {
                        if (!development)
                        {
                            return;
                        }

                        options.KeysPath = DevelopmentKeysDirectory;
                    }

                    options.KeysPath = Path.GetFullPath(options.KeysPath, environment.ContentRootPath);
                    if (development)
                    {
                        Directory.CreateDirectory(options.KeysPath);
                    }
                })
                .Validate(
                    options => options.IsWritable,
                    $"{KeyStorageOptions.SectionName}:KeysPath must name an existing, writable directory."
                )
                .Validate(
                    _ => certificates.AreValid,
                    $"{KeyStorageOptions.SectionName}:Certificate and {KeyStorageOptions.SectionName}:PreviousCertificates must name readable PKCS#12 files that hold an RSA certificate with its private key."
                )
                .ValidateOnStart();

            builder.Services.AddDataProtection()
                .SetApplicationName("OpsPilot")
                .UnprotectKeysWithAnyCertificate(certificates.All);
            builder.Services
                .AddOptions<KeyManagementOptions>()
                .Configure<IOptions<KeyStorageOptions>, ILoggerFactory>((options, storage, loggers) =>
                {
                    options.XmlRepository = new FileSystemXmlRepository(new DirectoryInfo(storage.Value.KeysPath!), loggers);
                    options.XmlEncryptor = certificates.Current is null
                        ? null
                        : new CertificateXmlEncryptor(certificates.Current, loggers);
                });
        }

        private void ConfigureSessionCookie()
        {
            builder.Services.AddScoped<SessionCookieEvents>();
            builder.Services
                .AddAuthentication(CookieAuthenticationDefaults.AuthenticationScheme)
                .AddCookie();
            builder.Services
                .AddOptions<CookieAuthenticationOptions>(CookieAuthenticationDefaults.AuthenticationScheme)
                .Configure<IHostEnvironment, IOptions<AccountAccessOptions>>((options, environment, access) =>
                {
                    CookieSecurity.Apply(options.Cookie, environment, CookieSecurity.AuthenticationName);
                    options.ExpireTimeSpan = access.Value.Cookie.IdleLifetime;
                    // SessionCookieEvents renews instead: the handler would copy the user's claims into the cookie.
                    options.SlidingExpiration = false;
                    options.EventsType = typeof(SessionCookieEvents);
                });
        }

        private void ConfigureAntiforgery()
        {
            builder.Services.AddAntiforgery();
            builder.Services
                .AddOptions<AntiforgeryOptions>()
                .Configure<IHostEnvironment>((options, environment) =>
                {
                    CookieSecurity.Apply(options.Cookie, environment, CookieSecurity.AntiforgeryName);
                    options.HeaderName = CookieSecurity.AntiforgeryHeader;
                    options.SuppressReadingTokenFromFormBody = true;
                });
        }
    }
}
