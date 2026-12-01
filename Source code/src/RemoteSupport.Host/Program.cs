
using System.Runtime.InteropServices;
using RemoteSupport.Host;

internal class Program
{
    private static string[] args = Array.Empty<string>();

    private const int SW_HIDE = 0;

    [DllImport("kernel32.dll")]
    private static extern IntPtr GetConsoleWindow();

    [DllImport("user32.dll")]
    private static extern bool ShowWindow(IntPtr hWnd, int nCmdShow);

    private static string? GetArgument(string name)
    {
        for (int i = 0; i < args.Length - 1; i++)
        {
            if (args[i] == name)
                return args[i + 1];
        }

        return null;
    }

    private static void HideConsole()
    {
        try
        {
            ShowWindow(GetConsoleWindow(), SW_HIDE);
        }
        catch
        {
        }
    }

    private static int HandleHelperCommands()
    {
        var putFiles = GetArgument("--put-files");

        if (putFiles != null)
        {
            HideConsole();
            return ClipboardAccess.RunPutFilesHelper(putFiles);
        }

        var getFiles = GetArgument("--get-files");

        if (getFiles != null)
        {
            HideConsole();
            return ClipboardAccess.RunGetFilesHelper(getFiles);
        }

        var getSelection = GetArgument("--get-selection");

        if (getSelection != null)
        {
            HideConsole();
            return ExplorerSelection.RunHelper(getSelection);
        }

        var printFile = GetArgument("--print-file");

        if (printFile != null)
        {
            HideConsole();

            int index = Array.IndexOf(args, "--print-file");

            string answerPath =
                index >= 0 && args.Length > index + 2
                    ? args[index + 2]
                    : "";

            var result = RemoteSupport.Media.DocumentPrinter.Print(
                printFile,
                null,
                Path.GetFileName(printFile));

            try
            {
                if (!string.IsNullOrWhiteSpace(answerPath))
                {
                    File.WriteAllText(
                        answerPath,
                        RemoteSupport.Shared.Json.Serialize(result));
                }
            }
            catch
            {
            }

            return result.Ok ? 0 : 1;
        }

        return -1;
    }

    private static bool ValidateArguments(
        out string server,
        out string session,
        out string token)
    {
        server = GetArgument("--server") ?? "";
        session = GetArgument("--session") ?? "";
        token = GetArgument("--token") ?? "";

        if (string.IsNullOrWhiteSpace(server) ||
            string.IsNullOrWhiteSpace(session) ||
            string.IsNullOrWhiteSpace(token))
        {
            Console.Error.WriteLine(
                "Usage: RemoteSupport.Host --server <ws-url> " +
                "--session <id> --token <hostToken> " +
                "[--consent ask|auto] [--tech \"Name\"]");

            return false;
        }

        return true;
    }

    private static async Task<int> StartHostAsync()
    {
        if (!ValidateArguments(
            out var server,
            out var session,
            out var token))
        {
            return 2;
        }

        bool askConsent = string.Equals(
            GetArgument("--consent"),
            "ask",
            StringComparison.OrdinalIgnoreCase);

        var techName = GetArgument("--tech") ?? "A technician";
        var visitorCompany = GetArgument("--visitor") ?? "";
        bool showNotice = args.Contains("--notice");

        HideConsole();

        using var cts = new CancellationTokenSource();

        Console.CancelKeyPress += (_, e) =>
        {
            e.Cancel = true;
            cts.Cancel();
        };

        var engine = new HostEngine(
            server,
            session,
            token,
            askConsent,
            techName,
            visitorCompany,
            showNotice);

        try
        {
            await engine.RunAsync(cts.Token);
            return 0;
        }
        catch (Exception ex)
        {
            Console.Error.WriteLine(ex.Message);
            return 1;
        }
    }

    private static async Task<int> Main(string[] commandLineArgs)
    {
        args = commandLineArgs;

        int helperResult = HandleHelperCommands();

        if (helperResult != -1)
            return helperResult;

        return await StartHostAsync();
    }
}
