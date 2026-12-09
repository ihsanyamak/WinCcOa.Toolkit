using System.Globalization;
using System.Text.RegularExpressions;
using System.Xml.Linq;
using WinCcOa.Toolkit.Model;

namespace WinCcOa.Toolkit.Tia;

public sealed class TiaConversionOptions
{
    public string ProjectName { get; set; } = "S7_1513_ET200SP_WinCcOa";
    public string PlcName { get; set; } = "CPU_1513_1_PN";
    public PlcDriverKind Driver { get; set; } = PlcDriverKind.S7Plus;
    public int DriverNumber { get; set; } = 1;
    public string ConnectionName { get; set; } = "_S7PlusConnection_1";
    public string PollOrSubscriptionGroup { get; set; } = "_S7PlusDefault";
    public string OpcUaNamespaceIndex { get; set; } = "3";
    public string DefaultArchiveClass { get; set; } = "_ValueArchive_3";
    public string DefaultWarningClass { get; set; } = "_alert_class.._warning";
    public string DefaultAlarmClass { get; set; } = "_alert_class.._alert";
    public string? SymbolicDbPrefix { get; set; }
}

/// <summary>
/// Converts Siemens TIA Portal S7-1500 (<c>CPU 1513-1 PN</c>) and PROFINET <c>ET 200SP</c> Remote I/O
/// artifacts (ET 200SP CSV I/O lists, TIA Tag Table XML, and SCL <c>.db</c> sources) into a complete
/// <see cref="WinCcOaProjectModel"/> with standardized DPTs, DPs, S7Plus/OPC UA addresses,
/// <c>_alert_hdl</c>, and <c>_archive</c> configurations.
/// </summary>
public static partial class TiaToWinCcOaConverter
{
    [GeneratedRegex(@"[^A-Za-z0-9_]", RegexOptions.CultureInvariant)]
    private static partial Regex InvalidIdentCharRegex();

    [GeneratedRegex(@"^\s*""?(?<name>[A-Za-z_][A-Za-z0-9_]*)""?\s*:\s*(?<type>[A-Za-z0-9_]+)\s*(?::=[^;]*)?;(?:\s*//\s*(?<comment>.*))?$", RegexOptions.CultureInvariant)]
    private static partial Regex SclVarRegex();

    [GeneratedRegex(@"DATA_BLOCK\s+""?(?<db>[A-Za-z_][A-Za-z0-9_]*)""?", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex SclDbHeaderRegex();

    public static IReadOnlyList<DatapointTypeDefinition> BuildStandardEt200SpDpts() =>
    [
        new DatapointTypeDefinition("DPT_ET200SP_DI",
        [
            new DptNode("State", DpElementType.Struct,
            [
                new DptNode("Value", DpElementType.Bool),
                new DptNode("Fault", DpElementType.Bool),
                new DptNode("Simulated", DpElementType.Bool)
            ]),
            new DptNode("Meta", DpElementType.Struct,
            [
                new DptNode("Station", DpElementType.String),
                new DptNode("PlcAddress", DpElementType.String)
            ])
        ]),
        new DatapointTypeDefinition("DPT_ET200SP_DQ",
        [
            new DptNode("Cmd", DpElementType.Struct,
            [
                new DptNode("Output", DpElementType.Bool),
                new DptNode("ManualEnable", DpElementType.Bool)
            ]),
            new DptNode("State", DpElementType.Struct,
            [
                new DptNode("Feedback", DpElementType.Bool),
                new DptNode("Fault", DpElementType.Bool)
            ]),
            new DptNode("Meta", DpElementType.Struct,
            [
                new DptNode("Station", DpElementType.String),
                new DptNode("PlcAddress", DpElementType.String)
            ])
        ]),
        new DatapointTypeDefinition("DPT_ET200SP_AI",
        [
            new DptNode("Meas", DpElementType.Struct,
            [
                new DptNode("Value", DpElementType.Float),
                new DptNode("RawInt", DpElementType.Int),
                new DptNode("QualityOk", DpElementType.Bool)
            ]),
            new DptNode("Meta", DpElementType.Struct,
            [
                new DptNode("Station", DpElementType.String),
                new DptNode("PlcAddress", DpElementType.String)
            ])
        ]),
        new DatapointTypeDefinition("DPT_ET200SP_AQ",
        [
            new DptNode("Cmd", DpElementType.Struct,
            [
                new DptNode("Setpoint", DpElementType.Float),
                new DptNode("ManualMode", DpElementType.Bool)
            ]),
            new DptNode("Meta", DpElementType.Struct,
            [
                new DptNode("Station", DpElementType.String),
                new DptNode("PlcAddress", DpElementType.String)
            ])
        ]),
        new DatapointTypeDefinition("DPT_RioStation",
        [
            new DptNode("Diag", DpElementType.Struct,
            [
                new DptNode("ProfinetOnline", DpElementType.Bool),
                new DptNode("ModuleFault", DpElementType.Bool),
                new DptNode("SlotCount", DpElementType.Int)
            ])
        ])
    ];

    public static WinCcOaProjectModel ConvertFromEt200SpCsv(string csvContent, TiaConversionOptions? options = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(csvContent);
        options ??= new TiaConversionOptions();

        var model = CreateBaseModel(options);
        var lines = csvContent.Replace("\r\n", "\n").Replace("\r", "\n").Split('\n')
            .Where(l => !string.IsNullOrWhiteSpace(l) && !l.TrimStart().StartsWith('#'))
            .ToList();

        if (lines.Count < 2)
            return model;

        char delim = lines[0].Contains(';') ? ';' : lines[0].Contains('\t') ? '\t' : ',';
        var headers = SplitLine(lines[0], delim).Select(h => h.Trim().ToLowerInvariant().Replace("_", "").Replace(" ", "")).ToList();

        int colStation = IndexOf(headers, ["station", "riostation", "rio", "rack"], 0);
        int colSlot = IndexOf(headers, ["slot", "module", "card"], 1);
        int colModType = IndexOf(headers, ["moduletype", "io", "kind", "signaltype"], 2);
        int colChannel = IndexOf(headers, ["channel", "ch"], 3);
        int colTag = IndexOf(headers, ["tagname", "tag", "symbol", "name"], 4);
        int colAddr = IndexOf(headers, ["plcaddress", "address", "addr"], 5);
        int colType = IndexOf(headers, ["datatype", "type"], 6);
        int colUnit = IndexOf(headers, ["unit", "birim"], 7);
        int colLL = IndexOf(headers, ["alarmll", "ll"], 8);
        int colL = IndexOf(headers, ["alarml", "l"], 9);
        int colH = IndexOf(headers, ["alarmh", "h"], 10);
        int colHH = IndexOf(headers, ["alarmhh", "hh"], 11);
        int colBinAlarm = IndexOf(headers, ["alarmontrue", "digitalalarm", "alarm"], 12);
        int colArchive = IndexOf(headers, ["archive", "trend", "log"], 13);
        int colComment = IndexOf(headers, ["comment", "description", "aciklama"], 14);

        var stationsSeen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        int nextDpId = 1001;

        for (int i = 1; i < lines.Count; i++)
        {
            var cols = SplitLine(lines[i], delim);
            string tagName = Get(cols, colTag);
            if (string.IsNullOrWhiteSpace(tagName))
                continue;

            string station = OrDefault(Get(cols, colStation), "RIO_01");
            int slot = int.TryParse(Get(cols, colSlot), NumberStyles.Integer, CultureInfo.InvariantCulture, out int s) ? s : 1;
            string modType = OrDefault(Get(cols, colModType), InferModuleKind(Get(cols, colAddr), Get(cols, colType)));
            int channel = int.TryParse(Get(cols, colChannel), NumberStyles.Integer, CultureInfo.InvariantCulture, out int ch) ? ch : 0;
            string plcAddr = Get(cols, colAddr);
            string plcType = OrDefault(Get(cols, colType), modType.StartsWith("A", StringComparison.OrdinalIgnoreCase) ? "Real" : "Bool");
            string unit = Get(cols, colUnit);
            double? ll = TryDouble(Get(cols, colLL));
            double? l = TryDouble(Get(cols, colL));
            double? h = TryDouble(Get(cols, colH));
            double? hh = TryDouble(Get(cols, colHH));
            bool binAlarmOnTrue = ParseBool(Get(cols, colBinAlarm));
            bool archive = ParseBool(Get(cols, colArchive));
            string comment = OrDefault(Get(cols, colComment), tagName);

            EnsureStationDp(model, stationsSeen, station, options, ref nextDpId);

            AddChannelToModel(
                model, options, station, slot, modType, channel, tagName, plcAddr, plcType,
                unit, ll, l, h, hh, binAlarmOnTrue, archive, comment, ref nextDpId);
        }

        return model;
    }

    public static WinCcOaProjectModel ConvertFromTiaTagTableXml(string xmlContent, TiaConversionOptions? options = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(xmlContent);
        options ??= new TiaConversionOptions();

        var model = CreateBaseModel(options);
        var doc = XDocument.Parse(xmlContent);
        var root = doc.Root ?? throw new FormatException("TIA Tag Table XML has no root element.");

        var stationsSeen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        int nextDpId = 1001;
        int channelCounter = 0;

        // Supports both classic TIA <Tagtable><Tag type='Bool' addr='%I0.0'>Name</Tag>
        // and SimaticML <SW.Tags.PlcTag> exports
        var simpleTags = root.Descendants().Where(e => e.Name.LocalName == "Tag").ToList();
        if (simpleTags.Count > 0)
        {
            foreach (var tag in simpleTags)
            {
                string tagName = tag.Value.Trim();
                if (string.IsNullOrWhiteSpace(tagName)) continue;

                string addr = tag.Attribute("addr")?.Value ?? "";
                string type = tag.Attribute("type")?.Value ?? "Bool";
                string remark = tag.Attribute("remark")?.Value ?? tagName;
                string modKind = InferModuleKind(addr, type);

                EnsureStationDp(model, stationsSeen, "RIO_01", options, ref nextDpId);
                AddChannelToModel(
                    model, options, "RIO_01", slot: 1, modKind, channelCounter++, tagName, addr, type,
                    unit: "", ll: null, l: null, h: null, hh: null,
                    binAlarmOnTrue: tagName.Contains("Fault", StringComparison.OrdinalIgnoreCase) || tagName.Contains("Trip", StringComparison.OrdinalIgnoreCase),
                    archive: !modKind.StartsWith("D", StringComparison.OrdinalIgnoreCase),
                    comment: string.IsNullOrWhiteSpace(remark) ? tagName : remark,
                    ref nextDpId);
            }
        }
        else
        {
            foreach (var plcTag in root.Descendants().Where(e => e.Name.LocalName == "SW.Tags.PlcTag"))
            {
                var attrs = plcTag.Element("AttributeList");
                string tagName = attrs?.Element("Name")?.Value?.Trim() ?? "";
                if (string.IsNullOrWhiteSpace(tagName)) continue;

                string addr = attrs?.Element("LogicalAddress")?.Value?.Trim() ?? "";
                string type = attrs?.Element("DataTypeName")?.Value?.Trim() ?? "Bool";
                string modKind = InferModuleKind(addr, type);

                EnsureStationDp(model, stationsSeen, "RIO_01", options, ref nextDpId);
                AddChannelToModel(
                    model, options, "RIO_01", slot: 1, modKind, channelCounter++, tagName, addr, type,
                    unit: "", ll: null, l: null, h: null, hh: null,
                    binAlarmOnTrue: tagName.Contains("Fault", StringComparison.OrdinalIgnoreCase),
                    archive: !modKind.StartsWith("D", StringComparison.OrdinalIgnoreCase),
                    comment: tagName,
                    ref nextDpId);
            }
        }

        return model;
    }

    public static WinCcOaProjectModel ConvertFromSclDataBlock(string sclContent, TiaConversionOptions? options = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(sclContent);
        options ??= new TiaConversionOptions();

        var dbMatch = SclDbHeaderRegex().Match(sclContent);
        string dbName = dbMatch.Success ? dbMatch.Groups["db"].Value : "DB_Process";

        var localOptions = new TiaConversionOptions
        {
            ProjectName = options.ProjectName,
            PlcName = options.PlcName,
            Driver = options.Driver,
            DriverNumber = options.DriverNumber,
            ConnectionName = options.ConnectionName,
            PollOrSubscriptionGroup = options.PollOrSubscriptionGroup,
            OpcUaNamespaceIndex = options.OpcUaNamespaceIndex,
            DefaultArchiveClass = options.DefaultArchiveClass,
            DefaultWarningClass = options.DefaultWarningClass,
            DefaultAlarmClass = options.DefaultAlarmClass,
            SymbolicDbPrefix = dbName
        };

        var model = CreateBaseModel(localOptions);
        var stationsSeen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        int nextDpId = 1001;
        int channel = 0;

        bool insideVar = false;
        foreach (string rawLine in sclContent.Replace("\r\n", "\n").Split('\n'))
        {
            string line = rawLine.Trim();
            if (line.Equals("VAR", StringComparison.OrdinalIgnoreCase) || line.Equals("STRUCT", StringComparison.OrdinalIgnoreCase))
            {
                insideVar = true;
                continue;
            }
            if (line.StartsWith("END_VAR", StringComparison.OrdinalIgnoreCase) || line.StartsWith("END_STRUCT", StringComparison.OrdinalIgnoreCase))
            {
                insideVar = false;
                continue;
            }
            if (!insideVar || string.IsNullOrWhiteSpace(line) || line.StartsWith("//", StringComparison.Ordinal))
                continue;

            var m = SclVarRegex().Match(line);
            if (!m.Success)
                continue;

            string varName = m.Groups["name"].Value;
            string varType = m.Groups["type"].Value;
            string comment = m.Groups["comment"].Success && !string.IsNullOrWhiteSpace(m.Groups["comment"].Value)
                ? m.Groups["comment"].Value.Trim()
                : varName;

            bool isBool = varType.Equals("Bool", StringComparison.OrdinalIgnoreCase);
            bool isCmd = varName.Contains("Cmd", StringComparison.OrdinalIgnoreCase)
                         || varName.Contains("Set", StringComparison.OrdinalIgnoreCase)
                         || varName.Contains("Out", StringComparison.OrdinalIgnoreCase);
            string modKind = isBool ? (isCmd ? "DQ" : "DI") : (isCmd ? "AQ" : "AI");

            EnsureStationDp(model, stationsSeen, dbName, localOptions, ref nextDpId);
            AddChannelToModel(
                model, localOptions, dbName, slot: 1, modKind, channel++, varName,
                plcAddr: $"\"{dbName}\".\"{varName}\"", plcType: varType,
                unit: "", ll: null, l: null, h: null, hh: null,
                binAlarmOnTrue: isBool && (varName.Contains("Fault", StringComparison.OrdinalIgnoreCase) || varName.Contains("Alarm", StringComparison.OrdinalIgnoreCase)),
                archive: !isBool,
                comment: comment,
                ref nextDpId);
        }

        return model;
    }

    private static WinCcOaProjectModel CreateBaseModel(TiaConversionOptions options)
    {
        var model = new WinCcOaProjectModel
        {
            ProjectName = options.ProjectName,
            PlcName = options.PlcName,
            Driver = options.Driver,
            DriverNumber = options.DriverNumber,
            ConnectionName = options.ConnectionName
        };
        model.DatapointTypes.AddRange(BuildStandardEt200SpDpts());
        return model;
    }

    private static void EnsureStationDp(
        WinCcOaProjectModel model,
        HashSet<string> stationsSeen,
        string station,
        TiaConversionOptions options,
        ref int nextDpId)
    {
        string stationDp = SanitizeIdentifier(station);
        if (!stationsSeen.Add(stationDp))
            return;

        model.Datapoints.Add(new DatapointInstance(stationDp, "DPT_RioStation", nextDpId++));
        model.CommonConfigs.Add(new CommonMetadataConfig($"{stationDp}.Diag.ProfinetOnline", $"{station} PROFINET Online Status", $"{station} PROFINET Çevrimiçi Durumu"));

        string onlineRef = BuildDriverReference(options, $"{station}_PROFINET_OK", $"{station}_Online");
        model.Addresses.Add(new PeripheralAddressConfig(
            DpePath: $"{stationDp}.Diag.ProfinetOnline",
            TypeName: "DPT_RioStation",
            Driver: options.Driver,
            DriverNumber: options.DriverNumber,
            ConnectionName: options.ConnectionName,
            Reference: onlineRef,
            Direction: AddressDirection.InputSpont,
            PollOrSubscriptionGroup: options.PollOrSubscriptionGroup));

        model.BinaryAlerts.Add(new BinaryAlertConfig(
            DpePath: $"{stationDp}.Diag.ProfinetOnline",
            TypeName: "DPT_RioStation",
            AlarmOnTrue: false,
            AlertClass: options.DefaultAlarmClass,
            OkTextEn: $"{station} PROFINET OK",
            AlarmTextEn: $"{station} PROFINET Comm Loss",
            OkTextTr: $"{station} PROFINET Normal",
            AlarmTextTr: $"{station} PROFINET Haberleşme Hatası"));
    }

    private static void AddChannelToModel(
        WinCcOaProjectModel model,
        TiaConversionOptions options,
        string station,
        int slot,
        string modType,
        int channel,
        string tagName,
        string plcAddr,
        string plcType,
        string unit,
        double? ll,
        double? l,
        double? h,
        double? hh,
        bool binAlarmOnTrue,
        bool archive,
        string comment,
        ref int nextDpId)
    {
        string normMod = modType.Trim().ToUpperInvariant();
        bool isDq = normMod.StartsWith("DQ", StringComparison.Ordinal) || normMod.StartsWith("DO", StringComparison.Ordinal);
        bool isAi = normMod.StartsWith("AI", StringComparison.Ordinal);
        bool isAq = normMod.StartsWith("AQ", StringComparison.Ordinal) || normMod.StartsWith("AO", StringComparison.Ordinal);

        string dpType = isDq ? "DPT_ET200SP_DQ"
            : isAi ? "DPT_ET200SP_AI"
            : isAq ? "DPT_ET200SP_AQ"
            : "DPT_ET200SP_DI";

        string dpName = SanitizeIdentifier($"{station}_{tagName}");
        string valueDpe = isDq ? $"{dpName}.Cmd.Output"
            : isAi ? $"{dpName}.Meas.Value"
            : isAq ? $"{dpName}.Cmd.Setpoint"
            : $"{dpName}.State.Value";

        string? cmdDpe = isDq ? $"{dpName}.Cmd.Output" : isAq ? $"{dpName}.Cmd.Setpoint" : null;
        AddressDirection direction = isDq || isAq ? AddressDirection.IoSpont : AddressDirection.InputSpont;

        model.Datapoints.Add(new DatapointInstance(dpName, dpType, nextDpId++));
        model.CommonConfigs.Add(new CommonMetadataConfig(
            DpePath: valueDpe,
            DescriptionEn: comment,
            Unit: string.IsNullOrWhiteSpace(unit) ? null : unit,
            Format: isAi || isAq ? "%6.2f" : null,
            Alias: plcAddr));

        string driverRef = BuildDriverReference(options, tagName, plcAddr);
        model.Addresses.Add(new PeripheralAddressConfig(
            DpePath: valueDpe,
            TypeName: dpType,
            Driver: options.Driver,
            DriverNumber: options.DriverNumber,
            ConnectionName: options.ConnectionName,
            Reference: driverRef,
            Direction: direction,
            PollOrSubscriptionGroup: options.PollOrSubscriptionGroup));

        if (!isAi && !isAq && binAlarmOnTrue)
        {
            model.BinaryAlerts.Add(new BinaryAlertConfig(
                DpePath: valueDpe,
                TypeName: dpType,
                AlarmOnTrue: true,
                AlertClass: options.DefaultAlarmClass,
                OkTextEn: $"{comment} OK",
                AlarmTextEn: $"{comment} ACTIVE",
                OkTextTr: $"{comment} Normal",
                AlarmTextTr: $"{comment} AKTİF"));
        }
        else if ((isAi || isAq) && (ll.HasValue || l.HasValue || h.HasValue || hh.HasValue))
        {
            model.AnalogAlerts.Add(new AnalogAlertConfig(
                DpePath: valueDpe,
                TypeName: dpType,
                LowLow: ll,
                Low: l,
                High: h,
                HighHigh: hh,
                WarningClass: options.DefaultWarningClass,
                AlarmClass: options.DefaultAlarmClass));
        }

        if (archive)
        {
            model.Archives.Add(new ArchiveConfig(
                DpePath: valueDpe,
                TypeName: dpType,
                ArchiveClass: options.DefaultArchiveClass,
                SmoothMode: isAi || isAq ? ArchiveSmoothMode.DeadbandValue : ArchiveSmoothMode.OldNewComparison,
                Deadband: isAi || isAq ? 0.1 : 0.0));
        }

        model.RioChannels.Add(new RioChannelRecord(
            StationName: station,
            Slot: slot,
            ModuleType: modType,
            Channel: channel,
            TagName: tagName,
            PlcAddress: plcAddr,
            PlcDataType: plcType,
            DpName: dpName,
            DpTypeName: dpType,
            ValueDpe: valueDpe,
            CommandDpe: cmdDpe,
            Unit: string.IsNullOrWhiteSpace(unit) ? null : unit,
            Description: comment,
            AlarmLL: ll,
            AlarmL: l,
            AlarmH: h,
            AlarmHH: hh,
            BinaryAlarmOnTrue: binAlarmOnTrue,
            ArchiveEnabled: archive,
            DriverReference: driverRef));
    }

    private static string BuildDriverReference(TiaConversionOptions options, string tagName, string plcAddr)
    {
        string symbolic = !string.IsNullOrWhiteSpace(options.SymbolicDbPrefix)
            ? $"\"{options.SymbolicDbPrefix}\".\"{tagName}\""
            : $"\"{tagName}\"";

        if (options.Driver == PlcDriverKind.OpcUa)
        {
            string conn = options.ConnectionName.TrimStart('_');
            string sub = options.PollOrSubscriptionGroup.TrimStart('_');
            return $"{conn}${sub}$1$1$ns={options.OpcUaNamespaceIndex};s={symbolic}";
        }

        // S7Plus symbolic reference: <Connection>.<SymbolicTag>
        string s7Conn = options.ConnectionName.TrimStart('_');
        string cleanSym = !string.IsNullOrWhiteSpace(options.SymbolicDbPrefix)
            ? $"{options.SymbolicDbPrefix}.{tagName}"
            : tagName;
        return $"{s7Conn}.{cleanSym}";
    }

    private static string InferModuleKind(string plcAddr, string plcType)
    {
        string a = plcAddr.Trim().ToUpperInvariant();
        if (a.StartsWith("%IW", StringComparison.Ordinal) || a.StartsWith("%ID", StringComparison.Ordinal)) return "AI";
        if (a.StartsWith("%QW", StringComparison.Ordinal) || a.StartsWith("%QD", StringComparison.Ordinal)) return "AQ";
        if (a.StartsWith("%Q", StringComparison.Ordinal)) return "DQ";
        if (a.StartsWith("%I", StringComparison.Ordinal)) return "DI";
        return plcType.Equals("Bool", StringComparison.OrdinalIgnoreCase) ? "DI" : "AI";
    }

    internal static string SanitizeIdentifier(string raw)
    {
        string clean = InvalidIdentCharRegex().Replace(raw.Trim(), "_").Trim('_');
        if (string.IsNullOrEmpty(clean)) return "DP_Item";
        if (char.IsDigit(clean[0])) clean = "DP_" + clean;
        return clean;
    }

    private static List<string> SplitLine(string line, char delimiter) =>
        line.Split(delimiter).Select(c => c.Trim().Trim('"')).ToList();

    private static int IndexOf(List<string> headers, string[] candidates, int fallback)
    {
        for (int i = 0; i < headers.Count; i++)
            if (candidates.Contains(headers[i])) return i;
        return fallback;
    }

    private static string Get(List<string> cols, int idx) =>
        idx >= 0 && idx < cols.Count ? cols[idx].Trim() : string.Empty;

    private static string OrDefault(string s, string fallback) =>
        string.IsNullOrWhiteSpace(s) ? fallback : s;

    private static double? TryDouble(string s) =>
        double.TryParse(s, NumberStyles.Float, CultureInfo.InvariantCulture, out double v) ? v : null;

    private static bool ParseBool(string s) =>
        s.Equals("1", StringComparison.Ordinal)
        || s.Equals("true", StringComparison.OrdinalIgnoreCase)
        || s.Equals("yes", StringComparison.OrdinalIgnoreCase)
        || s.Equals("evet", StringComparison.OrdinalIgnoreCase);
}
