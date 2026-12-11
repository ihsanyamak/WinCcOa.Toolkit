namespace WinCcOa.Toolkit.Model;

/// <summary>
/// Official SIMATIC WinCC OA internal numeric constants used by ASCII Manager (WCCOAascii V4)
/// and CTRL scripts (<c>DPEL_*</c>, <c>DPCONFIG_*</c>, <c>DPATTR_*</c>).
/// </summary>
public static class WinCcOaConstants
{
    // Datapoint Element Types (DPEL_*)
    public const int DpelStruct = 1;
    public const int DpelUint = 20;
    public const int DpelInt = 21;
    public const int DpelFloat = 22;
    public const int DpelBool = 23;
    public const int DpelBit32 = 24;
    public const int DpelString = 25;
    public const int DpelTime = 26;
    public const int DpelTypeRef = 41;
    public const int DpelLong = 54;
    public const int DpelUlong = 55;

    // Config Types (DPCONFIG_*)
    public const int DpConfigPeriphAddrMain = 16;
    public const int DpConfigDistributionInfo = 56;
    public const int DpConfigAlertBinarySignal = 12;
    public const int DpConfigAlertNonBinarySignal = 13;
    public const int DpConfigDbArchiveInfo = 45;

    // Archive detail & procedure types
    public const int DpAttrArchProcValArch = 15;

    // Address directions (DPATTR_ADDR_MODE_*)
    public const int AddrModeOutputSingle = 1;
    public const int AddrModeInputSpont = 2;
    public const int AddrModeInputPoll = 4;
    public const int AddrModeIoSpont = 6;
    public const int AddrModeIoPoll = 7;

    // Alert range detail types
    public const int AlertDetailRangeBinary = 12;
    public const int AlertDetailRangeMinMax = 4;

    // Driver peripheral transformation types (_address.._datatype)
    // Official WinCC OA S7Plus driver constants (1001..1015) and OPC UA default (750)
    public const int DatatypeOpcUaDefault = 750;
    public const int DatatypeS7PlusDefault = 1001;
    public const int DatatypeS7PlusBool = 1002;
    public const int DatatypeS7PlusByte = 1003;
    public const int DatatypeS7PlusWord = 1004;
    public const int DatatypeS7PlusDWord = 1005;
    public const int DatatypeS7PlusLWord = 1006;
    public const int DatatypeS7PlusUSInt = 1007;
    public const int DatatypeS7PlusUInt = 1008;
    public const int DatatypeS7PlusUDInt = 1009;
    public const int DatatypeS7PlusULInt = 1010;
    public const int DatatypeS7PlusInt = 1011;
    public const int DatatypeS7PlusDInt = 1012;
    public const int DatatypeS7PlusLInt = 1013;
    public const int DatatypeS7PlusReal = 1014;
    public const int DatatypeS7PlusLReal = 1015;

    // Standard WinCC OA built-in _AlertClass datapoint names (Priority 40 / 60 / 80)
    public const string DefaultWarningAlertClass = "warning.";
    public const string DefaultAlarmAlertClass = "alert.";
    public const string DefaultDangerAlertClass = "danger.";

    public static int ResolveAddressDatatype(PlcDriverKind driver, string? plcDataType)
    {
        if (driver == PlcDriverKind.OpcUa)
            return DatatypeOpcUaDefault;

        return (plcDataType ?? string.Empty).Trim().ToUpperInvariant() switch
        {
            "BOOL" => DatatypeS7PlusBool,
            "BYTE" => DatatypeS7PlusByte,
            "WORD" => DatatypeS7PlusWord,
            "DWORD" => DatatypeS7PlusDWord,
            "LWORD" => DatatypeS7PlusLWord,
            "USINT" => DatatypeS7PlusUSInt,
            "UINT" => DatatypeS7PlusUInt,
            "UDINT" => DatatypeS7PlusUDInt,
            "ULINT" => DatatypeS7PlusULInt,
            "SINT" or "INT" => DatatypeS7PlusInt,
            "DINT" => DatatypeS7PlusDInt,
            "LINT" => DatatypeS7PlusLInt,
            "REAL" or "FLOAT" => DatatypeS7PlusReal,
            "LREAL" or "DOUBLE" => DatatypeS7PlusLReal,
            _ => DatatypeS7PlusDefault
        };
    }

    public static string ToCtrlDpelConstant(DpElementType type) => type switch
    {
        DpElementType.Struct => "DPEL_STRUCT",
        DpElementType.Bool => "DPEL_BOOL",
        DpElementType.Int => "DPEL_INT",
        DpElementType.Uint => "DPEL_UINT",
        DpElementType.Float => "DPEL_FLOAT",
        DpElementType.String => "DPEL_STRING",
        DpElementType.Time => "DPEL_TIME",
        DpElementType.Bit32 => "DPEL_BIT32",
        DpElementType.Long => "DPEL_LONG",
        DpElementType.Ulong => "DPEL_ULONG",
        DpElementType.TypeRef => "DPEL_TYPEREF",
        _ => "DPEL_STRING"
    };

    public static string ToCtrlDirectionConstant(AddressDirection dir) => dir switch
    {
        AddressDirection.OutputSingle => "DPATTR_ADDR_MODE_OUTPUT_SINGLE",
        AddressDirection.InputSpont => "DPATTR_ADDR_MODE_INPUT_SPONT",
        AddressDirection.InputPoll => "DPATTR_ADDR_MODE_INPUT_POLL",
        AddressDirection.IoSpont => "DPATTR_ADDR_MODE_IO_SPONT",
        AddressDirection.IoPoll => "DPATTR_ADDR_MODE_IO_POLL",
        _ => "DPATTR_ADDR_MODE_INPUT_SPONT"
    };
}

public enum DpElementType
{
    Struct = WinCcOaConstants.DpelStruct,
    Uint = WinCcOaConstants.DpelUint,
    Int = WinCcOaConstants.DpelInt,
    Float = WinCcOaConstants.DpelFloat,
    Bool = WinCcOaConstants.DpelBool,
    Bit32 = WinCcOaConstants.DpelBit32,
    String = WinCcOaConstants.DpelString,
    Time = WinCcOaConstants.DpelTime,
    TypeRef = WinCcOaConstants.DpelTypeRef,
    Long = WinCcOaConstants.DpelLong,
    Ulong = WinCcOaConstants.DpelUlong
}

public enum PlcDriverKind
{
    S7Plus,
    OpcUa
}

public enum AddressDirection
{
    OutputSingle = WinCcOaConstants.AddrModeOutputSingle,
    InputSpont = WinCcOaConstants.AddrModeInputSpont,
    InputPoll = WinCcOaConstants.AddrModeInputPoll,
    IoSpont = WinCcOaConstants.AddrModeIoSpont,
    IoPoll = WinCcOaConstants.AddrModeIoPoll
}

public enum ArchiveSmoothMode
{
    None = 0,
    OldNewComparison = 1,
    DeadbandValue = 2,
    TimeInterval = 3
}

public sealed record DptNode(
    string Name,
    DpElementType ElementType,
    IReadOnlyList<DptNode>? Children = null,
    string? ReferencedTypeName = null);

public sealed record DatapointTypeDefinition(
    string TypeName,
    IReadOnlyList<DptNode> Children);

public sealed record DatapointInstance(
    string DpName,
    string TypeName,
    int Id = 0);

public sealed record CommonMetadataConfig(
    string DpePath,
    string DescriptionEn,
    string? DescriptionTr = null,
    string? Unit = null,
    string? Format = null,
    string? Alias = null);

public sealed record PeripheralAddressConfig(
    string DpePath,
    string TypeName,
    PlcDriverKind Driver,
    int DriverNumber,
    string ConnectionName,
    string Reference,
    AddressDirection Direction,
    string PollOrSubscriptionGroup = "_S7PlusDefault",
    bool Active = true,
    bool LowLevelComparison = true,
    int Datatype = WinCcOaConstants.DatatypeS7PlusDefault);

public sealed record BinaryAlertConfig(
    string DpePath,
    string TypeName,
    bool AlarmOnTrue,
    string AlertClass = WinCcOaConstants.DefaultAlarmAlertClass,
    string OkTextEn = "Normal",
    string AlarmTextEn = "Fault",
    string? OkTextTr = null,
    string? AlarmTextTr = null,
    bool Active = true);

public sealed record AnalogAlertConfig(
    string DpePath,
    string TypeName,
    double? LowLow,
    double? Low,
    double? High,
    double? HighHigh,
    string WarningClass = WinCcOaConstants.DefaultWarningAlertClass,
    string AlarmClass = WinCcOaConstants.DefaultAlarmAlertClass,
    bool Active = true);

public sealed record ArchiveConfig(
    string DpePath,
    string TypeName,
    string ArchiveClass = "_ValueArchive_3",
    ArchiveSmoothMode SmoothMode = ArchiveSmoothMode.OldNewComparison,
    double Deadband = 0.0,
    int MaxIntervalSeconds = 0,
    bool Active = true);

public sealed record RioChannelRecord(
    string StationName,
    int Slot,
    string ModuleType,
    int Channel,
    string TagName,
    string PlcAddress,
    string PlcDataType,
    string DpName,
    string DpTypeName,
    string ValueDpe,
    string? CommandDpe,
    string? Unit,
    string Description,
    double? AlarmLL,
    double? AlarmL,
    double? AlarmH,
    double? AlarmHH,
    bool BinaryAlarmOnTrue,
    bool ArchiveEnabled,
    string DriverReference);

public sealed class WinCcOaProjectModel
{
    public string ProjectName { get; set; } = "S7_1500_WinCcOa";
    public string PlcName { get; set; } = "CPU_1513_1_PN";
    public PlcDriverKind Driver { get; set; } = PlcDriverKind.S7Plus;
    public int DriverNumber { get; set; } = 1;
    public string ConnectionName { get; set; } = "_S7PlusConnection_1";
    public List<DatapointTypeDefinition> DatapointTypes { get; } = [];
    public List<DatapointInstance> Datapoints { get; } = [];
    public List<CommonMetadataConfig> CommonConfigs { get; } = [];
    public List<PeripheralAddressConfig> Addresses { get; } = [];
    public List<BinaryAlertConfig> BinaryAlerts { get; } = [];
    public List<AnalogAlertConfig> AnalogAlerts { get; } = [];
    public List<ArchiveConfig> Archives { get; } = [];
    public List<RioChannelRecord> RioChannels { get; } = [];
}
