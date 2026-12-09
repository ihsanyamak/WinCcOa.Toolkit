using System.Xml.Linq;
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
        Assert.Equal("V 4", lint.Summary.FormatVersion);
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
        Assert.Contains(report.Diagnostics, d => d.Code == "OA-DPL-007"); // invalid leading digit identifier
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
}
