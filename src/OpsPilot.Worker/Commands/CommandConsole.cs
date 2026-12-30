using System.Text;

namespace OpsPilot.Worker.Commands;

internal sealed record CommandConsole(
    TextReader Input,
    TextWriter Output,
    TextWriter Error,
    bool IsInputRedirected,
    Func<ConsoleKeyInfo> ReadKey
)
{
    public static CommandConsole System() =>
        new(Console.In, Console.Out, Console.Error, Console.IsInputRedirected, () => Console.ReadKey(intercept: true));

    public async Task<string?> ReadPasswordAsync(CancellationToken cancellationToken)
    {
        if (this.IsInputRedirected)
        {
            string? line = await this.Input.ReadLineAsync(cancellationToken);
            if (line is null)
            {
                this.Error.WriteLine("No password was given on standard input.");
            }

            return line;
        }

        string password = await this.PromptAsync("Password: ");
        if (password != await this.PromptAsync("Repeat password: "))
        {
            this.Error.WriteLine("The passwords do not match.");

            return null;
        }

        return password;
    }

    public async Task<string> ReadSecretAsync(string prompt, CancellationToken cancellationToken)
    {
        string? secret = this.IsInputRedirected
            ? await this.Input.ReadLineAsync(cancellationToken)
            : await this.PromptAsync(prompt);

        return secret?.Trim() ?? string.Empty;
    }

    private async Task<string> PromptAsync(string prompt)
    {
        await this.Error.WriteAsync(prompt);
        var typed = new StringBuilder();
        for (ConsoleKeyInfo key = this.ReadKey(); key.Key != ConsoleKey.Enter; key = this.ReadKey())
        {
            if (key.Key == ConsoleKey.Backspace)
            {
                typed.Length = Math.Max(typed.Length - 1, 0);
            }
            else if (!char.IsControl(key.KeyChar))
            {
                typed.Append(key.KeyChar);
            }
        }

        this.Error.WriteLine();

        return typed.ToString();
    }
}
