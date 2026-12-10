using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Input.Platform;
using Avalonia.Interactivity;
using Avalonia.Platform.Storage;
using WinCcOa.App.ViewModels;
using WinCcOa.Toolkit.Dpl;

namespace WinCcOa.App.Views;

public sealed partial class MainWindow : Window
{
    public MainWindow()
    {
        InitializeComponent();
        AddHandler(DragDrop.DragOverEvent, OnDragOver);
        AddHandler(DragDrop.DropEvent, OnDrop);
    }

    private MainWindowViewModel? ViewModel => DataContext as MainWindowViewModel;

    private void OnDragOver(object? sender, DragEventArgs e)
    {
        e.DragEffects = e.DataTransfer.TryGetFiles() is { Length: > 0 }
            ? DragDropEffects.Copy
            : DragDropEffects.None;
    }

    private void OnDrop(object? sender, DragEventArgs e)
    {
        if (ViewModel is null) return;
        IStorageItem[]? items = e.DataTransfer.TryGetFiles();
        string? localPath = items?.FirstOrDefault()?.TryGetLocalPath();
        if (string.IsNullOrWhiteSpace(localPath)) return;

        try
        {
            ViewModel.ImportFile(localPath);
        }
        catch (Exception ex)
        {
            ViewModel.StatusMessage = $"Import failed: {ex.Message}";
        }
    }

    private async void OnImportFileClick(object? sender, RoutedEventArgs e)
    {
        if (ViewModel is null) return;
        IReadOnlyList<IStorageFile> files = await StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions
        {
            Title = "Import ET 200SP CSV, TIA Tag Table XML, SCL .db, or WinCC OA .dpl",
            AllowMultiple = false,
            FileTypeFilter =
            [
                new FilePickerFileType("Supported PLC & WinCC OA Files") { Patterns = ["*.csv", "*.xml", "*.db", "*.scl", "*.dpl", "*.ascii"] },
                new FilePickerFileType("ET 200SP I/O CSV") { Patterns = ["*.csv"] },
                new FilePickerFileType("TIA Portal Tag Table XML") { Patterns = ["*.xml"] },
                new FilePickerFileType("TIA Portal SCL Data Block") { Patterns = ["*.db", "*.scl"] },
                new FilePickerFileType("WinCC OA ASCII Dump (.dpl)") { Patterns = ["*.dpl", "*.ascii"] },
                FilePickerFileTypes.All
            ]
        });

        string? path = files.FirstOrDefault()?.TryGetLocalPath();
        if (string.IsNullOrWhiteSpace(path)) return;

        try
        {
            ViewModel.ImportFile(path);
        }
        catch (Exception ex)
        {
            ViewModel.StatusMessage = $"Import failed: {ex.Message}";
        }
    }

    private async void OnSaveCsvClick(object? sender, RoutedEventArgs e)
    {
        if (ViewModel is null) return;
        IStorageFile? file = await StorageProvider.SaveFilePickerAsync(new FilePickerSaveOptions
        {
            Title = "Save Editable ET 200SP Channel List as CSV",
            SuggestedFileName = $"{ViewModel.ProjectName}_io.csv",
            DefaultExtension = "csv",
            FileTypeChoices = [new FilePickerFileType("CSV File") { Patterns = ["*.csv"] }]
        });

        string? path = file?.TryGetLocalPath();
        if (string.IsNullOrWhiteSpace(path)) return;

        try
        {
            ViewModel.SaveChannelsToCsv(path);
        }
        catch (Exception ex)
        {
            ViewModel.StatusMessage = $"Save CSV failed: {ex.Message}";
        }
    }

    private async void OnExportBundleClick(object? sender, RoutedEventArgs e)
    {
        if (ViewModel is null) return;
        IReadOnlyList<IStorageFolder> folders = await StorageProvider.OpenFolderPickerAsync(new FolderPickerOpenOptions
        {
            Title = "Select Output Folder for WinCC OA Bundle (.dpl, .ctl, RIO XML Panels, Checklists)",
            AllowMultiple = false
        });

        string? folderPath = folders.FirstOrDefault()?.TryGetLocalPath();
        if (string.IsNullOrWhiteSpace(folderPath)) return;

        try
        {
            ViewModel.ExportBundle(folderPath);
        }
        catch (Exception ex)
        {
            ViewModel.StatusMessage = $"Export failed: {ex.Message}";
        }
    }

    private void OnLintGeneratedAndJumpClick(object? sender, RoutedEventArgs e)
    {
        if (ViewModel is null) return;
        ViewModel.LoadGeneratedIntoLinter();
        ViewModel.SelectedTabIndex = 3;
    }

    private async void OnOpenDplForLintClick(object? sender, RoutedEventArgs e)
    {
        if (ViewModel is null) return;
        IReadOnlyList<IStorageFile> files = await StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions
        {
            Title = "Open WinCC OA ASCII Manager .dpl File",
            AllowMultiple = false,
            FileTypeFilter =
            [
                new FilePickerFileType("WinCC OA ASCII Dump (.dpl, .ascii)") { Patterns = ["*.dpl", "*.ascii"] },
                FilePickerFileTypes.All
            ]
        });

        string? path = files.FirstOrDefault()?.TryGetLocalPath();
        if (string.IsNullOrWhiteSpace(path)) return;

        try
        {
            ViewModel.ImportFile(path);
        }
        catch (Exception ex)
        {
            ViewModel.StatusMessage = $"Open .dpl failed: {ex.Message}";
        }
    }

    private async void OnSaveFixedDplClick(object? sender, RoutedEventArgs e)
    {
        if (ViewModel is null) return;
        IStorageFile? file = await StorageProvider.SaveFilePickerAsync(new FilePickerSaveOptions
        {
            Title = "Save .dpl File",
            SuggestedFileName = "project_import_fixed.dpl",
            DefaultExtension = "dpl",
            FileTypeChoices = [new FilePickerFileType("WinCC OA DPL") { Patterns = ["*.dpl"] }]
        });

        string? path = file?.TryGetLocalPath();
        if (string.IsNullOrWhiteSpace(path)) return;

        try
        {
            ViewModel.SaveLinterDpl(path);
        }
        catch (Exception ex)
        {
            ViewModel.StatusMessage = $"Save .dpl failed: {ex.Message}";
        }
    }

    private async void OnCopyGeneratedClick(object? sender, RoutedEventArgs e)
    {
        if (ViewModel is null || Clipboard is null) return;
        await Clipboard.SetTextAsync(ViewModel.GeneratedPreviewText);
        ViewModel.StatusMessage = $"Copied {ViewModel.SelectedArtifact?.Key ?? "content"} to clipboard.";
    }

    private async void OnCopyAsciiCmdClick(object? sender, RoutedEventArgs e)
    {
        if (ViewModel is null || Clipboard is null) return;
        await Clipboard.SetTextAsync(ViewModel.WccOaAsciiCommand);
        ViewModel.StatusMessage = "Copied WCCOAascii command to clipboard.";
    }

    private async void OnCopyCtrlCmdClick(object? sender, RoutedEventArgs e)
    {
        if (ViewModel is null || Clipboard is null) return;
        await Clipboard.SetTextAsync(ViewModel.WccOaCtrlCommand);
        ViewModel.StatusMessage = "Copied WCCOActrl command to clipboard.";
    }

    private void OnDiagnosticSelectionChanged(object? sender, SelectionChangedEventArgs e)
    {
        if (ViewModel?.SelectedDiagnostic is not DplDiagnostic diag)
            return;

        string text = LinterEditorBox.Text ?? string.Empty;
        if (string.IsNullOrEmpty(text))
            return;

        int targetLine = Math.Max(1, diag.LineNumber);
        int currentLine = 1;
        int startIndex = 0;

        for (int i = 0; i < text.Length && currentLine < targetLine; i++)
        {
            if (text[i] == '\n')
            {
                currentLine++;
                startIndex = i + 1;
            }
        }

        int endIndex = text.IndexOf('\n', startIndex);
        if (endIndex < 0) endIndex = text.Length;
        if (endIndex > startIndex && text[endIndex - 1] == '\r') endIndex--;

        LinterEditorBox.Focus();
        LinterEditorBox.CaretIndex = startIndex;
        LinterEditorBox.SelectionStart = startIndex;
        LinterEditorBox.SelectionEnd = endIndex;
    }
}
