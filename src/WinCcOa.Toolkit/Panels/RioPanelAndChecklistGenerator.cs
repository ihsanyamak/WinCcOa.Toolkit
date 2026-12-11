using System.Text;
using System.Xml.Linq;
using WinCcOa.Toolkit.Model;

namespace WinCcOa.Toolkit.Panels;

/// <summary>
/// Generates native editable SIMATIC WinCC OA XML panels (<c>&lt;panel version="14"&gt;</c>)
/// for ET 200SP PROFINET Remote I/O monitoring &amp; manual DQ control (with <c>dpConnect</c>,
/// <c>dpSet</c>, and <c>ChildPanelOnCentral</c> Trend/Alarm launchers), plus field commissioning
/// I/O Loop-Check checklists in CSV and Markdown.
/// </summary>
public static class RioPanelAndChecklistGenerator
{
    public static string GenerateStationPanelXml(string stationName, IReadOnlyList<RioChannelRecord> channels)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(stationName);
        ArgumentNullException.ThrowIfNull(channels);

        const int rowHeight = 32;
        const int headerHeight = 68;
        int panelWidth = 920;
        int panelHeight = Math.Max(220, headerHeight + (channels.Count * rowHeight) + 32);

        var scopeLib = new StringBuilder();
        scopeLib.AppendLine($"// WinCcOa.Toolkit — ET 200SP RIO Diagnostics & Control Panel: {stationName}");
        scopeLib.AppendLine("void cb_diState(anytype userData, string dpe, bool val)");
        scopeLib.AppendLine("{");
        scopeLib.AppendLine("  string ledShape = (string)userData;");
        scopeLib.AppendLine("  setValue(ledShape, \"backCol\", val ? \"{38,168,76}\" : \"{152,162,173}\");");
        scopeLib.AppendLine("}");
        scopeLib.AppendLine();
        scopeLib.AppendLine("void cb_aiValue(anytype userData, string dpe, float val)");
        scopeLib.AppendLine("{");
        scopeLib.AppendLine("  mapping meta = (mapping)userData;");
        scopeLib.AppendLine("  string txtShape = (string)meta[\"shape\"];");
        scopeLib.AppendLine("  string unit = (string)meta[\"unit\"];");
        scopeLib.AppendLine("  string formatted = unit != \"\" ? sprintf(\"%.2f %s\", val, unit) : sprintf(\"%.2f\", val);");
        scopeLib.AppendLine("  setValue(txtShape, \"text\", formatted);");
        scopeLib.AppendLine("}");
        scopeLib.AppendLine();
        scopeLib.AppendLine("void openChannelTrend(string dpe)");
        scopeLib.AppendLine("{");
        scopeLib.AppendLine("  string trendPnl = isDollarDefined(\"$trendPanel\") && getDollarValue(\"$trendPanel\") != \"\" ? getDollarValue(\"$trendPanel\") : \"vision/graphicalFrame/trend.pnl\";");
        scopeLib.AppendLine("  ChildPanelOnCentral(trendPnl, \"Trend: \" + dpe, makeDynString(\"$dpe:\" + dpe));");
        scopeLib.AppendLine("}");
        scopeLib.AppendLine();
        scopeLib.AppendLine("void openStationAlarms(string filter)");
        scopeLib.AppendLine("{");
        scopeLib.AppendLine("  string alarmPnl = isDollarDefined(\"$alarmPanel\") && getDollarValue(\"$alarmPanel\") != \"\" ? getDollarValue(\"$alarmPanel\") : \"vision/aes/AEScreen.pnl\";");
        scopeLib.AppendLine("  ChildPanelOnCentral(alarmPnl, \"Alarms: \" + filter, makeDynString(\"$filter:\" + filter));");
        scopeLib.AppendLine("}");
        scopeLib.AppendLine();
        scopeLib.AppendLine("void toggleDigitalOutput(string cmdDpe)");
        scopeLib.AppendLine("{");
        scopeLib.AppendLine("  bool cur = FALSE;");
        scopeLib.AppendLine("  dpGet(cmdDpe, cur);");
        scopeLib.AppendLine("  dpSet(cmdDpe, !cur);");
        scopeLib.AppendLine("}");
        scopeLib.AppendLine();
        scopeLib.AppendLine("void setAnalogOutput(string cmdDpe, string label, string unit)");
        scopeLib.AppendLine("{");
        scopeLib.AppendLine("  float cur = 0.0;");
        scopeLib.AppendLine("  dpGet(cmdDpe, cur);");
        scopeLib.AppendLine("  dyn_float df;");
        scopeLib.AppendLine("  dyn_string ds;");
        scopeLib.AppendLine("  string prompt = unit != \"\" ? (label + \" (\" + unit + \")\") : label;");
        scopeLib.AppendLine("  ChildPanelOnCentralModalReturn(\"vision/MessageInput.pnl\", \"Setpoint: \" + label, makeDynString(\"$1:\" + prompt, \"$2:\" + sprintf(\"%.2f\", cur)), df, ds);");
        scopeLib.AppendLine("  if (dynlen(ds) > 0 && ds[1] != \"\")");
        scopeLib.AppendLine("    dpSet(cmdDpe, (float)ds[1]);");
        scopeLib.AppendLine("}");

        var initScript = new StringBuilder();
        initScript.AppendLine("main()");
        initScript.AppendLine("{");
        initScript.AppendLine($"  string st = isDollarDefined(\"$station\") ? getDollarValue(\"$station\") : \"{Escape(stationName)}\";");
        initScript.AppendLine("  setValue(\"HDR_TITLE\", \"text\", \"ET 200SP RIO Diagnostics & Control — \" + st);");

        var shapes = new XElement("shapes");
        int serialId = 1;

        // Header banner
        shapes.Add(MakeRect($"HDR_BG", serialId++, 0, 0, panelWidth, 52, "{30,37,45}", "{45,55,66}"));
        shapes.Add(MakeText($"HDR_TITLE", serialId++, 16, 16, $"ET 200SP RIO Diagnostics & Control — {stationName}", "{241,244,248}", 14, true));
        shapes.Add(MakeButton($"BTN_ALARMS", serialId++, panelWidth - 150, 12, 134, 28, "Station Alarms",
            $"main()\n{{\n  string st = isDollarDefined(\"$station\") ? getDollarValue(\"$station\") : \"{Escape(stationName)}\";\n  openStationAlarms(st + \"*\");\n}}"));

        for (int i = 0; i < channels.Count; i++)
        {
            var ch = channels[i];
            int y = headerHeight + (i * rowHeight);
            string rowBg = i % 2 == 0 ? "{244,246,248}" : "{234,238,242}";

            shapes.Add(MakeRect($"ROW_BG_{i}", serialId++, 10, y, panelWidth - 20, rowHeight - 2, rowBg, "{210,216,222}"));
            shapes.Add(MakeText($"TXT_SLOT_{i}", serialId++, 18, y + 7, $"S{ch.Slot}.CH{ch.Channel:D2} [{ch.ModuleType}]", "{34,38,43}", 10, true));
            shapes.Add(MakeText($"TXT_ADDR_{i}", serialId++, 145, y + 7, ch.PlcAddress, "{70,80,92}", 10, false));
            shapes.Add(MakeText($"TXT_DESC_{i}", serialId++, 245, y + 7, $"{ch.TagName} — {ch.Description}", "{20,24,29}", 10, false));

            bool isAnalog = ch.DpTypeName is "DPT_ET200SP_AI" or "DPT_ET200SP_AQ";
            if (isAnalog)
            {
                string valShape = $"VAL_AI_{i}";
                string unitEsc = Escape(ch.Unit ?? "");
                shapes.Add(MakeText(valShape, serialId++, 610, y + 7, $"0.00 {ch.Unit ?? ""}".Trim(), "{15,82,140}", 10, true));
                initScript.AppendLine($"  dpConnectUserData(\"cb_aiValue\", makeMapping(\"shape\", \"{valShape}\", \"unit\", \"{unitEsc}\"), TRUE, \"{Escape(ch.ValueDpe)}\");");
            }
            else
            {
                string ledShape = $"LED_IO_{i}";
                shapes.Add(MakeEllipse(ledShape, serialId++, 625, y + 14, 9, 9, "{152,162,173}", "{34,38,43}"));
                initScript.AppendLine($"  dpConnectUserData(\"cb_diState\", \"{ledShape}\", TRUE, \"{Escape(ch.ValueDpe)}\");");
            }

            if (!string.IsNullOrWhiteSpace(ch.CommandDpe))
            {
                if (ch.DpTypeName == "DPT_ET200SP_AQ")
                {
                    shapes.Add(MakeButton($"BTN_CMD_{i}", serialId++, 710, y + 3, 92, 24, "Set AQ",
                        $"main()\n{{\n  setAnalogOutput(\"{Escape(ch.CommandDpe)}\", \"{Escape(ch.TagName)}\", \"{Escape(ch.Unit ?? "")}\");\n}}"));
                }
                else
                {
                    shapes.Add(MakeButton($"BTN_CMD_{i}", serialId++, 710, y + 3, 92, 24, "Toggle DQ",
                        $"main()\n{{\n  toggleDigitalOutput(\"{Escape(ch.CommandDpe)}\");\n}}"));
                }
            }

            if (ch.ArchiveEnabled)
            {
                shapes.Add(MakeButton($"BTN_TREND_{i}", serialId++, 812, y + 3, 86, 24, "Trend",
                    $"main()\n{{\n  openChannelTrend(\"{Escape(ch.ValueDpe)}\");\n}}"));
            }
        }

        initScript.AppendLine("}");

        var panel = new XElement("panel",
            new XAttribute("version", "14"),
            new XElement("properties",
                new XElement("prop", new XAttribute("name", "Name"),
                    new XElement("prop", new XAttribute("name", "en_US.utf8"), $"RIO_{stationName}")),
                new XElement("prop", new XAttribute("name", "Size"), $"{panelWidth} {panelHeight}"),
                new XElement("prop", new XAttribute("name", "BackColor"), "_3DFace"),
                new XElement("prop", new XAttribute("name", "RefPoint"), "0 0"),
                new XElement("prop", new XAttribute("name", "DPI"), "96"),
                new XElement("prop", new XAttribute("name", "layoutType"), "None")),
            new XElement("events",
                new XElement("script", new XAttribute("name", "ScopeLib"), new XAttribute("isEscaped", "1"), new XCData(scopeLib.ToString())),
                new XElement("script", new XAttribute("name", "Initialize"), new XAttribute("isEscaped", "1"), new XCData(initScript.ToString()))),
            new XElement("layers",
                new XElement("layer", new XAttribute("layerId", "0"),
                    new XElement("prop", new XAttribute("name", "Visible"), "True"),
                    new XElement("prop", new XAttribute("name", "Name"), "Layer1"))),
            shapes);

        var doc = new XDocument(new XDeclaration("1.0", "UTF-8", null), panel);
        return doc.Declaration + Environment.NewLine + doc;
    }

    public static string GenerateCommissioningChecklistCsv(WinCcOaProjectModel model)
    {
        var sb = new StringBuilder();
        sb.AppendLine("Station;Slot;Module;Channel;TagName;PlcAddress;WinCcOaDpe;DriverReference;AlarmConfigured;TrendArchived;LoopCheckStatus;VerifiedBy;Notes");
        foreach (var ch in model.RioChannels.OrderBy(c => c.StationName).ThenBy(c => c.Slot).ThenBy(c => c.Channel))
        {
            bool hasAlarm = ch.BinaryAlarmOnTrue || ch.AlarmLL.HasValue || ch.AlarmL.HasValue || ch.AlarmH.HasValue || ch.AlarmHH.HasValue;
            sb.AppendLine($"{ch.StationName};{ch.Slot};{ch.ModuleType};{ch.Channel};{ch.TagName};{ch.PlcAddress};{ch.ValueDpe};{ch.DriverReference};{(hasAlarm ? "Yes" : "No")};{(ch.ArchiveEnabled ? "Yes" : "No")};PENDING;;");
        }
        return sb.ToString();
    }

    public static string GenerateCommissioningChecklistMarkdown(WinCcOaProjectModel model)
    {
        var sb = new StringBuilder();
        sb.AppendLine($"# Field I/O Commissioning Checklist — {model.ProjectName} ({model.PlcName})");
        sb.AppendLine();
        sb.AppendLine($"- **Driver:** `{model.Driver}` (`{model.ConnectionName}`, Driver #{model.DriverNumber})");
        sb.AppendLine($"- **Total Channels:** {model.RioChannels.Count}");
        sb.AppendLine();
        sb.AppendLine("| Station | Slot.Ch | Module | PLC Addr | WinCC OA DPE | Driver Reference | Alarm | Trend | Result |");
        sb.AppendLine("| :--- | :--- | :--- | :--- | :--- | :--- | :---: | :---: | :---: |");
        foreach (var ch in model.RioChannels.OrderBy(c => c.StationName).ThenBy(c => c.Slot).ThenBy(c => c.Channel))
        {
            bool hasAlarm = ch.BinaryAlarmOnTrue || ch.AlarmLL.HasValue || ch.AlarmL.HasValue || ch.AlarmH.HasValue || ch.AlarmHH.HasValue;
            sb.AppendLine($"| {ch.StationName} | S{ch.Slot}.CH{ch.Channel:D2} | `{ch.ModuleType}` | `{ch.PlcAddress}` | `{ch.ValueDpe}` | `{ch.DriverReference}` | {(hasAlarm ? "Yes" : "-")} | {(ch.ArchiveEnabled ? "Yes" : "-")} | [ ] |");
        }
        return sb.ToString();
    }

    private static XElement MakeRect(string name, int serialId, int x, int y, int w, int h, string backCol, string foreCol) =>
        new("shape",
            new XAttribute("Name", name),
            new XAttribute("shapeType", "RECTANGLE"),
            new XAttribute("layerId", "0"),
            new XElement("properties",
                new XElement("prop", new XAttribute("name", "serialId"), serialId),
                new XElement("prop", new XAttribute("name", "Type"), string.Empty),
                new XElement("prop", new XAttribute("name", "RefPoint"), $"{x} {y}"),
                new XElement("prop", new XAttribute("name", "Enable"), "True"),
                new XElement("prop", new XAttribute("name", "Visible"), "True"),
                new XElement("prop", new XAttribute("name", "ForeColor"), foreCol),
                new XElement("prop", new XAttribute("name", "BackColor"), backCol),
                new XElement("prop", new XAttribute("name", "TabOrder"), serialId),
                new XElement("prop", new XAttribute("name", "ToolTipText"),
                    new XElement("prop", new XAttribute("name", "en_US.utf8"), string.Empty)),
                new XElement("prop", new XAttribute("name", "layoutAlignment"), "AlignNone"),
                new XElement("prop", new XAttribute("name", "snapMode"), "Point"),
                new XElement("prop", new XAttribute("name", "DashBackColor"), "_Transparent"),
                new XElement("prop", new XAttribute("name", "AntiAliased"), "False"),
                new XElement("prop", new XAttribute("name", "LineType"), "[solid,oneColor,JoinBevel,CapButt,1]"),
                new XElement("prop", new XAttribute("name", "BorderZoomable"), "False"),
                new XElement("prop", new XAttribute("name", "FillType"), "[solid]"),
                new XElement("prop", new XAttribute("name", "Geometry"), "1 0 0 1 0 0"),
                new XElement("prop", new XAttribute("name", "BorderStyle"), "Normal"),
                new XElement("prop", new XAttribute("name", "Location"), $"{x} {y}"),
                new XElement("prop", new XAttribute("name", "Size"), $"{w} {h}"),
                new XElement("prop", new XAttribute("name", "Transformable"), "True")));

    private static XElement MakeEllipse(string name, int serialId, int cx, int cy, int rx, int ry, string backCol, string foreCol) =>
        new("shape",
            new XAttribute("Name", name),
            new XAttribute("shapeType", "ELLIPSE"),
            new XAttribute("layerId", "0"),
            new XElement("properties",
                new XElement("prop", new XAttribute("name", "serialId"), serialId),
                new XElement("prop", new XAttribute("name", "Type"), string.Empty),
                new XElement("prop", new XAttribute("name", "RefPoint"), $"{cx} {cy}"),
                new XElement("prop", new XAttribute("name", "Enable"), "True"),
                new XElement("prop", new XAttribute("name", "Visible"), "True"),
                new XElement("prop", new XAttribute("name", "ForeColor"), foreCol),
                new XElement("prop", new XAttribute("name", "BackColor"), backCol),
                new XElement("prop", new XAttribute("name", "TabOrder"), serialId),
                new XElement("prop", new XAttribute("name", "ToolTipText"),
                    new XElement("prop", new XAttribute("name", "en_US.utf8"), string.Empty)),
                new XElement("prop", new XAttribute("name", "layoutAlignment"), "AlignNone"),
                new XElement("prop", new XAttribute("name", "snapMode"), "Point"),
                new XElement("prop", new XAttribute("name", "DashBackColor"), "_Transparent"),
                new XElement("prop", new XAttribute("name", "AntiAliased"), "True"),
                new XElement("prop", new XAttribute("name", "LineType"), "[solid,oneColor,JoinBevel,CapButt,1]"),
                new XElement("prop", new XAttribute("name", "BorderZoomable"), "False"),
                new XElement("prop", new XAttribute("name", "FillType"), "[solid]"),
                new XElement("prop", new XAttribute("name", "Geometry"), "1 0 0 1 0 0"),
                new XElement("prop", new XAttribute("name", "BorderStyle"), "Normal"),
                new XElement("prop", new XAttribute("name", "Center"), $"{cx} {cy}"),
                new XElement("prop", new XAttribute("name", "X-Radius"), rx),
                new XElement("prop", new XAttribute("name", "Y-Radius"), ry),
                new XElement("prop", new XAttribute("name", "Transformable"), "True")));

    private static XElement MakeText(string name, int serialId, int x, int y, string text, string foreCol, int ptSize, bool bold) =>
        new("shape",
            new XAttribute("Name", name),
            new XAttribute("shapeType", "PRIMITIVE_TEXT"),
            new XAttribute("layerId", "0"),
            new XElement("properties",
                new XElement("prop", new XAttribute("name", "serialId"), serialId),
                new XElement("prop", new XAttribute("name", "Type"), string.Empty),
                new XElement("prop", new XAttribute("name", "RefPoint"), $"{x} {y}"),
                new XElement("prop", new XAttribute("name", "Enable"), "True"),
                new XElement("prop", new XAttribute("name", "Visible"), "True"),
                new XElement("prop", new XAttribute("name", "ForeColor"), foreCol),
                new XElement("prop", new XAttribute("name", "BackColor"), "_Transparent"),
                new XElement("prop", new XAttribute("name", "TabOrder"), serialId),
                new XElement("prop", new XAttribute("name", "ToolTipText"),
                    new XElement("prop", new XAttribute("name", "en_US.utf8"), string.Empty)),
                new XElement("prop", new XAttribute("name", "layoutAlignment"), "AlignNone"),
                new XElement("prop", new XAttribute("name", "snapMode"), "Point"),
                new XElement("prop", new XAttribute("name", "DashBackColor"), "_Transparent"),
                new XElement("prop", new XAttribute("name", "AntiAliased"), "True"),
                new XElement("prop", new XAttribute("name", "LineType"), "[solid,oneColor,JoinBevel,CapButt,1]"),
                new XElement("prop", new XAttribute("name", "BorderZoomable"), "False"),
                new XElement("prop", new XAttribute("name", "FillType"), "[outline]"),
                new XElement("prop", new XAttribute("name", "Geometry"), "1 0 0 1 0 0"),
                new XElement("prop", new XAttribute("name", "Location"), $"{x} {y}"),
                new XElement("prop", new XAttribute("name", "Font"),
                    new XElement("prop", new XAttribute("name", "en_US.utf8"), $"Arial,-1,{ptSize},5,{(bold ? 75 : 50)},0,0,0,0,0")),
                new XElement("prop", new XAttribute("name", "Text"),
                    new XElement("prop", new XAttribute("name", "en_US.utf8"), text)),
                new XElement("prop", new XAttribute("name", "Transformable"), "True")));

    private static XElement MakeButton(string name, int serialId, int x, int y, int w, int h, string label, string clickedCtrl) =>
        new("shape",
            new XAttribute("Name", name),
            new XAttribute("shapeType", "PUSH_BUTTON"),
            new XAttribute("layerId", "0"),
            new XElement("properties",
                new XElement("prop", new XAttribute("name", "serialId"), serialId),
                new XElement("prop", new XAttribute("name", "Type"), string.Empty),
                new XElement("prop", new XAttribute("name", "RefPoint"), $"{x} {y}"),
                new XElement("prop", new XAttribute("name", "Enable"), "True"),
                new XElement("prop", new XAttribute("name", "Visible"), "True"),
                new XElement("prop", new XAttribute("name", "ForeColor"), "_ButtonText"),
                new XElement("prop", new XAttribute("name", "BackColor"), "_Button"),
                new XElement("prop", new XAttribute("name", "TabOrder"), serialId),
                new XElement("prop", new XAttribute("name", "ToolTipText"),
                    new XElement("prop", new XAttribute("name", "en_US.utf8"), string.Empty)),
                new XElement("prop", new XAttribute("name", "layoutAlignment"), "AlignNone"),
                new XElement("prop", new XAttribute("name", "snapMode"), "Point"),
                new XElement("prop", new XAttribute("name", "Font"),
                    new XElement("prop", new XAttribute("name", "en_US.utf8"), "Arial,-1,10,5,50,0,0,0,0,0")),
                new XElement("prop", new XAttribute("name", "Geometry"), "1 0 0 1 0 0"),
                new XElement("prop", new XAttribute("name", "Location"), $"{x} {y}"),
                new XElement("prop", new XAttribute("name", "Size"), $"{w} {h}"),
                new XElement("prop", new XAttribute("name", "BorderStyle"), "Normal"),
                new XElement("prop", new XAttribute("name", "Text"),
                    new XElement("prop", new XAttribute("name", "en_US.utf8"), label))),
            new XElement("events",
                new XElement("script", new XAttribute("name", "Clicked"), new XAttribute("isEscaped", "1"), new XCData(clickedCtrl))));

    private static string Escape(string s) => s.Replace("\\", "\\\\").Replace("\"", "\\\"");
}
