using System.Collections.ObjectModel;
using System.Text;
using Avalonia.Media;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using WinCcOa.Toolkit.Ctrl;
using WinCcOa.Toolkit.Dpl;
using WinCcOa.Toolkit.Model;
using WinCcOa.Toolkit.Panels;
using WinCcOa.Toolkit.Tia;

namespace WinCcOa.App.ViewModels;

public sealed record GeneratedArtifactItem(string Key, string Label, string Content);

public sealed partial class MainWindowViewModel : ObservableObject
{
    private static readonly IBrush BrushOk = new SolidColorBrush(Color.Parse("#15803D"));
    private static readonly IBrush BrushWarn = new SolidColorBrush(Color.Parse("#B45309"));
    private static readonly IBrush BrushError = new SolidColorBrush(Color.Parse("#B91C1C"));

    private bool _suppressRebuild;
    private WinCcOaProjectModel _currentModel = new();
    private string _generatedDpl = string.Empty;

    public MainWindowViewModel()
    {
        LoadBuiltInCsvSample();
    }

    // --- Project & Driver Settings ---
    [ObservableProperty] private string _projectName = "S7_1513_ET200SP_WinCcOa";
    [ObservableProperty] private string _plcName = "CPU_1513_1_PN";
    [ObservableProperty] private PlcDriverKind _selectedDriver = PlcDriverKind.S7Plus;
    [ObservableProperty] private int _driverNumber = 1;
    [ObservableProperty] private string _connectionName = "_S7Plus_CPU1513";
    [ObservableProperty] private string _pollOrSubscriptionGroup = "_S7PlusDefault";
    [ObservableProperty] private string _opcUaNamespaceIndex = "3";
    [ObservableProperty] private string _symbolicDbPrefix = string.Empty;
    [ObservableProperty] private string _defaultArchiveClass = "_ValueArchive_3";
    [ObservableProperty] private string _defaultWarningClass = WinCcOaConstants.DefaultWarningAlertClass;
    [ObservableProperty] private string _defaultAlarmClass = WinCcOaConstants.DefaultAlarmAlertClass;

    public IReadOnlyList<PlcDriverKind> DriverKinds { get; } = [PlcDriverKind.S7Plus, PlcDriverKind.OpcUa];
    public IReadOnlyList<string> ModuleTypePresets { get; } =
    [
        "DI_16x24VDC",
        "DQ_16x24VDC",
        "AI_8xI",
        "AI_4xRTD",
        "AQ_4xUI",
        "DI",
        "DQ",
        "AI",
        "AQ"
    ];
    public IReadOnlyList<string> DataTypePresets { get; } = ["Bool", "Real", "Int", "DInt", "Word", "UInt"];

    // --- UI Navigation & Status ---
    [ObservableProperty] private int _selectedTabIndex;
    [ObservableProperty] private string _statusMessage = "Ready.";
    [ObservableProperty] private string _sourceBannerText = "Sample loaded: s7_1513_et200sp_rio.csv";
    [ObservableProperty] private string _lastExportDirectory = string.Empty;
    [ObservableProperty] private string _summaryCountsText = string.Empty;
    [ObservableProperty] private string _generatedLintBadgeText = "0 errors";
    [ObservableProperty] private IBrush _generatedLintBadgeBrush = BrushOk;

    // --- Tab 1: Editable Channels ---
    public ObservableCollection<ChannelRowViewModel> AllChannels { get; } = [];
    public ObservableCollection<ChannelRowViewModel> FilteredChannels { get; } = [];
    public ObservableCollection<string> StationFilters { get; } = ["All"];
    public IReadOnlyList<string> KindFilters { get; } = ["All", "DI", "DQ", "AI", "AQ"];

    [ObservableProperty] private ChannelRowViewModel? _selectedChannel;
    [ObservableProperty] private string _searchQuery = string.Empty;
    [ObservableProperty] private string _selectedStationFilter = "All";
    [ObservableProperty] private string _selectedKindFilter = "All";

    // --- Tab 2: Generated Output Preview ---
    public ObservableCollection<GeneratedArtifactItem> GeneratedArtifacts { get; } = [];
    [ObservableProperty] private GeneratedArtifactItem? _selectedArtifact;
    [ObservableProperty] private string _generatedPreviewText = string.Empty;
    [ObservableProperty] private string _generatedPreviewStats = string.Empty;

    // --- Tab 3: Interactive RIO Panel Preview ---
    public ObservableCollection<string> PreviewStations { get; } = [];
    public ObservableCollection<PanelPreviewRowViewModel> PreviewRows { get; } = [];
    [ObservableProperty] private string? _selectedPreviewStation;
    [ObservableProperty] private string _lastSimulatedCtrlAction = "Click a DI/DQ LED, toggle a DQ output, or drag an AI/AQ slider to verify thresholds and CTRL commands.";

    // --- Tab 4: Standalone .dpl Linter & Inspector ---
    [ObservableProperty] private string _linterInputText = string.Empty;
    public ObservableCollection<DplDiagnostic> LintDiagnostics { get; } = [];
    [ObservableProperty] private DplDiagnostic? _selectedDiagnostic;
    [ObservableProperty] private string _lintFormatVersion = "-";
    [ObservableProperty] private int _lintDptCount;
    [ObservableProperty] private int _lintDpCount;
    [ObservableProperty] private int _lintDistribCount;
    [ObservableProperty] private int _lintAddressCount;
    [ObservableProperty] private int _lintAlertCount;
    [ObservableProperty] private int _lintArchiveCount;
    [ObservableProperty] private int _lintErrorCount;
    [ObservableProperty] private int _lintWarningCount;
    [ObservableProperty] private string _lintStatusText = "Not checked";
    [ObservableProperty] private IBrush _lintStatusBrush = BrushOk;

    // --- Tab 5: Usage Guide ---
    [ObservableProperty] private string _wccOaAsciiCommand = string.Empty;
    [ObservableProperty] private string _wccOaCtrlCommand = string.Empty;
    [ObservableProperty] private string _usageGuideText = string.Empty;

    public bool IsOpcUaSelected => SelectedDriver == PlcDriverKind.OpcUa;
    public bool HasSelectedChannel => SelectedChannel is not null;

    public TiaConversionOptions BuildCurrentOptions() => new()
    {
        ProjectName = string.IsNullOrWhiteSpace(ProjectName) ? "S7_1513_ET200SP_WinCcOa" : ProjectName.Trim(),
        PlcName = string.IsNullOrWhiteSpace(PlcName) ? "CPU_1513_1_PN" : PlcName.Trim(),
        Driver = SelectedDriver,
        DriverNumber = Math.Clamp(DriverNumber, 1, 255),
        ConnectionName = string.IsNullOrWhiteSpace(ConnectionName)
            ? (SelectedDriver == PlcDriverKind.S7Plus ? "_S7Plus_CPU1513" : "_OpcUa_CPU1513")
            : ConnectionName.Trim(),
        PollOrSubscriptionGroup = string.IsNullOrWhiteSpace(PollOrSubscriptionGroup)
            ? (SelectedDriver == PlcDriverKind.S7Plus ? "_S7PlusDefault" : "_OpcUaSub_500ms")
            : PollOrSubscriptionGroup.Trim(),
        OpcUaNamespaceIndex = string.IsNullOrWhiteSpace(OpcUaNamespaceIndex) ? "3" : OpcUaNamespaceIndex.Trim(),
        SymbolicDbPrefix = string.IsNullOrWhiteSpace(SymbolicDbPrefix) ? null : SymbolicDbPrefix.Trim(),
        DefaultArchiveClass = string.IsNullOrWhiteSpace(DefaultArchiveClass) ? "_ValueArchive_3" : DefaultArchiveClass.Trim(),
        DefaultWarningClass = string.IsNullOrWhiteSpace(DefaultWarningClass) ? WinCcOaConstants.DefaultWarningAlertClass : DefaultWarningClass.Trim(),
        DefaultAlarmClass = string.IsNullOrWhiteSpace(DefaultAlarmClass) ? WinCcOaConstants.DefaultAlarmAlertClass : DefaultAlarmClass.Trim()
    };

    // --- Settings change hooks ---
    partial void OnProjectNameChanged(string value) => RebuildAll();
    partial void OnPlcNameChanged(string value) => RebuildAll();
    partial void OnDriverNumberChanged(int value) => RebuildAll();
    partial void OnConnectionNameChanged(string value) => RebuildAll();
    partial void OnPollOrSubscriptionGroupChanged(string value) => RebuildAll();
    partial void OnOpcUaNamespaceIndexChanged(string value) => RebuildAll();
    partial void OnSymbolicDbPrefixChanged(string value) => RebuildAll();
    partial void OnDefaultArchiveClassChanged(string value) => RebuildAll();
    partial void OnDefaultWarningClassChanged(string value) => RebuildAll();
    partial void OnDefaultAlarmClassChanged(string value) => RebuildAll();

    partial void OnSelectedDriverChanged(PlcDriverKind value)
    {
        OnPropertyChanged(nameof(IsOpcUaSelected));
        if (_suppressRebuild) return;

        _suppressRebuild = true;
        if (value == PlcDriverKind.OpcUa)
        {
            if (ConnectionName.StartsWith("_S7Plus", StringComparison.OrdinalIgnoreCase))
                ConnectionName = "_OpcUa_CPU1513";
            if (PollOrSubscriptionGroup.StartsWith("_S7Plus", StringComparison.OrdinalIgnoreCase))
                PollOrSubscriptionGroup = "_OpcUaSub_500ms";
        }
        else
        {
            if (ConnectionName.StartsWith("_OpcUa", StringComparison.OrdinalIgnoreCase))
                ConnectionName = "_S7Plus_CPU1513";
            if (PollOrSubscriptionGroup.StartsWith("_OpcUa", StringComparison.OrdinalIgnoreCase))
                PollOrSubscriptionGroup = "_S7PlusDefault";
        }
        _suppressRebuild = false;
        RebuildAll();
    }

    partial void OnSelectedChannelChanged(ChannelRowViewModel? value) => OnPropertyChanged(nameof(HasSelectedChannel));
    partial void OnSearchQueryChanged(string value) => ApplyChannelFilters();
    partial void OnSelectedStationFilterChanged(string value) => ApplyChannelFilters();
    partial void OnSelectedKindFilterChanged(string value) => ApplyChannelFilters();

    partial void OnSelectedArtifactChanged(GeneratedArtifactItem? value)
    {
        if (value is null)
        {
            GeneratedPreviewText = string.Empty;
            GeneratedPreviewStats = string.Empty;
            return;
        }

        GeneratedPreviewText = value.Content;
        int lineCount = value.Content.Count(c => c == '\n') + 1;
        GeneratedPreviewStats = $"{value.Key} — {lineCount} lines · {Encoding.UTF8.GetByteCount(value.Content):N0} bytes";
    }

    partial void OnSelectedPreviewStationChanged(string? value) => RefreshPanelPreviewRows();

    // --- Sample & Project Commands ---
    [RelayCommand]
    public void LoadBuiltInCsvSample()
    {
        string? path = ResolveSamplePath("s7_1513_et200sp_rio.csv");
        string csv = path is not null ? File.ReadAllText(path) : FallbackSampleCsv;

        _suppressRebuild = true;
        SymbolicDbPrefix = string.Empty;
        _suppressRebuild = false;

        LoadChannels(TiaToWinCcOaConverter.ParseEt200SpCsv(csv), "Built-in sample: s7_1513_et200sp_rio.csv (S7-1513 + ET 200SP)");
        StatusMessage = "Loaded S7-1500 / ET 200SP sample CSV (10 channels across RIO_01 and RIO_02).";
    }

    [RelayCommand]
    public void LoadBuiltInXmlSample()
    {
        string? path = ResolveSamplePath("tia_tag_table_sample.xml");
        string xml = path is not null ? File.ReadAllText(path) : FallbackSampleXml;

        _suppressRebuild = true;
        SymbolicDbPrefix = string.Empty;
        _suppressRebuild = false;

        LoadChannels(TiaToWinCcOaConverter.ParseTiaTagTableXml(xml), "Built-in sample: tia_tag_table_sample.xml (TIA Portal Tag Table)");
        StatusMessage = "Loaded TIA Portal Tag Table XML sample.";
    }

    [RelayCommand]
    public void LoadBuiltInSclSample()
    {
        string? path = ResolveSamplePath("db_plant_io.db");
        string scl = path is not null ? File.ReadAllText(path) : FallbackSampleScl;

        var channels = TiaToWinCcOaConverter.ParseSclDataBlock(scl, out string dbName);
        _suppressRebuild = true;
        SymbolicDbPrefix = dbName;
        _suppressRebuild = false;

        LoadChannels(channels, $"Built-in sample: db_plant_io.db (SCL Data Block \"{dbName}\")");
        StatusMessage = $"Loaded SCL Data Block sample ({dbName}, {channels.Count} signals).";
    }

    [RelayCommand]
    public void NewEmptyProject()
    {
        _suppressRebuild = true;
        SymbolicDbPrefix = string.Empty;
        _suppressRebuild = false;

        LoadChannels([], "New empty project");
        AddChannel();
        StatusMessage = "Started a new empty project with 1 starter channel.";
    }

    [RelayCommand]
    public void AddChannel()
    {
        string station = SelectedChannel?.StationName ?? "RIO_01";
        int slot = SelectedChannel?.Slot ?? 1;
        int nextCh = AllChannels.Where(c => c.StationName == station && c.Slot == slot)
            .Select(c => c.Channel).DefaultIfEmpty(-1).Max() + 1;
        int idx = AllChannels.Count + 1;

        var row = new ChannelRowViewModel(new RioChannelInput(
            StationName: station,
            Slot: slot,
            ModuleType: "DI_16x24VDC",
            Channel: nextCh,
            TagName: $"I_Signal_{idx:D2}",
            PlcAddress: $"%I{slot - 1}.{nextCh % 8}",
            PlcDataType: "Bool",
            Unit: null,
            AlarmLL: null,
            AlarmL: null,
            AlarmH: null,
            AlarmHH: null,
            BinaryAlarmOnTrue: false,
            ArchiveEnabled: true,
            Description: $"New Digital Signal {idx:D2}"), OnAnyChannelModified);

        AllChannels.Add(row);
        RebuildAll();
        SelectedChannel = row;
        StatusMessage = $"Added channel {row.TagName}.";
    }

    [RelayCommand]
    public void DuplicateSelectedChannel()
    {
        if (SelectedChannel is null) return;
        var src = SelectedChannel.ToInput();
        var copy = new ChannelRowViewModel(src with
        {
            Channel = src.Channel + 1,
            TagName = $"{src.TagName}_Copy"
        }, OnAnyChannelModified);

        int insertAt = AllChannels.IndexOf(SelectedChannel) + 1;
        AllChannels.Insert(insertAt, copy);
        RebuildAll();
        SelectedChannel = copy;
        StatusMessage = $"Duplicated channel to {copy.TagName}.";
    }

    [RelayCommand]
    public void DeleteSelectedChannel()
    {
        if (SelectedChannel is null) return;
        string name = SelectedChannel.TagName;
        int idx = AllChannels.IndexOf(SelectedChannel);
        AllChannels.Remove(SelectedChannel);
        RebuildAll();
        SelectedChannel = FilteredChannels.Count > 0
            ? FilteredChannels[Math.Clamp(idx, 0, FilteredChannels.Count - 1)]
            : null;
        StatusMessage = $"Deleted channel {name}.";
    }

    [RelayCommand]
    public void EnableArchiveOnAllAnalogs()
    {
        int changed = 0;
        _suppressRebuild = true;
        foreach (var ch in AllChannels.Where(c => c.IsAnalog && !c.ArchiveEnabled))
        {
            ch.ArchiveEnabled = true;
            changed++;
        }
        _suppressRebuild = false;
        RebuildAll();
        StatusMessage = changed > 0
            ? $"Enabled archiving on {changed} analog channel(s)."
            : "All analog channels already have archiving enabled.";
    }

    // --- File I/O ---
    public void ImportFile(string filePath)
    {
        string ext = Path.GetExtension(filePath).ToLowerInvariant();
        string content = File.ReadAllText(filePath);
        string fileName = Path.GetFileName(filePath);

        if (ext is ".dpl" or ".ascii")
        {
            LinterInputText = content;
            RunLinter();
            SelectedTabIndex = 3;
            StatusMessage = $"Loaded {fileName} into .dpl Linter ({LintErrorCount} error(s), {LintWarningCount} warning(s)).";
            return;
        }

        List<RioChannelInput> parsed;
        if (ext == ".xml")
        {
            _suppressRebuild = true;
            SymbolicDbPrefix = string.Empty;
            _suppressRebuild = false;
            parsed = TiaToWinCcOaConverter.ParseTiaTagTableXml(content);
        }
        else if (ext is ".db" or ".scl")
        {
            parsed = TiaToWinCcOaConverter.ParseSclDataBlock(content, out string dbName);
            _suppressRebuild = true;
            SymbolicDbPrefix = dbName;
            _suppressRebuild = false;
        }
        else
        {
            _suppressRebuild = true;
            SymbolicDbPrefix = string.Empty;
            _suppressRebuild = false;
            parsed = TiaToWinCcOaConverter.ParseEt200SpCsv(content);
        }

        LoadChannels(parsed, $"Imported: {fileName} ({parsed.Count} channels)");
        SelectedTabIndex = 0;
        StatusMessage = $"Imported {parsed.Count} channel(s) from {fileName}.";
    }

    public void SaveChannelsToCsv(string filePath)
    {
        string csv = TiaToWinCcOaConverter.ExportToEt200SpCsv(AllChannels.Select(c => c.ToInput()));
        File.WriteAllText(filePath, csv, new UTF8Encoding(encoderShouldEmitUTF8Identifier: false));
        StatusMessage = $"Saved {AllChannels.Count} channels to {Path.GetFileName(filePath)}.";
    }

    public int ExportBundle(string outputDirectory)
    {
        RebuildAll();
        Directory.CreateDirectory(outputDirectory);
        string panelsDir = Path.Combine(outputDirectory, "panels");
        Directory.CreateDirectory(panelsDir);

        int written = 0;
        foreach (var artifact in GeneratedArtifacts)
        {
            string fullPath = Path.Combine(outputDirectory, artifact.Key.Replace('/', Path.DirectorySeparatorChar));
            string? dir = Path.GetDirectoryName(fullPath);
            if (!string.IsNullOrEmpty(dir))
                Directory.CreateDirectory(dir);
            File.WriteAllText(fullPath, artifact.Content, new UTF8Encoding(encoderShouldEmitUTF8Identifier: false));
            written++;
        }

        LastExportDirectory = outputDirectory;
        RefreshUsageGuide();
        StatusMessage = $"Exported {written} WinCC OA files to {outputDirectory}.";
        return written;
    }

    public void SaveLinterDpl(string filePath)
    {
        File.WriteAllText(filePath, LinterInputText, new UTF8Encoding(encoderShouldEmitUTF8Identifier: false));
        StatusMessage = $"Saved .dpl file to {Path.GetFileName(filePath)}.";
    }

    // --- Tab 4: Linter Commands ---
    [RelayCommand]
    public void LoadGeneratedIntoLinter()
    {
        LinterInputText = _generatedDpl;
        RunLinter();
        StatusMessage = "Loaded current generated project_import.dpl into Linter.";
    }

    [RelayCommand]
    public void LoadBrokenSampleDpl()
    {
        LinterInputText = """
            # ascii dump of database
            V 4
            TypeName
            DPT_ET200SP_DI.DPT_ET200SP_DI	1#1
            	State	1#2
            		Value	23#3

            DpName	TypeName	ID
            RIO_01_Pump01	DPT_ET200SP_DI	1001
            RIO_01_Spaces   DPT_ET200SP_DI   1002
            123BadName	DPT_Missing	1003

            Manager/User	ElementName	TypeName	_address.._type	_address.._reference	_address.._poll_group	_address.._connection	_address.._offset	_address.._subindex	_address.._direction	_address.._internal	_address.._lowlevel	_address.._active	_address.._drv_ident
            ASCII (1)/0	RIO_01_Pump01.State.Value	DPT_ET200SP_DI	16	"S7Plus.TagA"	"_S7PlusDefault"	"_S7Plus_1"	0	0	2	0	1	1	"S7PLUS"
            ASCII (1)/0	RIO_01_Spaces.State.Value	DPT_ET200SP_DI	16	"S7Plus.TagA"	"_S7PlusDefault"	"_S7Plus_1"	0	0	2	0	1	1	"S7PLUS"

            Manager/User	ElementName	TypeName	DetailNr	_alert_hdl.._type	_alert_hdl.._l_limit	_alert_hdl.._u_limit	_alert_hdl.._l_incl	_alert_hdl.._u_incl	_alert_hdl.._ok_range	_alert_hdl.._class	_alert_hdl.._text	_alert_hdl.._active
            ASCII (1)/0	RIO_01_AI.Meas.Value	DPT_ET200SP_AI	0	13						""	""	1
            ASCII (1)/0	RIO_01_AI.Meas.Value	DPT_ET200SP_AI	1	4	90	50	1	0	0	"_alert_class.._alert"	LT:1 LANG:10001 "Inverted"	1
            """;
        RunLinter();
        StatusMessage = "Loaded sample broken .dpl to demonstrate OA-DPL-001..009 checks.";
    }

    [RelayCommand]
    public void RunLinter()
    {
        var report = DplLinter.ParseAndLint(LinterInputText ?? string.Empty);

        LintDiagnostics.Clear();
        foreach (var d in report.Diagnostics)
            LintDiagnostics.Add(d);

        LintFormatVersion = report.Summary.FormatVersion ?? "Unknown";
        LintDptCount = report.Summary.DatapointTypes.Count;
        LintDpCount = report.Summary.Datapoints.Count;
        LintDistribCount = report.Summary.DistributionBindings.Count;
        LintAddressCount = report.Summary.PeripheralAddresses.Count;
        LintAlertCount = report.Summary.BinaryAlertCount + report.Summary.AnalogAlertCount;
        LintArchiveCount = report.Summary.ArchiveCount;
        LintErrorCount = report.ErrorCount;
        LintWarningCount = report.WarningCount;

        if (report.ErrorCount > 0)
        {
            LintStatusText = $"{report.ErrorCount} error(s), {report.WarningCount} warning(s)";
            LintStatusBrush = BrushError;
        }
        else if (report.WarningCount > 0)
        {
            LintStatusText = $"0 errors, {report.WarningCount} warning(s)";
            LintStatusBrush = BrushWarn;
        }
        else
        {
            LintStatusText = "VALID — 0 errors, 0 warnings";
            LintStatusBrush = BrushOk;
        }
    }

    [RelayCommand]
    public void FixSpaceDelimiters()
    {
        var (fixedText, count) = DplLinter.FixSpaceDelimiters(LinterInputText ?? string.Empty);
        LinterInputText = fixedText;
        RunLinter();
        StatusMessage = count > 0
            ? $"Converted space delimiters to TABs on {count} line(s) (fixes WCCOAascii Error -14)."
            : "No space-delimited OA-DPL-001 lines found.";
    }

    [RelayCommand]
    private void TriggerStationAlarmsPreview()
    {
        string st = SelectedPreviewStation ?? "RIO_01";
        LastSimulatedCtrlAction = $"CTRL preview: ChildPanelOnCentral(\"vision/aes/AEScreen.pnl\", \"Alarms: {st}*\", makeDynString(\"$filter:{st}*\"));";
    }

    // --- Core Rebuild Pipeline ---
    private void LoadChannels(IEnumerable<RioChannelInput> inputs, string banner)
    {
        _suppressRebuild = true;
        AllChannels.Clear();
        foreach (var input in inputs)
            AllChannels.Add(new ChannelRowViewModel(input, OnAnyChannelModified));
        SourceBannerText = banner;
        SelectedStationFilter = "All";
        SelectedKindFilter = "All";
        SearchQuery = string.Empty;
        _suppressRebuild = false;

        RebuildAll();
        SelectedChannel = FilteredChannels.FirstOrDefault();
        LoadGeneratedIntoLinter();
    }

    private void OnAnyChannelModified()
    {
        if (!_suppressRebuild)
            RebuildAll();
    }

    private void RebuildAll()
    {
        if (_suppressRebuild) return;

        var options = BuildCurrentOptions();
        foreach (var row in AllChannels)
            row.RefreshComputedPreview(options);

        _currentModel = TiaToWinCcOaConverter.BuildProjectModel(AllChannels.Select(r => r.ToInput()), options);
        _generatedDpl = DplWriter.Write(_currentModel);
        string ctrl = CtrlProvisioningGenerator.Generate(_currentModel);
        string checklistMd = RioPanelAndChecklistGenerator.GenerateCommissioningChecklistMarkdown(_currentModel);
        string checklistCsv = RioPanelAndChecklistGenerator.GenerateCommissioningChecklistCsv(_currentModel);

        var lint = DplLinter.ParseAndLint(_generatedDpl);
        if (lint.ErrorCount > 0)
        {
            GeneratedLintBadgeText = $"DPL: {lint.ErrorCount} error(s)";
            GeneratedLintBadgeBrush = BrushError;
        }
        else if (lint.WarningCount > 0)
        {
            GeneratedLintBadgeText = $"DPL: 0 err, {lint.WarningCount} warn";
            GeneratedLintBadgeBrush = BrushWarn;
        }
        else
        {
            GeneratedLintBadgeText = "DPL: VALID (0 errors)";
            GeneratedLintBadgeBrush = BrushOk;
        }

        SummaryCountsText =
            $"{_currentModel.DatapointTypes.Count} DPTs · {_currentModel.Datapoints.Count} DPs · " +
            $"{_currentModel.Addresses.Count} Addrs ({_currentModel.Driver}) · " +
            $"{_currentModel.BinaryAlerts.Count + _currentModel.AnalogAlerts.Count} Alerts · " +
            $"{_currentModel.Archives.Count} Archives";

        string? prevKey = SelectedArtifact?.Key;
        GeneratedArtifacts.Clear();
        GeneratedArtifacts.Add(new GeneratedArtifactItem("project_import.dpl", "project_import.dpl (ASCII Manager V4)", _generatedDpl));
        GeneratedArtifacts.Add(new GeneratedArtifactItem("provision.ctl", "provision.ctl (CTRL Provisioning Script)", ctrl));

        var stations = _currentModel.RioChannels
            .GroupBy(c => c.StationName, StringComparer.OrdinalIgnoreCase)
            .OrderBy(g => g.Key, StringComparer.OrdinalIgnoreCase)
            .ToList();

        foreach (var st in stations)
        {
            string xml = RioPanelAndChecklistGenerator.GenerateStationPanelXml(st.Key, st.ToList());
            string safeKey = $"panels/RIO_{SanitizeFileName(st.Key)}.xml";
            GeneratedArtifacts.Add(new GeneratedArtifactItem(safeKey, $"{safeKey} (GEDI XML Panel)", xml));
        }

        GeneratedArtifacts.Add(new GeneratedArtifactItem("commissioning_checklist.md", "commissioning_checklist.md (FAT/SAT Sheet)", checklistMd));
        GeneratedArtifacts.Add(new GeneratedArtifactItem("commissioning_checklist.csv", "commissioning_checklist.csv (Excel Loop-Check)", checklistCsv));

        SelectedArtifact = GeneratedArtifacts.FirstOrDefault(a => a.Key == prevKey) ?? GeneratedArtifacts.FirstOrDefault();

        // Update station filters
        string prevStationFilter = SelectedStationFilter;
        StationFilters.Clear();
        StationFilters.Add("All");
        foreach (var st in stations)
            StationFilters.Add(st.Key);
        SelectedStationFilter = StationFilters.Contains(prevStationFilter) ? prevStationFilter : "All";

        // Update Panel Preview stations
        string? prevPreviewStation = SelectedPreviewStation;
        PreviewStations.Clear();
        foreach (var st in stations)
            PreviewStations.Add(st.Key);
        SelectedPreviewStation = prevPreviewStation is not null && PreviewStations.Contains(prevPreviewStation)
            ? prevPreviewStation
            : PreviewStations.FirstOrDefault();

        ApplyChannelFilters();
        RefreshPanelPreviewRows();
        RefreshUsageGuide();
    }

    private void ApplyChannelFilters()
    {
        var selectedBefore = SelectedChannel;
        FilteredChannels.Clear();

        string q = SearchQuery.Trim();
        foreach (var ch in AllChannels)
        {
            if (SelectedStationFilter != "All" && !ch.StationName.Equals(SelectedStationFilter, StringComparison.OrdinalIgnoreCase))
                continue;
            if (SelectedKindFilter != "All" && !ch.SignalKind.Equals(SelectedKindFilter, StringComparison.OrdinalIgnoreCase))
                continue;
            if (!string.IsNullOrWhiteSpace(q))
            {
                bool match = ch.TagName.Contains(q, StringComparison.OrdinalIgnoreCase)
                             || ch.PlcAddress.Contains(q, StringComparison.OrdinalIgnoreCase)
                             || ch.Description.Contains(q, StringComparison.OrdinalIgnoreCase)
                             || ch.StationName.Contains(q, StringComparison.OrdinalIgnoreCase)
                             || ch.ComputedDriverReference.Contains(q, StringComparison.OrdinalIgnoreCase);
                if (!match) continue;
            }
            FilteredChannels.Add(ch);
        }

        if (selectedBefore is not null && FilteredChannels.Contains(selectedBefore))
            SelectedChannel = selectedBefore;
        else if (SelectedChannel is null || !FilteredChannels.Contains(SelectedChannel))
            SelectedChannel = FilteredChannels.FirstOrDefault();
    }

    private void RefreshPanelPreviewRows()
    {
        PreviewRows.Clear();
        if (string.IsNullOrWhiteSpace(SelectedPreviewStation))
            return;

        var rows = _currentModel.RioChannels
            .Where(c => c.StationName.Equals(SelectedPreviewStation, StringComparison.OrdinalIgnoreCase))
            .OrderBy(c => c.Slot)
            .ThenBy(c => c.Channel);

        foreach (var ch in rows)
            PreviewRows.Add(new PanelPreviewRowViewModel(ch, msg => LastSimulatedCtrlAction = msg));
    }

    private void RefreshUsageGuide()
    {
        var opts = BuildCurrentOptions();
        string outDir = string.IsNullOrWhiteSpace(LastExportDirectory) ? @"C:\WinCC_OA_Proj\" + opts.ProjectName : LastExportDirectory;

        WccOaAsciiCommand = $"WCCOAascii -proj {opts.ProjectName} -in \"{Path.Combine(outDir, "project_import.dpl")}\"";
        WccOaCtrlCommand = $"WCCOActrl -proj {opts.ProjectName} provision.ctl";

        var sb = new StringBuilder();
        sb.AppendLine("HOW TO USE THIS TOOL IN A REAL SIMATIC WINCC OA PROJECT");
        sb.AppendLine("=======================================================");
        sb.AppendLine();
        sb.AppendLine("1. PREPARE OR IMPORT YOUR PLC I/O LIST");
        sb.AppendLine("   • ET 200SP CSV (.csv): Edit in Excel or directly in Tab 1 (I/O Channels & Alarms).");
        sb.AppendLine("   • TIA Portal Tag Table XML (.xml): Export from TIA Portal PLC Tags -> Import here.");
        sb.AppendLine("   • TIA Portal SCL Data Block (.db): Export DB as source -> Import here (nested STRUCT supported).");
        sb.AppendLine("   • You can also drag and drop any .csv, .xml, .db, or .dpl file onto this window.");
        sb.AppendLine();
        sb.AppendLine("2. CONFIGURE DRIVER & ALARMS (LEFT PANEL + TAB 1)");
        sb.AppendLine($"   • Active Driver: {opts.Driver} | Connection: {opts.ConnectionName} | Driver #{opts.DriverNumber}");
        sb.AppendLine("   • Switch between S7Plus (symbolic) and OPC UA (ns=3;s=...) at any time; all references update live.");
        sb.AppendLine("   • Set LL / L / H / HH thresholds for AI/AQ channels and Alarm-on-TRUE for DI fault bits.");
        sb.AppendLine("   • Verify visual layout and alarm zones in Tab 3 (RIO Panel Preview) before exporting.");
        sb.AppendLine();
        sb.AppendLine("3. EXPORT BUNDLE & DEPLOY INTO WINCC OA");
        sb.AppendLine($"   Target folder: {outDir}");
        sb.AppendLine("   • Option A (Recommended — ASCII Manager V4):");
        sb.AppendLine("     Copy project_import.dpl into <WinCC_OA_Project>\\dplist\\ and run:");
        sb.AppendLine($"       {WccOaAsciiCommand}");
        sb.AppendLine("     (Or open GEDI -> System Management -> Database -> ASCII Manager -> Import.)");
        sb.AppendLine("   • Option B (CTRL Manager Provisioning):");
        sb.AppendLine("     Copy provision.ctl into <WinCC_OA_Project>\\scripts\\ and run:");
        sb.AppendLine($"       {WccOaCtrlCommand}");
        sb.AppendLine("   • ET 200SP Diagnostics & Control Panels:");
        sb.AppendLine("     Copy panels\\RIO_*.xml into <WinCC_OA_Project>\\panels\\ and open in GEDI / Vision.");
        sb.AppendLine("   • Field FAT/SAT Loop-Check:");
        sb.AppendLine("     Open commissioning_checklist.csv in Excel (or commissioning_checklist.md in Git).");
        sb.AppendLine();
        sb.AppendLine("   • Prerequisites inside target WinCC OA project before import:");
        sb.AppendLine($"     - Connection DP '{opts.ConnectionName}' (S7Plus or OPC UA server) must exist.");
        sb.AppendLine($"     - Alert classes '{opts.DefaultWarningClass}' & '{opts.DefaultAlarmClass}' (_AlertClass DPs) and archive class '{opts.DefaultArchiveClass}' must match your project.");
        sb.AppendLine("     - Peripheral transformation codes (_address.._datatype: S7Plus 1001..1015, OPC UA 750) are emitted automatically.");
        sb.AppendLine("     - Tip: Export 1 sample DP via WCCOAascii -out on your target WinCC OA version to verify column order before bulk import.");
        sb.AppendLine();
        sb.AppendLine("4. VALIDATE EXISTING .dpl FILES BEFORE IMPORT (TAB 4)");
        sb.AppendLine("   • Drop any WinCC OA .dpl file to catch space-vs-TAB bugs (WCCOAascii Error -14),");
        sb.AppendLine("     undefined DPTs, duplicate DPs/addresses, missing _distrib/_datatype bindings,");
        sb.AppendLine("     invalid _alert_class..* names, and inverted alarm limits.");
        sb.AppendLine("   • Use 'Fix Space Delimiters' to repair OA-DPL-001 lines automatically.");

        UsageGuideText = sb.ToString();
    }

    private static string? ResolveSamplePath(string fileName)
    {
        string[] candidates =
        [
            Path.Combine(AppContext.BaseDirectory, "samples", fileName),
            Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "..", "..", "samples", fileName)),
            Path.Combine(Directory.GetCurrentDirectory(), "samples", fileName)
        ];
        return candidates.FirstOrDefault(File.Exists);
    }

    private static string SanitizeFileName(string name) =>
        string.Concat(name.Select(c => char.IsLetterOrDigit(c) || c == '_' || c == '-' ? c : '_'));

    private const string FallbackSampleCsv = """
        Station;Slot;ModuleType;Channel;TagName;PlcAddress;DataType;Unit;AlarmLL;AlarmL;AlarmH;AlarmHH;AlarmOnTrue;Archive;Comment
        RIO_01;1;DI_16x24VDC;0;I_Pump01_RunFb;%I0.0;Bool;;;;;;0;1;Pump 01 Contactor Feedback
        RIO_01;1;DI_16x24VDC;1;I_Pump01_Trip;%I0.1;Bool;;;;;;1;1;Pump 01 Thermal Overload Trip
        RIO_01;2;DQ_16x24VDC;0;Q_Pump01_Cmd;%Q0.0;Bool;;;;;;0;1;Pump 01 Start/Stop Command
        RIO_01;3;AI_8xI;0;AI_Tank01_Level;%IW64;Real;%;10;20;85;95;0;1;Tank 01 Level Transmitter
        """;

    private const string FallbackSampleXml = """
        <?xml version="1.0" encoding="utf-8"?>
        <Tagtable name="ET200SP_Tags">
          <Tag type="Bool" addr="%I0.0" remark="Pump 01 Run Feedback">I_Pump01_RunFb</Tag>
          <Tag type="Bool" addr="%Q0.0" remark="Pump 01 Command">Q_Pump01_Cmd</Tag>
          <Tag type="Real" addr="%IW64" remark="Tank 01 Level">AI_Tank01_Level</Tag>
        </Tagtable>
        """;

    private const string FallbackSampleScl = """
        DATA_BLOCK "DB_PlantIO"
        STRUCT
          Pump01 : Struct
            RunFb : Bool; // Pump 01 feedback
            Cmd : Bool; // Pump 01 command
          END_STRUCT;
          Tank01_Level : Real; // Tank 01 level
        END_STRUCT;
        BEGIN
        END_DATA_BLOCK
        """;
}
