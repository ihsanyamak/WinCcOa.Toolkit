using System.Globalization;
using System.Text;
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
    public string DefaultWarningClass { get; set; } = WinCcOaConstants.DefaultWarningAlertClass;
    public string DefaultAlarmClass { get; set; } = WinCcOaConstants.DefaultAlarmAlertClass;
    public string? SymbolicDbPrefix { get; set; }
}

/// <summary>
/// Editable I/O channel input row used as the intermediate engineering model between
/// TIA Portal / ET 200SP source files, the desktop UI, CSV round-trips, and WinCC OA generation.
/// </summary>
public sealed record RioChannelInput(
    string StationName,
    int Slot,
    string ModuleType,
    int Channel,
    string TagName,
    string PlcAddress,
    string PlcDataType,
    string? Unit,
    double? AlarmLL,
    double? AlarmL,
    double? AlarmH,
    double? AlarmHH,
    bool BinaryAlarmOnTrue,
    bool ArchiveEnabled,
    string Description,
    string? SymbolicPathOverride = null);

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

    [GeneratedRegex(@"^\s*""?(?<name>[A-Za-z_][A-Za-z0-9_]*)""?(?:\s*\{[^}]*\})*\s*:\s*STRUCT\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex SclStructFieldRegex();

    [GeneratedRegex(@"^\s*""?(?<name>[A-Za-z_][A-Za-z0-9_]*)""?(?:\s*\{[^}]*\})*\s*:\s*(?<type>[A-Za-z0-9_]+)\s*(?::=[^;]*)?;(?:\s*//\s*(?<comment>.*))?$", RegexOptions.CultureInvariant)]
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

    public static List<RioChannelInput> ParseEt200SpCsv(string csvContent)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(csvContent);

        var result = new List<RioChannelInput>();
        var lines = csvContent.Replace("\r\n", "\n").Replace("\r", "\n").Split('\n')
            .Where(l => !string.IsNullOrWhiteSpace(l) && !l.TrimStart().StartsWith('#'))
            .ToList();

        if (lines.Count < 2)
            return result;

        char delim = lines[0].Contains(';') ? ';' : lines[0].Contains('\t') ? '\t' : ',';
        var headers = SplitCsvLine(lines[0], delim)
            .Select(h => h.Trim().ToLowerInvariant().Replace("_", "").Replace(" ", ""))
            .ToList();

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

        for (int i = 1; i < lines.Count; i++)
        {
            var cols = SplitCsvLine(lines[i], delim);
            string tagName = Get(cols, colTag);
            if (string.IsNullOrWhiteSpace(tagName))
                continue;

            string station = OrDefault(Get(cols, colStation), "RIO_01");
            int slot = int.TryParse(Get(cols, colSlot), NumberStyles.Integer, CultureInfo.InvariantCulture, out int s) ? s : 1;
            string plcAddr = Get(cols, colAddr);
            string rawType = Get(cols, colType);
            string modType = OrDefault(Get(cols, colModType), InferModuleKind(plcAddr, rawType));
            int channel = int.TryParse(Get(cols, colChannel), NumberStyles.Integer, CultureInfo.InvariantCulture, out int ch) ? ch : 0;
            string plcType = OrDefault(rawType, modType.StartsWith("A", StringComparison.OrdinalIgnoreCase) ? "Real" : "Bool");
            string? unit = string.IsNullOrWhiteSpace(Get(cols, colUnit)) ? null : Get(cols, colUnit);
            double? ll = TryDouble(Get(cols, colLL));
            double? l = TryDouble(Get(cols, colL));
            double? h = TryDouble(Get(cols, colH));
            double? hh = TryDouble(Get(cols, colHH));
            bool binAlarmOnTrue = ParseBool(Get(cols, colBinAlarm));
            bool archive = ParseBool(Get(cols, colArchive));
            string comment = OrDefault(Get(cols, colComment), tagName);

            result.Add(new RioChannelInput(
                StationName: station,
                Slot: slot,
                ModuleType: modType,
                Channel: channel,
                TagName: tagName,
                PlcAddress: plcAddr,
                PlcDataType: plcType,
                Unit: unit,
                AlarmLL: ll,
                AlarmL: l,
                AlarmH: h,
                AlarmHH: hh,
                BinaryAlarmOnTrue: binAlarmOnTrue,
                ArchiveEnabled: archive,
                Description: comment));
        }

        return result;
    }

    public static List<RioChannelInput> ParseTiaTagTableXml(string xmlContent)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(xmlContent);

        var result = new List<RioChannelInput>();
        var doc = XDocument.Parse(xmlContent);
        var root = doc.Root ?? throw new FormatException("TIA Tag Table XML has no root element.");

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

                result.Add(new RioChannelInput(
                    StationName: "RIO_01",
                    Slot: 1,
                    ModuleType: modKind,
                    Channel: channelCounter++,
                    TagName: tagName,
                    PlcAddress: addr,
                    PlcDataType: type,
                    Unit: null,
                    AlarmLL: null,
                    AlarmL: null,
                    AlarmH: null,
                    AlarmHH: null,
                    BinaryAlarmOnTrue: tagName.Contains("Fault", StringComparison.OrdinalIgnoreCase)
                                       || tagName.Contains("Trip", StringComparison.OrdinalIgnoreCase)
                                       || tagName.Contains("EStop", StringComparison.OrdinalIgnoreCase),
                    ArchiveEnabled: !modKind.StartsWith("D", StringComparison.OrdinalIgnoreCase),
                    Description: string.IsNullOrWhiteSpace(remark) ? tagName : remark));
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

                string? comment = plcTag.Descendants()
                    .FirstOrDefault(e => e.Name.LocalName == "Text" && !string.IsNullOrWhiteSpace(e.Value))
                    ?.Value.Trim();

                result.Add(new RioChannelInput(
                    StationName: "RIO_01",
                    Slot: 1,
                    ModuleType: modKind,
                    Channel: channelCounter++,
                    TagName: tagName,
                    PlcAddress: addr,
                    PlcDataType: type,
                    Unit: null,
                    AlarmLL: null,
                    AlarmL: null,
                    AlarmH: null,
                    AlarmHH: null,
                    BinaryAlarmOnTrue: tagName.Contains("Fault", StringComparison.OrdinalIgnoreCase)
                                       || tagName.Contains("Trip", StringComparison.OrdinalIgnoreCase),
                    ArchiveEnabled: !modKind.StartsWith("D", StringComparison.OrdinalIgnoreCase),
                    Description: string.IsNullOrWhiteSpace(comment) ? tagName : comment));
            }
        }

        return result;
    }

    public static List<RioChannelInput> ParseSclDataBlock(string sclContent, out string dbName)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(sclContent);

        var dbMatch = SclDbHeaderRegex().Match(sclContent);
        dbName = dbMatch.Success ? dbMatch.Groups["db"].Value : "DB_Process";

        var result = new List<RioChannelInput>();
        var scopeKindStack = new Stack<string?>(); // null for top-level VAR/STRUCT, field name for nested STRUCT
        int channel = 0;

        foreach (string rawLine in sclContent.Replace("\r\n", "\n").Replace("\r", "\n").Split('\n'))
        {
            string line = rawLine.Trim();
            if (string.IsNullOrWhiteSpace(line) || line.StartsWith("//", StringComparison.Ordinal))
                continue;

            if (line.Equals("VAR", StringComparison.OrdinalIgnoreCase)
                || line.Equals("STRUCT", StringComparison.OrdinalIgnoreCase))
            {
                scopeKindStack.Push(null);
                continue;
            }

            if (line.StartsWith("END_VAR", StringComparison.OrdinalIgnoreCase)
                || line.StartsWith("END_STRUCT", StringComparison.OrdinalIgnoreCase))
            {
                if (scopeKindStack.Count > 0)
                    scopeKindStack.Pop();
                continue;
            }

            if (scopeKindStack.Count == 0)
                continue;

            var nestedStruct = SclStructFieldRegex().Match(line);
            if (nestedStruct.Success)
            {
                scopeKindStack.Push(nestedStruct.Groups["name"].Value);
                continue;
            }

            var m = SclVarRegex().Match(line);
            if (!m.Success)
                continue;

            string varName = m.Groups["name"].Value;
            string varType = m.Groups["type"].Value;
            string comment = m.Groups["comment"].Success && !string.IsNullOrWhiteSpace(m.Groups["comment"].Value)
                ? m.Groups["comment"].Value.Trim()
                : varName;

            var nestedSegments = scopeKindStack.Reverse().Where(s => !string.IsNullOrEmpty(s)).Cast<string>().ToList();
            nestedSegments.Add(varName);

            string flatTagName = string.Join("_", nestedSegments);
            string symbolicSubPath = string.Join(".", nestedSegments);
            string quotedPlcAddr = $"\"{dbName}\"." + string.Join(".", nestedSegments.Select(seg => $"\"{seg}\""));

            bool isBool = varType.Equals("Bool", StringComparison.OrdinalIgnoreCase);
            bool isCmd = varName.Contains("Cmd", StringComparison.OrdinalIgnoreCase)
                         || varName.Contains("Set", StringComparison.OrdinalIgnoreCase)
                         || varName.Contains("Out", StringComparison.OrdinalIgnoreCase);
            string modKind = isBool ? (isCmd ? "DQ" : "DI") : (isCmd ? "AQ" : "AI");

            result.Add(new RioChannelInput(
                StationName: dbName,
                Slot: 1,
                ModuleType: modKind,
                Channel: channel++,
                TagName: flatTagName,
                PlcAddress: quotedPlcAddr,
                PlcDataType: varType,
                Unit: null,
                AlarmLL: null,
                AlarmL: null,
                AlarmH: null,
                AlarmHH: null,
                BinaryAlarmOnTrue: isBool && (varName.Contains("Fault", StringComparison.OrdinalIgnoreCase)
                                              || varName.Contains("Alarm", StringComparison.OrdinalIgnoreCase)
                                              || varName.Contains("Trip", StringComparison.OrdinalIgnoreCase)),
                ArchiveEnabled: !isBool,
                Description: comment,
                SymbolicPathOverride: symbolicSubPath));
        }

        return result;
    }

    public static string ExportToEt200SpCsv(IEnumerable<RioChannelInput> channels)
    {
        ArgumentNullException.ThrowIfNull(channels);
        var sb = new StringBuilder();
        sb.AppendLine("Station;Slot;ModuleType;Channel;TagName;PlcAddress;DataType;Unit;AlarmLL;AlarmL;AlarmH;AlarmHH;AlarmOnTrue;Archive;Comment");
        foreach (var ch in channels)
        {
            sb.AppendLine(string.Join(";",
                CsvEscape(ch.StationName),
                ch.Slot.ToString(CultureInfo.InvariantCulture),
                CsvEscape(ch.ModuleType),
                ch.Channel.ToString(CultureInfo.InvariantCulture),
                CsvEscape(ch.TagName),
                CsvEscape(ch.PlcAddress),
                CsvEscape(ch.PlcDataType),
                CsvEscape(ch.Unit ?? ""),
                FormatOptionalDouble(ch.AlarmLL),
                FormatOptionalDouble(ch.AlarmL),
                FormatOptionalDouble(ch.AlarmH),
                FormatOptionalDouble(ch.AlarmHH),
                ch.BinaryAlarmOnTrue ? "1" : "0",
                ch.ArchiveEnabled ? "1" : "0",
                CsvEscape(ch.Description)));
        }
        return sb.ToString();
    }

    public static WinCcOaProjectModel BuildProjectModel(
        IEnumerable<RioChannelInput> channels,
        TiaConversionOptions? options = null)
    {
        ArgumentNullException.ThrowIfNull(channels);
        options ??= new TiaConversionOptions();

        var model = CreateBaseModel(options);
        var stationsSeen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        int nextDpId = 1001;

        foreach (var ch in channels)
        {
            if (string.IsNullOrWhiteSpace(ch.TagName))
                continue;

            string station = OrDefault(ch.StationName, "RIO_01");
            string modType = OrDefault(ch.ModuleType, InferModuleKind(ch.PlcAddress, ch.PlcDataType));
            string plcType = OrDefault(ch.PlcDataType, modType.StartsWith("A", StringComparison.OrdinalIgnoreCase) ? "Real" : "Bool");
            string comment = OrDefault(ch.Description, ch.TagName);

            EnsureStationDp(model, stationsSeen, station, options, ref nextDpId);

            AddChannelToModel(
                model, options, station, ch.Slot, modType, ch.Channel, ch.TagName, ch.PlcAddress, plcType,
                ch.Unit ?? "", ch.AlarmLL, ch.AlarmL, ch.AlarmH, ch.AlarmHH,
                ch.BinaryAlarmOnTrue, ch.ArchiveEnabled, comment, ch.SymbolicPathOverride, ref nextDpId);
        }

        return model;
    }

    public static WinCcOaProjectModel ConvertFromEt200SpCsv(string csvContent, TiaConversionOptions? options = null) =>
        BuildProjectModel(ParseEt200SpCsv(csvContent), options);

    public static WinCcOaProjectModel ConvertFromTiaTagTableXml(string xmlContent, TiaConversionOptions? options = null) =>
        BuildProjectModel(ParseTiaTagTableXml(xmlContent), options);

    public static WinCcOaProjectModel ConvertFromSclDataBlock(string sclContent, TiaConversionOptions? options = null)
    {
        options ??= new TiaConversionOptions();
        var channels = ParseSclDataBlock(sclContent, out string dbName);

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
            SymbolicDbPrefix = string.IsNullOrWhiteSpace(options.SymbolicDbPrefix) ? dbName : options.SymbolicDbPrefix
        };

        return BuildProjectModel(channels, localOptions);
    }

    public static (string DpName, string DpType, string ValueDpe, string DriverReference) PreviewChannelMapping(
        RioChannelInput channel,
        TiaConversionOptions options)
    {
        ArgumentNullException.ThrowIfNull(channel);
        ArgumentNullException.ThrowIfNull(options);

        string station = OrDefault(channel.StationName, "RIO_01");
        string normMod = OrDefault(channel.ModuleType, InferModuleKind(channel.PlcAddress, channel.PlcDataType))
            .Trim().ToUpperInvariant();
        bool isDq = normMod.StartsWith("DQ", StringComparison.Ordinal) || normMod.StartsWith("DO", StringComparison.Ordinal);
        bool isAi = normMod.StartsWith("AI", StringComparison.Ordinal);
        bool isAq = normMod.StartsWith("AQ", StringComparison.Ordinal) || normMod.StartsWith("AO", StringComparison.Ordinal);

        string dpType = isDq ? "DPT_ET200SP_DQ"
            : isAi ? "DPT_ET200SP_AI"
            : isAq ? "DPT_ET200SP_AQ"
            : "DPT_ET200SP_DI";

        string dpName = SanitizeIdentifier($"{station}_{channel.TagName}");
        string valueDpe = isDq ? $"{dpName}.Cmd.Output"
            : isAi ? $"{dpName}.Meas.Value"
            : isAq ? $"{dpName}.Cmd.Setpoint"
            : $"{dpName}.State.Value";

        string driverRef = BuildDriverReference(options, channel.TagName, channel.PlcAddress, channel.SymbolicPathOverride);
        return (dpName, dpType, valueDpe, driverRef);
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

        string onlineRef = BuildDriverReference(options, $"{station}_PROFINET_OK", $"{station}_Online", symbolicPathOverride: null);
        model.Addresses.Add(new PeripheralAddressConfig(
            DpePath: $"{stationDp}.Diag.ProfinetOnline",
            TypeName: "DPT_RioStation",
            Driver: options.Driver,
            DriverNumber: options.DriverNumber,
            ConnectionName: options.ConnectionName,
            Reference: onlineRef,
            Direction: AddressDirection.InputSpont,
            PollOrSubscriptionGroup: options.PollOrSubscriptionGroup,
            Datatype: WinCcOaConstants.ResolveAddressDatatype(options.Driver, "Bool")));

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
        string? symbolicPathOverride,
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

        string driverRef = BuildDriverReference(options, tagName, plcAddr, symbolicPathOverride);
        model.Addresses.Add(new PeripheralAddressConfig(
            DpePath: valueDpe,
            TypeName: dpType,
            Driver: options.Driver,
            DriverNumber: options.DriverNumber,
            ConnectionName: options.ConnectionName,
            Reference: driverRef,
            Direction: direction,
            PollOrSubscriptionGroup: options.PollOrSubscriptionGroup,
            Datatype: WinCcOaConstants.ResolveAddressDatatype(options.Driver, plcType)));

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

    private static string BuildDriverReference(
        TiaConversionOptions options,
        string tagName,
        string plcAddr,
        string? symbolicPathOverride)
    {
        string relPath = !string.IsNullOrWhiteSpace(symbolicPathOverride)
            ? symbolicPathOverride.Trim()
            : tagName.Trim();

        string[] segments = relPath.Split('.', StringSplitOptions.RemoveEmptyEntries);
        if (segments.Length == 0)
            segments = ["Tag"];

        if (options.Driver == PlcDriverKind.OpcUa)
        {
            string quotedRel = string.Join(".", segments.Select(s => $"\"{s}\""));
            string symbolic = !string.IsNullOrWhiteSpace(options.SymbolicDbPrefix)
                ? $"\"{options.SymbolicDbPrefix.Trim()}\".{quotedRel}"
                : quotedRel;

            string conn = options.ConnectionName.TrimStart('_');
            string sub = options.PollOrSubscriptionGroup.TrimStart('_');
            return $"{conn}${sub}$1$1$ns={options.OpcUaNamespaceIndex};s={symbolic}";
        }

        // S7Plus symbolic reference: <Connection>.<SymbolicPath>
        string s7Conn = options.ConnectionName.TrimStart('_');
        string dottedRel = string.Join(".", segments);
        string cleanSym = !string.IsNullOrWhiteSpace(options.SymbolicDbPrefix)
            ? $"{options.SymbolicDbPrefix.Trim()}.{dottedRel}"
            : dottedRel;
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

    private static List<string> SplitCsvLine(string line, char delimiter)
    {
        var cols = new List<string>();
        var current = new StringBuilder();
        bool inQuotes = false;

        for (int i = 0; i < line.Length; i++)
        {
            char c = line[i];
            if (c == '"')
            {
                if (inQuotes && i + 1 < line.Length && line[i + 1] == '"')
                {
                    current.Append('"');
                    i++;
                }
                else
                {
                    inQuotes = !inQuotes;
                }
                continue;
            }

            if (c == delimiter && !inQuotes)
            {
                cols.Add(current.ToString().Trim());
                current.Clear();
                continue;
            }

            current.Append(c);
        }

        cols.Add(current.ToString().Trim());
        return cols;
    }

    private static string CsvEscape(string value)
    {
        if (value.Contains(';') || value.Contains('"') || value.Contains('\n'))
            return "\"" + value.Replace("\"", "\"\"") + "\"";
        return value;
    }

    private static string FormatOptionalDouble(double? value) =>
        value.HasValue ? value.Value.ToString(CultureInfo.InvariantCulture) : "";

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
