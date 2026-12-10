using System.Globalization;
using Avalonia.Media;
using CommunityToolkit.Mvvm.ComponentModel;
using WinCcOa.Toolkit.Tia;

namespace WinCcOa.App.ViewModels;

public sealed partial class ChannelRowViewModel : ObservableObject
{
    private static readonly IBrush BrushDi = new SolidColorBrush(Color.Parse("#2563EB"));
    private static readonly IBrush BrushDq = new SolidColorBrush(Color.Parse("#16A34A"));
    private static readonly IBrush BrushAi = new SolidColorBrush(Color.Parse("#D97706"));
    private static readonly IBrush BrushAq = new SolidColorBrush(Color.Parse("#9333EA"));

    private readonly Action _onChanged;
    private bool _suppressNotify;

    [ObservableProperty] private string _stationName;
    [ObservableProperty] private int _slot;
    [ObservableProperty] private string _moduleType;
    [ObservableProperty] private int _channel;
    [ObservableProperty] private string _tagName;
    [ObservableProperty] private string _plcAddress;
    [ObservableProperty] private string _plcDataType;
    [ObservableProperty] private string _unit;
    [ObservableProperty] private string _alarmLLText;
    [ObservableProperty] private string _alarmLText;
    [ObservableProperty] private string _alarmHText;
    [ObservableProperty] private string _alarmHHText;
    [ObservableProperty] private bool _binaryAlarmOnTrue;
    [ObservableProperty] private bool _archiveEnabled;
    [ObservableProperty] private string _description;
    [ObservableProperty] private string _symbolicPathOverride;

    [ObservableProperty] private string _computedDpName = string.Empty;
    [ObservableProperty] private string _computedDpType = string.Empty;
    [ObservableProperty] private string _computedValueDpe = string.Empty;
    [ObservableProperty] private string _computedDriverReference = string.Empty;

    public ChannelRowViewModel(RioChannelInput input, Action onChanged)
    {
        _onChanged = onChanged;
        _suppressNotify = true;
        _stationName = input.StationName;
        _slot = input.Slot;
        _moduleType = input.ModuleType;
        _channel = input.Channel;
        _tagName = input.TagName;
        _plcAddress = input.PlcAddress;
        _plcDataType = input.PlcDataType;
        _unit = input.Unit ?? string.Empty;
        _alarmLLText = FormatOpt(input.AlarmLL);
        _alarmLText = FormatOpt(input.AlarmL);
        _alarmHText = FormatOpt(input.AlarmH);
        _alarmHHText = FormatOpt(input.AlarmHH);
        _binaryAlarmOnTrue = input.BinaryAlarmOnTrue;
        _archiveEnabled = input.ArchiveEnabled;
        _description = input.Description;
        _symbolicPathOverride = input.SymbolicPathOverride ?? string.Empty;
        _suppressNotify = false;
    }

    public string SignalKind
    {
        get
        {
            string m = ModuleType.Trim().ToUpperInvariant();
            if (m.StartsWith("DQ", StringComparison.Ordinal) || m.StartsWith("DO", StringComparison.Ordinal)) return "DQ";
            if (m.StartsWith("AI", StringComparison.Ordinal)) return "AI";
            if (m.StartsWith("AQ", StringComparison.Ordinal) || m.StartsWith("AO", StringComparison.Ordinal)) return "AQ";
            return "DI";
        }
    }

    public bool IsAnalog => SignalKind is "AI" or "AQ";
    public bool IsDigital => !IsAnalog;

    public IBrush SignalBadgeBrush => SignalKind switch
    {
        "DQ" => BrushDq,
        "AI" => BrushAi,
        "AQ" => BrushAq,
        _ => BrushDi
    };

    public string SlotChannelLabel => $"S{Slot}.CH{Channel:D2}";

    public string AlarmSummary
    {
        get
        {
            if (IsDigital)
                return BinaryAlarmOnTrue ? "Alarm on TRUE" : "-";

            var parts = new List<string>(4);
            if (!string.IsNullOrWhiteSpace(AlarmLLText)) parts.Add($"LL:{AlarmLLText}");
            if (!string.IsNullOrWhiteSpace(AlarmLText)) parts.Add($"L:{AlarmLText}");
            if (!string.IsNullOrWhiteSpace(AlarmHText)) parts.Add($"H:{AlarmHText}");
            if (!string.IsNullOrWhiteSpace(AlarmHHText)) parts.Add($"HH:{AlarmHHText}");
            return parts.Count > 0 ? string.Join(" ", parts) : "-";
        }
    }

    public string ArchiveBadge => ArchiveEnabled ? "Trend" : "-";

    public void RefreshComputedPreview(TiaConversionOptions options)
    {
        var (dpName, dpType, valueDpe, driverRef) = TiaToWinCcOaConverter.PreviewChannelMapping(ToInput(), options);
        ComputedDpName = dpName;
        ComputedDpType = dpType;
        ComputedValueDpe = valueDpe;
        ComputedDriverReference = driverRef;
    }

    public RioChannelInput ToInput() => new(
        StationName: string.IsNullOrWhiteSpace(StationName) ? "RIO_01" : StationName.Trim(),
        Slot: Slot,
        ModuleType: string.IsNullOrWhiteSpace(ModuleType) ? "DI_16x24VDC" : ModuleType.Trim(),
        Channel: Channel,
        TagName: TagName.Trim(),
        PlcAddress: PlcAddress.Trim(),
        PlcDataType: string.IsNullOrWhiteSpace(PlcDataType) ? (IsAnalog ? "Real" : "Bool") : PlcDataType.Trim(),
        Unit: string.IsNullOrWhiteSpace(Unit) ? null : Unit.Trim(),
        AlarmLL: ParseOpt(AlarmLLText),
        AlarmL: ParseOpt(AlarmLText),
        AlarmH: ParseOpt(AlarmHText),
        AlarmHH: ParseOpt(AlarmHHText),
        BinaryAlarmOnTrue: BinaryAlarmOnTrue,
        ArchiveEnabled: ArchiveEnabled,
        Description: Description.Trim(),
        SymbolicPathOverride: string.IsNullOrWhiteSpace(SymbolicPathOverride) ? null : SymbolicPathOverride.Trim());

    private void NotifyRowChanged()
    {
        if (_suppressNotify) return;
        OnPropertyChanged(nameof(SignalKind));
        OnPropertyChanged(nameof(IsAnalog));
        OnPropertyChanged(nameof(IsDigital));
        OnPropertyChanged(nameof(SignalBadgeBrush));
        OnPropertyChanged(nameof(SlotChannelLabel));
        OnPropertyChanged(nameof(AlarmSummary));
        OnPropertyChanged(nameof(ArchiveBadge));
        _onChanged();
    }

    partial void OnStationNameChanged(string value) => NotifyRowChanged();
    partial void OnSlotChanged(int value) => NotifyRowChanged();
    partial void OnModuleTypeChanged(string value) => NotifyRowChanged();
    partial void OnChannelChanged(int value) => NotifyRowChanged();
    partial void OnTagNameChanged(string value) => NotifyRowChanged();
    partial void OnPlcAddressChanged(string value) => NotifyRowChanged();
    partial void OnPlcDataTypeChanged(string value) => NotifyRowChanged();
    partial void OnUnitChanged(string value) => NotifyRowChanged();
    partial void OnAlarmLLTextChanged(string value) => NotifyRowChanged();
    partial void OnAlarmLTextChanged(string value) => NotifyRowChanged();
    partial void OnAlarmHTextChanged(string value) => NotifyRowChanged();
    partial void OnAlarmHHTextChanged(string value) => NotifyRowChanged();
    partial void OnBinaryAlarmOnTrueChanged(bool value) => NotifyRowChanged();
    partial void OnArchiveEnabledChanged(bool value) => NotifyRowChanged();
    partial void OnDescriptionChanged(string value) => NotifyRowChanged();
    partial void OnSymbolicPathOverrideChanged(string value) => NotifyRowChanged();

    private static string FormatOpt(double? val) =>
        val.HasValue ? val.Value.ToString(CultureInfo.InvariantCulture) : string.Empty;

    private static double? ParseOpt(string raw)
    {
        if (string.IsNullOrWhiteSpace(raw)) return null;
        string normalized = raw.Trim().Replace(',', '.');
        return double.TryParse(normalized, NumberStyles.Float, CultureInfo.InvariantCulture, out double v) ? v : null;
    }
}
