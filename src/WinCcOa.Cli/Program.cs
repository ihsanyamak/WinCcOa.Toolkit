using WinCcOa.Toolkit.Ctrl;
using WinCcOa.Toolkit.Dpl;
using WinCcOa.Toolkit.Model;
using WinCcOa.Toolkit.Panels;
using WinCcOa.Toolkit.Tia;

namespace WinCcOa.Cli;

public static class Program
{
    public static int Main(string[] args) => CliRunner.Run(args, Console.Out, Console.Error);
}

public static class CliRunner
{
    public static int Run(string[] args, TextWriter stdout, TextWriter stderr)
    {
        if (args.Length == 0 || args[0] is "-h" or "--help" or "help")
        {
            PrintUsage(stdout);
            return 0;
        }

        try
        {
            string cmd = args[0].ToLowerInvariant();
            string[] rest = args.Skip(1).ToArray();

            return cmd switch
            {
                "convert" => RunConvert(rest, stdout, stderr),
                "lint" => RunLint(rest, stdout, stderr),
                "inspect" => RunInspect(rest, stdout, stderr),
                _ => UnknownCommand(cmd, stderr)
            };
        }
        catch (Exception ex)
        {
            stderr.WriteLine($"Error: {ex.Message}");
            return 1;
        }
    }

    private static int RunConvert(string[] args, TextWriter stdout, TextWriter stderr)
    {
        if (args.Length < 1)
        {
            stderr.WriteLine("Usage: winccoa convert <et200sp.csv|tia-tags.xml|block.db> --out <dir> [--driver s7plus|opcua] [--connection <name>] [--drv-num <1>] [--plc <CPU_1513_1_PN>]");
            return 1;
        }

        string inputPath = args[0];
        string outDir = Path.Combine(Directory.GetCurrentDirectory(), "winccoa-out");
        var options = new TiaConversionOptions();

        for (int i = 1; i < args.Length; i++)
        {
            switch (args[i])
            {
                case "--out" when i + 1 < args.Length:
                    outDir = args[++i];
                    break;
                case "--driver" when i + 1 < args.Length:
                    string drv = args[++i].ToLowerInvariant();
                    options.Driver = drv switch
                    {
                        "s7plus" or "s7+" => PlcDriverKind.S7Plus,
                        "opcua" or "opc-ua" => PlcDriverKind.OpcUa,
                        _ => throw new ArgumentException($"Unsupported driver '{drv}'. Use 's7plus' or 'opcua'.")
                    };
                    if (options.Driver == PlcDriverKind.OpcUa && options.ConnectionName == "_S7PlusConnection_1")
                    {
                        options.ConnectionName = "_OpcUaServer_S7_1500";
                        options.PollOrSubscriptionGroup = "_OpcUaSub_500ms";
                    }
                    break;
                case "--connection" when i + 1 < args.Length:
                    options.ConnectionName = args[++i];
                    break;
                case "--drv-num" when i + 1 < args.Length:
                    options.DriverNumber = int.Parse(args[++i]);
                    break;
                case "--plc" when i + 1 < args.Length:
                    options.PlcName = args[++i];
                    break;
                case "--project" when i + 1 < args.Length:
                    options.ProjectName = args[++i];
                    break;
                default:
                    stderr.WriteLine($"Unknown option: {args[i]}");
                    return 1;
            }
        }

        string content = File.ReadAllText(inputPath);
        string ext = Path.GetExtension(inputPath).ToLowerInvariant();

        WinCcOaProjectModel model = ext switch
        {
            ".xml" => TiaToWinCcOaConverter.ConvertFromTiaTagTableXml(content, options),
            ".db" or ".scl" => TiaToWinCcOaConverter.ConvertFromSclDataBlock(content, options),
            _ => TiaToWinCcOaConverter.ConvertFromEt200SpCsv(content, options)
        };

        Directory.CreateDirectory(outDir);
        string panelsDir = Path.Combine(outDir, "panels");
        Directory.CreateDirectory(panelsDir);

        string dpl = DplWriter.Write(model);
        string dplPath = Path.Combine(outDir, "project_import.dpl");
        File.WriteAllText(dplPath, dpl);

        var lint = DplLinter.ParseAndLint(dpl);

        string ctrl = CtrlProvisioningGenerator.Generate(model);
        File.WriteAllText(Path.Combine(outDir, "provision.ctl"), ctrl);

        File.WriteAllText(Path.Combine(outDir, "commissioning_checklist.csv"), RioPanelAndChecklistGenerator.GenerateCommissioningChecklistCsv(model));
        File.WriteAllText(Path.Combine(outDir, "commissioning_checklist.md"), RioPanelAndChecklistGenerator.GenerateCommissioningChecklistMarkdown(model));

        int panelCount = 0;
        foreach (var stationGroup in model.RioChannels.GroupBy(c => c.StationName, StringComparer.OrdinalIgnoreCase))
        {
            string panelXml = RioPanelAndChecklistGenerator.GenerateStationPanelXml(stationGroup.Key, stationGroup.ToList());
            File.WriteAllText(Path.Combine(panelsDir, $"RIO_{stationGroup.Key}.xml"), panelXml);
            panelCount++;
        }

        stdout.WriteLine($"WinCC OA engineering bundle generated in: {outDir}");
        stdout.WriteLine($"  Driver      : {model.Driver} (Connection={model.ConnectionName}, Driver #{model.DriverNumber})");
        stdout.WriteLine($"  DPTs / DPs  : {model.DatapointTypes.Count} DPTs, {model.Datapoints.Count} DPs");
        stdout.WriteLine($"  Addresses   : {model.Addresses.Count} peripheral bindings");
        stdout.WriteLine($"  Alarms      : {model.BinaryAlerts.Count} binary, {model.AnalogAlerts.Count} analog");
        stdout.WriteLine($"  Archives    : {model.Archives.Count} trend archive configs");
        stdout.WriteLine($"  RIO Panels  : {panelCount} native WinCC OA XML panels");
        stdout.WriteLine($"  DPL Lint    : {lint.ErrorCount} errors, {lint.WarningCount} warnings");

        return lint.HasErrors ? 2 : 0;
    }

    private static int RunLint(string[] args, TextWriter stdout, TextWriter stderr)
    {
        if (args.Length < 1)
        {
            stderr.WriteLine("Usage: winccoa lint <file.dpl>");
            return 1;
        }

        string content = File.ReadAllText(args[0]);
        var report = DplLinter.ParseAndLint(content);

        stdout.WriteLine($"DPL Lint ({report.Summary.FormatVersion ?? "unknown version"}): {report.Summary.DatapointTypes.Count} DPTs, {report.Summary.Datapoints.Count} DPs, {report.Summary.PeripheralAddresses.Count} addresses -> {report.ErrorCount} errors, {report.WarningCount} warnings");
        foreach (var d in report.Diagnostics)
            stdout.WriteLine($"  [Line {d.LineNumber}] [{d.Severity}] {d.Code}: {d.Message}");

        return report.HasErrors ? 2 : 0;
    }

    private static int RunInspect(string[] args, TextWriter stdout, TextWriter stderr)
    {
        if (args.Length < 1)
        {
            stderr.WriteLine("Usage: winccoa inspect <file.dpl>");
            return 1;
        }

        string content = File.ReadAllText(args[0]);
        var report = DplLinter.ParseAndLint(content);
        var s = report.Summary;

        stdout.WriteLine($"Format Version : {s.FormatVersion ?? "(missing)"}");
        stdout.WriteLine($"DPTs           : {s.DatapointTypes.Count} ({string.Join(", ", s.DatapointTypes)})");
        stdout.WriteLine($"Datapoints     : {s.Datapoints.Count}");
        stdout.WriteLine($"Distributions  : {s.DistributionBindings.Count}");
        stdout.WriteLine($"Addresses      : {s.PeripheralAddresses.Count}");
        stdout.WriteLine($"Alerts         : {s.BinaryAlertCount} binary, {s.AnalogAlertCount} analog");
        stdout.WriteLine($"Archives       : {s.ArchiveCount}");
        stdout.WriteLine($"Diagnostics    : {report.ErrorCount} errors, {report.WarningCount} warnings");
        return 0;
    }

    private static int UnknownCommand(string cmd, TextWriter stderr)
    {
        stderr.WriteLine($"Unknown command '{cmd}'. Run 'winccoa --help' for usage.");
        return 1;
    }

    private static void PrintUsage(TextWriter stdout)
    {
        stdout.WriteLine("winccoa — SIMATIC WinCC OA Mass Engineering & TIA S7-1500 / ET 200SP CLI");
        stdout.WriteLine();
        stdout.WriteLine("Commands:");
        stdout.WriteLine("  convert <et200sp.csv|tia-tags.xml|block.db> --out <dir> [--driver s7plus|opcua]  Generate .dpl, provision.ctl, RIO XML panels & checklists");
        stdout.WriteLine("  lint <file.dpl>                                                                   Validate WinCC OA V4 .dpl (TABs, DPTs, S7Plus/OPC UA refs, alarms)");
        stdout.WriteLine("  inspect <file.dpl>                                                                Summarize DPTs, DPs, addresses, alarms, and archives");
    }
}
