using System.IO.Pipes;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using Gizmo86.Core.Control;

internal static class GizmoControlCommand
{
    private static readonly JsonSerializerOptions WireJsonOptions = new()
    {
        PropertyNameCaseInsensitive = true,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow
    };
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNameCaseInsensitive = true,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        WriteIndented = true,
        UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow
    };

    public static int Run(string[] args)
    {
        if (args.Length == 0 || args[0] is "help" or "--help" or "-h")
        {
            PrintUsage();
            return 0;
        }

        string command = args[0].ToLowerInvariant();
        if (command == "validate" && args.Length == 2)
            return Validate(args[1]);
        if (command == "apply" && args.Length is 2 or 3)
        {
            bool launch = args.Length == 3 && args[2].Equals("--launch", StringComparison.OrdinalIgnoreCase);
            if (args.Length == 3 && !launch) return UsageError();
            GizmoControlConfiguration? configuration = ReadConfiguration(args[1]);
            if (configuration is null) return 2;
            if (launch) configuration = configuration with { LaunchAfterApply = true };
            return Send(new GizmoControlRequest("apply", configuration));
        }
        if (command == "message" && args.Length is 2 or 3)
        {
            int durationSeconds = 6;
            if (args.Length == 3 && (!int.TryParse(args[2], out durationSeconds) ||
                                     durationSeconds is < 1 or > 30))
            {
                Console.Error.WriteLine("Message duration must be a whole number from 1 to 30 seconds.");
                return 2;
            }
            return Send(new GizmoControlRequest("message", MessageText: args[1],
                DurationSeconds: durationSeconds));
        }
        if (command == "clear-message" && args.Length == 1)
            return Send(new GizmoControlRequest("clear-message"));
        if (command == "inventory" && args.Length == 2 && args[1].Equals("read", StringComparison.OrdinalIgnoreCase))
            return Send(new GizmoControlRequest("inventory", InventoryOperation: "read"));
        if (command == "inventory" && args.Length == 3 &&
            (args[1].Equals("add", StringComparison.OrdinalIgnoreCase) ||
             args[1].Equals("remove", StringComparison.OrdinalIgnoreCase)))
            return Send(new GizmoControlRequest("inventory",
                InventoryOperation: args[1].ToLowerInvariant(), InventoryItemId: args[2]));
        if (command == "inventory" && args.Length == 3 && args[1].Equals("selector", StringComparison.OrdinalIgnoreCase) &&
            (args[2].Equals("unlock", StringComparison.OrdinalIgnoreCase) || args[2].Equals("auto", StringComparison.OrdinalIgnoreCase)))
            return Send(new GizmoControlRequest("inventory",
                InventoryOperation: args[2].Equals("unlock", StringComparison.OrdinalIgnoreCase) ? "selector-unlock" : "selector-auto"));
        if (command == "health" && args.Length == 2 && args[1].Equals("read", StringComparison.OrdinalIgnoreCase))
            return Send(new GizmoControlRequest("health", ResourceOperation: "read"));
        if (command == "health" && (args.Length == 2 || args.Length == 3) &&
            args[1].Equals("watch", StringComparison.OrdinalIgnoreCase))
        {
            int seconds = 2;
            if (args.Length == 3 && (!int.TryParse(args[2], out seconds) || seconds is < 1 or > 10))
            {
                Console.Error.WriteLine("Health watch duration must be from 1 to 10 seconds.");
                return 2;
            }
            return Send(new GizmoControlRequest("health", ResourceOperation: "watch", DurationSeconds: seconds));
        }
        if (command == "health" && args.Length == 4 && args[1].Equals("set", StringComparison.OrdinalIgnoreCase))
        {
            if (!int.TryParse(args[2], out int current) || !int.TryParse(args[3], out int maximum) ||
                maximum is < 1 or > 10 || current < 0 || current > maximum)
            {
                Console.Error.WriteLine("Health values must be current 0–maximum and maximum 1–10.");
                return 2;
            }
            return Send(new GizmoControlRequest("health", ResourceOperation: "set",
                HealthCurrent: current, HealthMaximum: maximum));
        }
        if (command == "entities" && args.Length == 2 && args[1].Equals("read", StringComparison.OrdinalIgnoreCase))
            return Send(new GizmoControlRequest("entities"));
        if (command == "telemetry" && args.Length == 2 && args[1].Equals("read", StringComparison.OrdinalIgnoreCase))
            return Send(new GizmoControlRequest("telemetry"));
        if (command == "timer" && args.Length == 2 && args[1].Equals("status", StringComparison.OrdinalIgnoreCase))
            return Send(new GizmoControlRequest("timer", TimerTarget: "all", TimerOperation: "status"));
        if (command == "timer" && args.Length == 3)
        {
            string target = args[1].ToLowerInvariant();
            string operation = args[2].ToLowerInvariant();
            if ((target is "global" or "splits" or "all") &&
                (operation is "enable" or "disable" or "clear" or "status"))
                return Send(new GizmoControlRequest("timer", TimerTarget: target, TimerOperation: operation));
        }
        if ((command is "status" or "launch" or "stop") && args.Length == 1)
            return Send(new GizmoControlRequest(command));
        return UsageError();
    }

    private static int Validate(string path)
    {
        GizmoControlConfiguration? configuration = ReadConfiguration(path);
        if (configuration is null) return 2;
        Console.WriteLine("Configuration JSON is valid.");
        Console.WriteLine(JsonSerializer.Serialize(configuration, JsonOptions));
        return 0;
    }

    private static GizmoControlConfiguration? ReadConfiguration(string path)
    {
        try
        {
            string json = File.ReadAllText(path);
            GizmoControlConfiguration? configuration = JsonSerializer.Deserialize<GizmoControlConfiguration>(json, JsonOptions);
            if (configuration is null)
            {
                Console.Error.WriteLine("The configuration file must contain a JSON object.");
                return null;
            }
            return configuration;
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or JsonException or ArgumentException)
        {
            Console.Error.WriteLine($"Could not read configuration: {error.Message}");
            return null;
        }
    }

    private static int Send(GizmoControlRequest request)
    {
        try
        {
            using var pipe = new NamedPipeClientStream(".", GizmoControlProtocol.PipeName, PipeDirection.InOut);
            pipe.Connect(5000);
            using var reader = new StreamReader(pipe, Encoding.UTF8, detectEncodingFromByteOrderMarks: false, leaveOpen: true);
            using var writer = new StreamWriter(pipe, new UTF8Encoding(false), leaveOpen: true) { AutoFlush = true };
            writer.WriteLine(JsonSerializer.Serialize(request, WireJsonOptions));
            string? line = reader.ReadLine();
            if (string.IsNullOrWhiteSpace(line))
            {
                Console.Error.WriteLine("Gizmo closed the control connection without a response.");
                return 1;
            }
            using JsonDocument response = JsonDocument.Parse(line);
            Console.WriteLine(JsonSerializer.Serialize(response.RootElement, JsonOptions));
            return response.RootElement.TryGetProperty("success", out JsonElement success) && success.GetBoolean() ? 0 : 1;
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or TimeoutException or JsonException or InvalidOperationException)
        {
            Console.Error.WriteLine($"Could not control Gizmo: {error.Message}");
            Console.Error.WriteLine("Start Gizmo 86, then run this command again.");
            return 1;
        }
    }

    private static int UsageError()
    {
        PrintUsage();
        return 2;
    }

    private static void PrintUsage()
    {
        Console.WriteLine("Gizmo 86 control:");
        Console.WriteLine("  gizmo86 control status");
        Console.WriteLine("  gizmo86 control validate <settings.json>");
        Console.WriteLine("  gizmo86 control apply <settings.json> [--launch]");
        Console.WriteLine("  gizmo86 control launch");
        Console.WriteLine("  gizmo86 control stop");
        Console.WriteLine("  gizmo86 control message <text> [seconds]");
        Console.WriteLine("  gizmo86 control clear-message");
        Console.WriteLine("  gizmo86 control inventory read");
        Console.WriteLine("  gizmo86 control inventory add <item-id>");
        Console.WriteLine("  gizmo86 control inventory remove <item-id>");
        Console.WriteLine("  gizmo86 control inventory selector <unlock|auto>");
        Console.WriteLine("  gizmo86 control health read");
        Console.WriteLine("  gizmo86 control health watch [seconds]");
        Console.WriteLine("  gizmo86 control health set <current> <maximum>");
        Console.WriteLine("  gizmo86 control telemetry read");
        Console.WriteLine("  gizmo86 control entities read    Read the current level entity IDs without changing the game");
        Console.WriteLine("  gizmo86 control timer status");
        Console.WriteLine("  gizmo86 control timer global <enable|disable|clear|status>");
        Console.WriteLine("  gizmo86 control timer splits <enable|disable|clear|status>");
    }
}
