using System.Globalization;
using Avalonia.Media;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using WinCcOa.Toolkit.Model;

namespace WinCcOa.App.ViewModels;

public sealed partial class PanelPreviewRowViewModel : ObservableObject
{
    private static readonly IBrush BrushOff = new SolidColorBrush(Color.Parse("#64748B"));
    private static readonly IBrush BrushOn = new SolidColorBrush(Color.Parse("#22C55E"));
    private static readonly IBrush BrushAlarm = new SolidColorBrush(Color.Parse("#DC2626"));
    private static readonly IBrush BrushWarnBg = new SolidColorBrush(Color.Parse("#92400E"));
    private static readonly IBrush BrushAlarmBg = new SolidColorBrush(Color.Parse("#991B1B"));
    private static readonly IBrush BrushOkBg = new SolidColorBrush(Color.Parse("#1E293B"));

    private readonly Action<string> _onSimulatedAction;

    public PanelPreviewRowViewModel(RioChannelRecord ch, Action<string> onSimulatedAction)
    {
        _onSimulatedAction = onSimulatedAction;
        SlotChannel = $"S{ch.Slot}.CH{ch.Channel:D2} [{ch.ModuleType}]";
        PlcAddress = ch.PlcAddress;
        TagAndDescription = $"{ch.TagName} — {ch.Description}";
        ValueDpe = ch.ValueDpe;
        CommandDpe = ch.CommandDpe;
        DpTypeName = ch.DpTypeName;
        Unit = ch.Unit ?? string.Empty;
        ArchiveEnabled = ch.ArchiveEnabled;
        BinaryAlarmOnTrue = ch.BinaryAlarmOnTrue;
        AlarmLL = ch.AlarmLL;
        AlarmL = ch.AlarmL;
        AlarmH = ch.AlarmH;
        AlarmHH = ch.AlarmHH;

        IsAnalog = ch.DpTypeName is "DPT_ET200SP_AI" or "DPT_ET200SP_AQ";
        IsDigital = !IsAnalog;
        IsDq = ch.DpTypeName == "DPT_ET200SP_DQ";
        IsAq = ch.DpTypeName == "DPT_ET200SP_AQ";

        var limits = new[] { ch.AlarmLL, ch.AlarmL, ch.AlarmH, ch.AlarmHH }.Where(x => x.HasValue).Select(x => x!.Value).ToList();
        if (limits.Count > 0)
        {
            double lo = limits.Min();
            double hi = limits.Max();
            double span = Math.Max(10.0, hi - lo);
            SimMin = Math.Floor(Math.Min(0, lo - span * 0.2));
            SimMax = Math.Ceiling(hi + span * 0.25);
            double midLo = ch.AlarmL ?? ch.AlarmLL ?? SimMin;
            double midHi = ch.AlarmH ?? ch.AlarmHH ?? SimMax;
            _analogValue = Math.Round((midLo + midHi) / 2.0, 2);
        }
        else
        {
            SimMin = 0;
            SimMax = 100;
            _analogValue = 25.0;
        }
    }

    public string SlotChannel { get; }
    public string PlcAddress { get; }
    public string TagAndDescription { get; }
    public string ValueDpe { get; }
    public string? CommandDpe { get; }
    public string DpTypeName { get; }
    public string Unit { get; }
    public bool ArchiveEnabled { get; }
    public bool BinaryAlarmOnTrue { get; }
    public double? AlarmLL { get; }
    public double? AlarmL { get; }
    public double? AlarmH { get; }
    public double? AlarmHH { get; }

    public bool IsDigital { get; }
    public bool IsAnalog { get; }
    public bool IsDq { get; }
    public bool IsAq { get; }
    public double SimMin { get; }
    public double SimMax { get; }

    [ObservableProperty] private bool _digitalState;
    [ObservableProperty] private double _analogValue;

    public IBrush LedBrush => !DigitalState ? BrushOff : (BinaryAlarmOnTrue ? BrushAlarm : BrushOn);
    public string DigitalStateLabel => !DigitalState ? "OFF (0)" : (BinaryAlarmOnTrue ? "ALARM (1)" : "ON (1)");

    public string FormattedAnalogValue =>
        string.IsNullOrWhiteSpace(Unit)
            ? AnalogValue.ToString("0.00", CultureInfo.InvariantCulture)
            : $"{AnalogValue.ToString("0.00", CultureInfo.InvariantCulture)} {Unit}";

    public string AnalogZoneLabel
    {
        get
        {
            if (AlarmLL.HasValue && AnalogValue < AlarmLL.Value) return "LL ALARM";
            if (AlarmL.HasValue && AnalogValue < AlarmL.Value) return "L WARN";
            if (AlarmHH.HasValue && AnalogValue >= AlarmHH.Value) return "HH ALARM";
            if (AlarmH.HasValue && AnalogValue >= AlarmH.Value) return "H WARN";
            return "NORMAL";
        }
    }

    public IBrush AnalogZoneBrush => AnalogZoneLabel switch
    {
        "LL ALARM" or "HH ALARM" => BrushAlarmBg,
        "L WARN" or "H WARN" => BrushWarnBg,
        _ => BrushOkBg
    };

    partial void OnDigitalStateChanged(bool value)
    {
        OnPropertyChanged(nameof(LedBrush));
        OnPropertyChanged(nameof(DigitalStateLabel));
    }

    partial void OnAnalogValueChanged(double value)
    {
        OnPropertyChanged(nameof(FormattedAnalogValue));
        OnPropertyChanged(nameof(AnalogZoneLabel));
        OnPropertyChanged(nameof(AnalogZoneBrush));
        if (IsAq && !string.IsNullOrWhiteSpace(CommandDpe))
            _onSimulatedAction($"CTRL preview: dpSet(\"{CommandDpe}\", {value.ToString("0.00", CultureInfo.InvariantCulture)});");
    }

    [RelayCommand]
    private void ToggleDigital()
    {
        DigitalState = !DigitalState;
        if (IsDq && !string.IsNullOrWhiteSpace(CommandDpe))
            _onSimulatedAction($"CTRL preview: dpSet(\"{CommandDpe}\", {(DigitalState ? "TRUE" : "FALSE")});");
        else
            _onSimulatedAction($"Simulated PLC input: {ValueDpe} = {(DigitalState ? "TRUE" : "FALSE")}");
    }

    [RelayCommand]
    private void OpenTrend()
    {
        _onSimulatedAction($"CTRL preview: ChildPanelOnCentral(\"vision/trend/trend.pnl\", \"Trend: {ValueDpe}\", makeDynString(\"$dpe:{ValueDpe}\"));");
    }
}
