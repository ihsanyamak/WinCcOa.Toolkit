using System.Xml.Linq;
using WinCcOa.App.ViewModels;
using WinCcOa.Cli;
using WinCcOa.Toolkit.Ctrl;
using WinCcOa.Toolkit.Dpl;
using WinCcOa.Toolkit.Model;
using WinCcOa.Toolkit.Panels;
using WinCcOa.Toolkit.Tia;
using Xunit;

namespace WinCcOa.Toolkit.Tests;

public sealed class WinCcOaToolkitTests
{
    private static string RepoRoot =>
        Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "..", ".."));

    [Fact]
    public void Et200SpCsv_ToS7PlusDpl_GeneratesValidTabDelimitedV4FileWithZeroLintErrors()
    {
        string csv = File.ReadAllText(Path.Combine(RepoRoot, "samples", "s7_1513_et200sp_rio.csv"));
        var model = TiaToWinCcOaConverter.ConvertFromEt200SpCsv(csv, new TiaConversionOptions
        {
            Driver = PlcDriverKind.S7Plus,
            ConnectionName = "_S7Plus_CPU1513",
            DriverNumber = 1
        });

        string dpl = DplWriter.Write(model);
        var lint = DplLinter.ParseAndLint(dpl);

        Assert.False(lint.HasErrors, string.Join(Environment.NewLine, lint.Diagnostics.Select(d => $"{d.Code}: {d.Message}")));
        Assert.Empty(lint.Diagnostics);
        Assert.Equal("V 4", lint.Summary.FormatVersion);
        Assert.Contains("_address.._datatype", dpl);
        Assert.Contains("\t\"S7PLUS\"\t1002", dpl); // Bool transformation
        Assert.Contains("\t\"S7PLUS\"\t1014", dpl); // Real transformation
        Assert.Contains("\"warning.\"", dpl);
        Assert.Contains("\"alert.\"", dpl);
        Assert.DoesNotContain("_alert_class..", dpl);
        Assert.Equal(5, lint.Summary.DatapointTypes.Count);
        Assert.Equal(12, lint.Summary.Datapoints.Count); // 2 RIO stations + 10 channels
        Assert.Equal(12, lint.Summary.PeripheralAddresses.Count);
        Assert.All(lint.Summary.PeripheralAddresses, a => Assert.Equal("S7PLUS", a.DriverIdent));
        Assert.Equal(4, lint.Summary.BinaryAlertCount); // 2 station comm loss + 2 trip/estop alarms
        Assert.Equal(3, lint.Summary.AnalogAlertCount); // level, pressure, fan speed
        Assert.Equal(10, lint.Summary.ArchiveCount);
    }

    [Fact]
    public void Et200SpCsv_ToOpcUaDpl_EmitsOpcUaDriverAndNodeIdReferences()
    {
        string csv = File.ReadAllText(Path.Combine(RepoRoot, "samples", "s7_1513_et200sp_rio.csv"));
        var model = TiaToWinCcOaConverter.ConvertFromEt200SpCsv(csv, new TiaConversionOptions
        {
            Driver = PlcDriverKind.OpcUa,
            ConnectionName = "_OpcUa_CPU1513",
            PollOrSubscriptionGroup = "_Sub500ms",
            DriverNumber = 2
        });

        string dpl = DplWriter.Write(model);
        var lint = DplLinter.ParseAndLint(dpl);

        Assert.False(lint.HasErrors);
        Assert.Empty(lint.Diagnostics);
        Assert.Contains("\t\"OPCUA\"\t750", dpl);
        Assert.All(lint.Summary.PeripheralAddresses, a =>
        {
            Assert.Equal("OPCUA", a.DriverIdent);
            Assert.Contains("ns=3;s=", a.Reference);
        });
    }

    [Fact]
    public void DplLinter_CatchesSpaceDelimitersUndefinedDptDuplicateDpDuplicateRefMissingDistribAndInvertedLimits()
    {
        const string brokenDpl = """
            # ascii dump of database
            V 4
            TypeName
            DPT_DI.DPT_DI	1#1
            	Value	23#2

            DpName	TypeName	ID
            DP_Valid	DPT_DI	1
            DP_Valid	DPT_DI	2
            123Invalid	DPT_Missing	3
            DP_Spaces   DPT_DI   4

            Manager/User	ElementName	TypeName	_address.._type	_address.._reference	_address.._poll_group	_address.._connection	_address.._offset	_address.._subindex	_address.._direction	_address.._internal	_address.._lowlevel	_address.._active	_address.._drv_ident
            ASCII (1)/0	DP_Valid.Value	DPT_DI	16	"PLC1.TagA"	"_Default"	"_S7Plus_1"	0	0	2	0	1	1	"S7PLUS"
            ASCII (1)/0	DP_Other.Value	DPT_DI	16	"PLC1.TagA"	"_Default"	"_S7Plus_1"	0	0	2	0	1	1	"S7PLUS"

            Manager/User	ElementName	TypeName	DetailNr	_alert_hdl.._type	_alert_hdl.._l_limit	_alert_hdl.._u_limit	_alert_hdl.._l_incl	_alert_hdl.._u_incl	_alert_hdl.._ok_range	_alert_hdl.._class	_alert_hdl.._text	_alert_hdl.._active
            ASCII (1)/0	DP_Ana.Val	DPT_AI	0	13						""	""	1
            ASCII (1)/0	DP_Ana.Val	DPT_AI	1	4	90	50	1	0	0	"_alert"	LT:1 LANG:10001 "Bad"	1
            """;

        var report = DplLinter.ParseAndLint(brokenDpl);

        Assert.True(report.HasErrors);
        Assert.Contains(report.Diagnostics, d => d.Code == "OA-DPL-001"); // spaces instead of TAB
        Assert.Contains(report.Diagnostics, d => d.Code == "OA-DPL-002"); // undefined DPT
        Assert.Contains(report.Diagnostics, d => d.Code == "OA-DPL-003"); // duplicate DP
        Assert.Contains(report.Diagnostics, d => d.Code == "OA-DPL-004"); // duplicate S7PLUS reference
        Assert.Contains(report.Diagnostics, d => d.Code == "OA-DPL-005"); // missing _distrib warning
        Assert.Contains(report.Diagnostics, d => d.Code == "OA-DPL-006"); // inverted analog limits (90 >= 50)
        Assert.Contains("OA-DPL-007", report.Diagnostics.Select(d => d.Code)); // invalid leading digit identifier
        Assert.Contains("OA-DPL-008", report.Diagnostics.Select(d => d.Code)); // missing _address.._datatype warning
    }

    [Fact]
    public void DplLinter_CatchesInvalidAlertClassConfigName_AndParsesReorderedHeaders()
    {
        const string badClassAndReordered = """
            # ascii dump of database
            V 4
            TypeName
            DPT_DI.DPT_DI	1#1
            	Value	23#2

            DpName	TypeName	ID
            DP_1	DPT_DI	1

            Manager/User	ElementName	TypeName	_distrib.._type	_distrib.._driver
            ASCII (1)/0	DP_1.Value	DPT_DI	56	\1

            Manager/User	ElementName	TypeName	_address.._drv_ident	_address.._datatype	_address.._reference
            ASCII (1)/0	DP_1.Value	DPT_DI	"S7PLUS"	1002	"Conn.Tag1"

            Manager/User	ElementName	TypeName	DetailNr	_alert_hdl.._type	_alert_hdl.._class	_alert_hdl.._active
            ASCII (1)/0	DP_1.Value	DPT_DI	0	12	"_alert_class.._alert"	1
            """;

        var report = DplLinter.ParseAndLint(badClassAndReordered);
        Assert.Contains(report.Diagnostics, d => d.Code == "OA-DPL-009");
        Assert.DoesNotContain(report.Diagnostics, d => d.Code == "OA-DPL-008");
        Assert.Single(report.Summary.PeripheralAddresses);
        Assert.Equal("Conn.Tag1", report.Summary.PeripheralAddresses[0].Reference);
    }

    [Fact]
    public void TiaTagTableXml_And_SclDataBlock_ConvertCleanlyToDplAndCtrl()
    {
        const string tiaXml = """
            <?xml version="1.0" encoding="utf-8"?>
            <Tagtable name="ET200SP_IO">
              <Tag type="Bool" addr="%I0.0" remark="Conveyor Running">I_Conv01_Run</Tag>
              <Tag type="Bool" addr="%I0.1" remark="Conveyor Fault">I_Conv01_Fault</Tag>
              <Tag type="Bool" addr="%Q0.0" remark="Conveyor Cmd">Q_Conv01_Cmd</Tag>
              <Tag type="Real" addr="%IW64" remark="Motor Current">AI_Conv01_Amps</Tag>
            </Tagtable>
            """;

        var fromXml = TiaToWinCcOaConverter.ConvertFromTiaTagTableXml(tiaXml);
        Assert.False(DplLinter.ParseAndLint(DplWriter.Write(fromXml)).HasErrors);
        Assert.Equal(4, fromXml.RioChannels.Count);

        const string sclDb = """
            DATA_BLOCK "DB_PlantIO"
            VAR
                Pump01_RunFb : Bool; // Pump feedback
                Pump01_Fault : Bool; // Overload trip
                Pump01_Cmd : Bool; // Start command
                Tank01_Temp : Real; // Tank temperature C
            END_VAR
            BEGIN
            END_DATA_BLOCK
            """;

        var fromDb = TiaToWinCcOaConverter.ConvertFromSclDataBlock(sclDb, new TiaConversionOptions { Driver = PlcDriverKind.OpcUa });
        string ctrl = CtrlProvisioningGenerator.Generate(fromDb);

        Assert.False(DplLinter.ParseAndLint(DplWriter.Write(fromDb)).HasErrors);
        Assert.Contains("dpTypeCreate(xxdepes, xxdepei);", ctrl);
        Assert.Contains("DPCONFIG_PERIPH_ADDR_MAIN", ctrl);
        Assert.Contains("\"OPCUA\"", ctrl);
        Assert.Contains("ns=3;s=\\\"DB_PlantIO\\\".\\\"Tank01_Temp\\\"", ctrl);
    }

    [Fact]
    public void RioPanelGenerator_And_CliEndToEnd_EmitValidWinCcOaXmlPanelsAndChecklists()
    {
        string sampleCsv = Path.Combine(RepoRoot, "samples", "s7_1513_et200sp_rio.csv");
        string tempOut = Path.Combine(Path.GetTempPath(), $"winccoa_test_{Guid.NewGuid():N}");
        try
        {
            using var stdout = new StringWriter();
            using var stderr = new StringWriter();
            int code = CliRunner.Run(["convert", sampleCsv, "--driver", "s7plus", "--out", tempOut], stdout, stderr);

            Assert.Equal(0, code);
            Assert.Empty(stderr.ToString());
            Assert.True(File.Exists(Path.Combine(tempOut, "project_import.dpl")));
            Assert.True(File.Exists(Path.Combine(tempOut, "provision.ctl")));
            Assert.True(File.Exists(Path.Combine(tempOut, "commissioning_checklist.csv")));
            Assert.True(File.Exists(Path.Combine(tempOut, "commissioning_checklist.md")));

            string rio1PanelPath = Path.Combine(tempOut, "panels", "RIO_RIO_01.xml");
            Assert.True(File.Exists(rio1PanelPath));

            var panelDoc = XDocument.Load(rio1PanelPath);
            Assert.Equal("panel", panelDoc.Root?.Name.LocalName);
            Assert.Equal("14", panelDoc.Root?.Attribute("version")?.Value);
            Assert.Contains(panelDoc.Descendants("shape"), s => s.Attribute("shapeType")?.Value == "PUSH_BUTTON");
            Assert.Contains(panelDoc.Descendants("shape"), s => s.Attribute("shapeType")?.Value == "ELLIPSE");
            Assert.Contains("ChildPanelOnCentral", File.ReadAllText(rio1PanelPath));

            using var lintOut = new StringWriter();
            using var lintErr = new StringWriter();
            int lintCode = CliRunner.Run(["lint", Path.Combine(tempOut, "project_import.dpl")], lintOut, lintErr);
            Assert.Equal(0, lintCode);
            Assert.Contains("0 errors", lintOut.ToString());
        }
        finally
        {
            if (Directory.Exists(tempOut))
                Directory.Delete(tempOut, recursive: true);
        }
    }

    [Fact]
    public void RioPanelGenerator_UsesDpConnectUserData_AndSeparatesDqToggleFromAqSetpoint()
    {
        string csv = File.ReadAllText(Path.Combine(RepoRoot, "samples", "s7_1513_et200sp_rio.csv"));
        var model = TiaToWinCcOaConverter.ConvertFromEt200SpCsv(csv);

        var rio2Channels = model.RioChannels.Where(c => c.StationName == "RIO_02").ToList();
        string xml = RioPanelAndChecklistGenerator.GenerateStationPanelXml("RIO_02", rio2Channels);

        Assert.Contains("void cb_diState(anytype userData, string dpe, bool val)", xml);
        Assert.Contains("void cb_aiValue(anytype userData, string dpe, float val)", xml);
        Assert.Contains("dpConnectUserData(\"cb_diState\"", xml);
        Assert.Contains("dpConnectUserData(\"cb_aiValue\", makeMapping(", xml);
        Assert.Contains("Toggle DQ", xml);
        Assert.Contains("Set AQ", xml);
        Assert.Contains("setAnalogOutput(", xml);
        Assert.DoesNotContain("toggleDigitalOutput(\"RIO_02_AQ_Fan02_SpeedSp", xml);
        Assert.Contains("name=\"Geometry\">1 0 0 1 0 0</prop>", xml);
        Assert.Contains("name=\"X-Radius\"", xml);
        Assert.Contains("name=\"Y-Radius\"", xml);
        Assert.DoesNotContain("name=\"XRadius\"", xml);
        Assert.Contains("$trendPanel", xml);
        Assert.Contains("$alarmPanel", xml);
        Assert.Contains("name=\"Font\"><prop name=\"en_US.utf8\">", xml.Replace("\r", "").Replace("\n", "").Replace("  ", ""));
    }

    [Fact]
    public void CtrlProvisioningGenerator_ConfiguresFullAnalogAlertRangesAndLimits()
    {
        string csv = File.ReadAllText(Path.Combine(RepoRoot, "samples", "s7_1513_et200sp_rio.csv"));
        var model = TiaToWinCcOaConverter.ConvertFromEt200SpCsv(csv);

        string ctrl = CtrlProvisioningGenerator.Generate(model);

        Assert.Contains("DPCONFIG_ALERT_NONBINARYSIGNAL", ctrl);
        Assert.Contains("DPDETAIL_RANGETYPE_MINMAX", ctrl);
        Assert.Contains(":_address.._datatype\", 1002,", ctrl);
        Assert.Contains(":_address.._datatype\", 1014,", ctrl);
        Assert.Contains("\"warning.\"", ctrl);
        Assert.Contains("\"alert.\"", ctrl);
        Assert.DoesNotContain("_alert_class..", ctrl);
        Assert.Contains("RIO_01_AI_Tank01_Level.Meas.Value:_alert_hdl.1._u_limit\", 10,", ctrl);
        Assert.Contains("RIO_01_AI_Tank01_Level.Meas.Value:_alert_hdl.3._ok_range\", TRUE,", ctrl);
        Assert.Contains("RIO_01_AI_Tank01_Level.Meas.Value:_alert_hdl.5._l_limit\", 95,", ctrl);
        Assert.Contains("dpSetWait(\"RIO_01_AI_Tank01_Level.Meas.Value:_alert_hdl.._active\", TRUE);", ctrl);
    }

    [Fact]
    public void SclDataBlock_NestedStructsAndTiaAttributes_ParseAllFieldsWithoutDroppingTrailingVariables()
    {
        string scl = File.ReadAllText(Path.Combine(RepoRoot, "samples", "db_plant_io.db"));
        var channels = TiaToWinCcOaConverter.ParseSclDataBlock(scl, out string dbName);

        Assert.Equal("DB_PlantIO", dbName);
        Assert.Equal(8, channels.Count);
        Assert.Contains(channels, c => c.TagName == "Pump01_RunFb" && c.SymbolicPathOverride == "Pump01.RunFb");
        Assert.Contains(channels, c => c.TagName == "Pump01_Cmd" && c.ModuleType == "DQ");
        Assert.Contains(channels, c => c.TagName == "Valve01_Cmd" && c.SymbolicPathOverride == "Valve01.Cmd");
        Assert.Contains(channels, c => c.TagName == "Tank01_Level" && c.ModuleType == "AI");
        Assert.Contains(channels, c => c.TagName == "Fan01_SpeedSet" && c.ModuleType == "AQ");

        var s7Model = TiaToWinCcOaConverter.ConvertFromSclDataBlock(scl, new TiaConversionOptions { Driver = PlcDriverKind.S7Plus });
        Assert.Contains(s7Model.Addresses, a => a.Reference.EndsWith(".DB_PlantIO.Pump01.RunFb", StringComparison.Ordinal));
        Assert.False(DplLinter.ParseAndLint(DplWriter.Write(s7Model)).HasErrors);

        var opcModel = TiaToWinCcOaConverter.ConvertFromSclDataBlock(scl, new TiaConversionOptions { Driver = PlcDriverKind.OpcUa });
        Assert.Contains(opcModel.Addresses, a => a.Reference.Contains("ns=3;s=\"DB_PlantIO\".\"Pump01\".\"RunFb\"", StringComparison.Ordinal));
        Assert.False(DplLinter.ParseAndLint(DplWriter.Write(opcModel)).HasErrors);
    }

    [Fact]
    public void Et200SpCsv_RoundTripParseExportAndRebuild_PreservesAllFieldsAndQuotedDelimiters()
    {
        var input = new List<RioChannelInput>
        {
            new("RIO_01", 1, "DI_16x24VDC", 0, "I_Pump_Run", "%I0.0", "Bool", null, null, null, null, null, false, true, "Pump 01; Main Feedback"),
            new("RIO_01", 3, "AI_8xI", 0, "AI_Temp", "%IW64", "Real", "C", 5.5, 15.0, 80.5, 95.0, false, true, "Boiler \"A\" Temp")
        };

        string csv = TiaToWinCcOaConverter.ExportToEt200SpCsv(input);
        var reparsed = TiaToWinCcOaConverter.ParseEt200SpCsv(csv);

        Assert.Equal(2, reparsed.Count);
        Assert.Equal("Pump 01; Main Feedback", reparsed[0].Description);
        Assert.Equal("Boiler \"A\" Temp", reparsed[1].Description);
        Assert.Equal(5.5, reparsed[1].AlarmLL);
        Assert.Equal(95.0, reparsed[1].AlarmHH);

        var model = TiaToWinCcOaConverter.BuildProjectModel(reparsed);
        Assert.False(DplLinter.ParseAndLint(DplWriter.Write(model)).HasErrors);
    }

    [Fact]
    public void DplLinter_FixSpaceDelimiters_RepairsError14LinesWithoutBreakingQuotedStrings()
    {
        const string broken = """
            # ascii dump of database
            V 4
            TypeName
            DPT_DI.DPT_DI	1#1
            	Value	23#2

            DpName	TypeName	ID
            DP_Valid	DPT_DI	1
            DP_Spaces   DPT_DI   2

            Manager/User	ElementName	TypeName	_distrib.._type	_distrib.._driver
            ASCII (1)/0   DP_Spaces.Value   DPT_DI   56   \1
            """;

        var before = DplLinter.ParseAndLint(broken);
        Assert.Contains(before.Diagnostics, d => d.Code == "OA-DPL-001");

        var (fixedDpl, fixedCount) = DplLinter.FixSpaceDelimiters(broken);
        Assert.Equal(2, fixedCount);
        Assert.Contains("ASCII (1)/0\tDP_Spaces.Value\tDPT_DI\t56\t\\1", fixedDpl);

        var after = DplLinter.ParseAndLint(fixedDpl);
        Assert.DoesNotContain(after.Diagnostics, d => d.Code == "OA-DPL-001");
        Assert.False(after.HasErrors);
    }

    [Fact]
    public void MainWindowViewModel_Workflow_SwitchesDriversEditsChannelsLintsAndExportsBundle()
    {
        var vm = new MainWindowViewModel();
        Assert.Equal(10, vm.AllChannels.Count);
        Assert.Equal(0, vm.LintErrorCount);
        Assert.Contains("S7Plus", vm.SummaryCountsText);

        // Switch S7Plus -> OPC UA
        vm.SelectedDriver = PlcDriverKind.OpcUa;
        Assert.Equal("_OpcUa_CPU1513", vm.ConnectionName);
        Assert.All(vm.AllChannels, c => Assert.Contains("ns=3;s=", c.ComputedDriverReference));

        // Add & edit channel
        vm.AddChannelCommand.Execute(null);
        Assert.Equal(11, vm.AllChannels.Count);
        Assert.NotNull(vm.SelectedChannel);
        vm.SelectedChannel!.TagName = "I_Custom_Sensor";
        Assert.Contains("I_Custom_Sensor", vm.GeneratedArtifacts.First(a => a.Key == "project_import.dpl").Content);

        // Load SCL sample and verify DB prefix propagation
        vm.LoadBuiltInSclSampleCommand.Execute(null);
        Assert.Equal("DB_PlantIO", vm.SymbolicDbPrefix);
        Assert.Equal(8, vm.AllChannels.Count);

        // Linter broken sample -> fix space delimiters
        vm.LoadBrokenSampleDplCommand.Execute(null);
        Assert.True(vm.LintErrorCount > 0);
        Assert.Contains(vm.LintDiagnostics, d => d.Code == "OA-DPL-001");
        vm.FixSpaceDelimitersCommand.Execute(null);
        Assert.DoesNotContain(vm.LintDiagnostics, d => d.Code == "OA-DPL-001");

        // Export bundle to temp folder
        string tempOut = Path.Combine(Path.GetTempPath(), $"winccoa_app_test_{Guid.NewGuid():N}");
        try
        {
            int count = vm.ExportBundle(tempOut);
            Assert.True(count >= 5);
            Assert.True(File.Exists(Path.Combine(tempOut, "project_import.dpl")));
            Assert.True(File.Exists(Path.Combine(tempOut, "provision.ctl")));
            Assert.True(File.Exists(Path.Combine(tempOut, "commissioning_checklist.csv")));
            Assert.True(File.Exists(Path.Combine(tempOut, "commissioning_checklist.md")));
            Assert.False(DplLinter.ParseAndLint(File.ReadAllText(Path.Combine(tempOut, "project_import.dpl"))).HasErrors);
        }
        finally
        {
            if (Directory.Exists(tempOut))
                Directory.Delete(tempOut, recursive: true);
        }
    }
}
