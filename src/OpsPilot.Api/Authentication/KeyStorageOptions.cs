namespace OpsPilot.Api.Authentication;

internal sealed class KeyStorageOptions
{
    public const string SectionName = "DataProtection";

    public string? KeysPath { get; set; }

    public KeyCertificateOptions? Certificate { get; set; }

    public KeyCertificateOptions[] PreviousCertificates { get; set; } = [];

    public bool IsWritable
    {
        get
        {
            if (string.IsNullOrWhiteSpace(this.KeysPath) || !Directory.Exists(this.KeysPath))
            {
                return false;
            }

            try
            {
                using var probe = new FileStream(
                    Path.Combine(this.KeysPath, $".probe-{Guid.NewGuid():N}"),
                    FileMode.CreateNew,
                    FileAccess.Write,
                    FileShare.None,
                    bufferSize: 1,
                    FileOptions.DeleteOnClose
                );

                return true;
            }
            catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
            {
                return false;
            }
        }
    }
}

internal sealed class KeyCertificateOptions
{
    public string? Path { get; set; }

    public string? Password { get; set; }
}
