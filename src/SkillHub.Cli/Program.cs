using System.Text;

namespace SkillHub.Cli;

internal static class Program
{
    public static async Task<int> Main(string[] args)
    {
        Console.OutputEncoding = new UTF8Encoding(encoderShouldEmitUTF8Identifier: false);
        using var cancellation = new CancellationTokenSource();
        Console.CancelKeyPress += (_, e) =>
        {
            e.Cancel = true;
            cancellation.Cancel();
        };

        return await CliApp.RunAsync(args, Console.Out, Console.Error, stdoutIsTerminal: !Console.IsOutputRedirected, cancellationToken: cancellation.Token).ConfigureAwait(false);
    }
}
