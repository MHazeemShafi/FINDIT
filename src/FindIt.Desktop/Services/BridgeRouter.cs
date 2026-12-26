using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Text.Json;
using FindIt.Core;
using FindIt.Core.Contracts;
using FindIt.Core.Logging;
using FindIt.Core.Models;
using FindIt.Indexing;
using FindIt.Search;
using FindIt.Storage;
using FindIt.Storage.Models;
using FindIt.Storage.Repositories;
using FindIt.Windows;
using Microsoft.Win32;

namespace FindIt.Desktop.Services;

public sealed class BridgeRouter
{
    private readonly SettingsStore _settingsStore;
    private readonly HotkeyManager _hotkeyManager;
    private readonly StartupManager _startupManager;
    private readonly DatabaseMigrator _migrator;
    private readonly IndexedLocationRepository _locRepo;
    private readonly FileMetadataRepository _fileRepo;
    private readonly FileContentRepository _contentRepo;
    private readonly IndexingJobRepository _jobRepo;
    private readonly FavoritesRepository _favRepo;
    private readonly RecentSearchesRepository _historyRepo;
    private readonly IndexingOrchestrator _orchestrator;
    private readonly ContentExtractionWorker _extractionWorker;
    private readonly SearchEngine _searchEngine;
    private readonly PreviewService _previewService;
    private readonly IAppLogger _logger;

    private CancellationTokenSource? _activeSearchCts;
    private long _latestQueryId;

    public event Action? HideFloatingRequested;
    public event Action<double, double?>? ResizeFloatingRequested;
    public event Action<string?>? OpenMainRequested;
    public event Action? ShowFloatingRequested;
    public event Action? UiReadyReceived;
    public event Action<bool>? FocusPerfReceived;
    public event Action<AppSettings>? SettingsUpdated;

    public BridgeRouter(
        SettingsStore settingsStore,
        HotkeyManager hotkeyManager,
        StartupManager startupManager,
        DatabaseMigrator migrator,
        IndexedLocationRepository locRepo,
        FileMetadataRepository fileRepo,
        FileContentRepository contentRepo,
        IndexingJobRepository jobRepo,
        FavoritesRepository favRepo,
        RecentSearchesRepository historyRepo,
        IndexingOrchestrator orchestrator,
        ContentExtractionWorker extractionWorker,
        SearchEngine searchEngine,
        PreviewService previewService,
        IAppLogger logger)
    {
        _settingsStore = settingsStore;
        _hotkeyManager = hotkeyManager;
        _startupManager = startupManager;
        _migrator = migrator;
        _locRepo = locRepo;
        _fileRepo = fileRepo;
        _contentRepo = contentRepo;
        _jobRepo = jobRepo;
        _favRepo = favRepo;
        _historyRepo = historyRepo;
        _orchestrator = orchestrator;
        _extractionWorker = extractionWorker;
        _searchEngine = searchEngine;
        _previewService = previewService;
        _logger = logger;
    }

    public async Task<BridgeResponse> HandleMessageAsync(string rawJson)
    {
        if (!BridgeProtocol.TryParseRequest(rawJson, out var req, out var err))
        {
            _logger.Warn("Bridge", err ?? "Rejected invalid message.");
            return BridgeResponse.Fail("unknown", "INVALID_REQUEST", err ?? "Invalid request.");
        }

        try
        {
            return req!.Type switch
            {
                "app.handshake" => BridgeResponse.Success(req.Id, new
                {
                    appVersion = "0.5.0-beta.1",
                    phase = "8",
                    isPortable = AppPaths.IsPortableMode,
                    systemDark = DwmBackdropHelper.IsSystemDarkTheme(),
                    settings = _settingsStore.Current,
                    hotkeyStatus = _hotkeyManager.Status
                }),
                "ui.ready" => HandleUiReady(req.Id),
                "settings.get" => BridgeResponse.Success(req.Id, _settingsStore.Current),
                "settings.update" => HandleSettingsUpdate(req.Id, req.Payload),
                "hotkey.test" => HandleHotkeyTest(req.Id, req.Payload),
                "hotkey.reset" => HandleHotkeyReset(req.Id),
                "window.hideFloating" => HandleHideFloating(req.Id),
                "window.resizeFloating" => HandleResizeFloating(req.Id, req.Payload),
                "window.openMain" => HandleOpenMain(req.Id, req.Payload),
                "perf.focused" => HandlePerfFocused(req.Id, req.Payload),
                "home.stats" => BridgeResponse.Success(req.Id, await _jobRepo.GetHomeStatsAsync(_orchestrator.CurrentStatus.State)),
                "locations.list" => BridgeResponse.Success(req.Id, await _locRepo.ListAsync()),
                "locations.pickFolder" => await HandlePickFolderAsync(req.Id),
                "locations.add" => await HandleAddLocationAsync(req.Id, req.Payload),
                "locations.remove" => await HandleRemoveLocationAsync(req.Id, req.Payload),
                "locations.pause" => await HandleLocationPauseAsync(req.Id, req.Payload, true),
                "locations.resume" => await HandleLocationPauseAsync(req.Id, req.Payload, false),
                "locations.rescan" => await HandleLocationRescanAsync(req.Id, req.Payload, false),
                "locations.rebuild" => await HandleLocationRescanAsync(req.Id, req.Payload, true),
                "files.query" => await HandleFilesQueryAsync(req.Id, req.Payload),
                "indexing.status" => BridgeResponse.Success(req.Id, _orchestrator.CurrentStatus),
                "indexing.pause" => HandleGlobalPause(req.Id, true),
                "indexing.resume" => HandleGlobalPause(req.Id, false),
                "indexing.cancel" => HandleGlobalCancel(req.Id),
                "indexing.events" => BridgeResponse.Success(req.Id, await _jobRepo.GetRecentEventsAsync(60)),
                "file.open" => await HandleOpenFileAsync(req.Id, req.Payload, folderOnly: false),
                "file.openFolder" => await HandleOpenFileAsync(req.Id, req.Payload, folderOnly: true),
                "file.copyPath" => await HandleCopyPathAsync(req.Id, req.Payload),
                "file.showProperties" => await HandleShowPropertiesAsync(req.Id, req.Payload),
                "search.query" => await HandleSearchQueryAsync(req.Id, req.Payload),
                "search.cancel" => HandleSearchCancel(req.Id),
                "preview.load" => await HandlePreviewLoadAsync(req.Id, req.Payload),
                "favorite.toggle" => await HandleFavoriteToggleAsync(req.Id, req.Payload),
                "favorite.list" => BridgeResponse.Success(req.Id, await _favRepo.ListFavoritesAsync()),
                "favorite.clear" => await HandleFavoriteClearAsync(req.Id),
                "history.list" => BridgeResponse.Success(req.Id, await _historyRepo.ListAsync(20)),
                "history.record" => await HandleHistoryRecordAsync(req.Id, req.Payload),
                "history.remove" => await HandleHistoryRemoveAsync(req.Id, req.Payload),
                "history.clear" => await HandleHistoryClearAsync(req.Id),
                "onboarding.commonFolders" => BridgeResponse.Success(req.Id, GetCommonFoldersAndDrives()),
                "onboarding.complete" => HandleOnboardingComplete(req.Id),
                "indexing.retryFailed" => await HandleRetryFailedAsync(req.Id),
                "indexing.clearCompleted" => await HandleClearCompletedJobsAsync(req.Id),
                "indexing.jobs" => BridgeResponse.Success(req.Id, await _jobRepo.ListJobsAsync(25)),
                "storage.info" => BridgeResponse.Success(req.Id, GetStorageInfo()),
                "storage.verify" => await HandleVerifyDbAsync(req.Id),
                "storage.resetIndex" => await HandleResetDbAsync(req.Id, clearAll: false),
                "storage.resetAll" => await HandleResetDbAsync(req.Id, clearAll: true),
                "diagnostics.export" => await HandleExportDiagnosticsAsync(req.Id, req.Payload),
                _ => BridgeResponse.Fail(req.Id, "UNKNOWN_COMMAND", "Unsupported command.")
            };
        }
        catch (OperationCanceledException)
        {
            return BridgeResponse.Fail(req!.Id, "CANCELLED", "Request was superseded.");
        }
        catch (Exception ex)
        {
            _logger.Error("Bridge", $"Command '{req!.Type}' failed.", ex);
            return BridgeResponse.Fail(req.Id, "INTERNAL_ERROR", ex.Message);
        }
    }

    private async Task<BridgeResponse> HandlePickFolderAsync(string id)
    {
        string? picked = await System.Windows.Application.Current.Dispatcher.InvokeAsync(() =>
        {
            var dialog = new OpenFolderDialog
            {
                Title = "Select Folder to Index in FindIt",
                Multiselect = false
            };
            return dialog.ShowDialog() == true ? dialog.FolderName : null;
        });

        return BridgeResponse.Success(id, new { path = picked });
    }

    private async Task<BridgeResponse> HandleAddLocationAsync(string id, JsonElement? payload)
    {
        if (payload is not { ValueKind: JsonValueKind.Object } obj ||
            !obj.TryGetProperty("path", out var pathProp) ||
            string.IsNullOrWhiteSpace(pathProp.GetString()))
        {
            return BridgeResponse.Fail(id, "INVALID_REQUEST", "Folder path is required.");
        }

        string path = pathProp.GetString()!;
        bool isFullDrive = obj.TryGetProperty("isFullDrive", out var fd) && fd.GetBoolean();
        if (!Directory.Exists(path))
        {
            return BridgeResponse.Fail(id, "NOT_FOUND", "The selected folder does not exist.");
        }

        var record = await _orchestrator.AddLocationAsync(path, isFullDrive);
        return BridgeResponse.Success(id, record);
    }

    private async Task<BridgeResponse> HandleRemoveLocationAsync(string id, JsonElement? payload)
    {
        if (!TryGetLong(payload, "locationId", out long locId))
        {
            return BridgeResponse.Fail(id, "INVALID_REQUEST", "locationId is required.");
        }
        await _orchestrator.RemoveLocationAsync(locId);
        return BridgeResponse.Success(id);
    }

    private async Task<BridgeResponse> HandleLocationPauseAsync(string id, JsonElement? payload, bool pause)
    {
        if (!TryGetLong(payload, "locationId", out long locId))
        {
            return BridgeResponse.Fail(id, "INVALID_REQUEST", "locationId is required.");
        }
        await _locRepo.UpdateStatusAsync(locId, pause ? "paused" : "active");
        if (!pause) _orchestrator.EnqueueScan(locId, "rescan");
        return BridgeResponse.Success(id);
    }

    private async Task<BridgeResponse> HandleLocationRescanAsync(string id, JsonElement? payload, bool rebuild)
    {
        if (!TryGetLong(payload, "locationId", out long locId))
        {
            return BridgeResponse.Fail(id, "INVALID_REQUEST", "locationId is required.");
        }
        if (rebuild) await _orchestrator.RebuildLocationAsync(locId);
        else _orchestrator.EnqueueScan(locId, "rescan");
        return BridgeResponse.Success(id);
    }

    private async Task<BridgeResponse> HandleFilesQueryAsync(string id, JsonElement? payload)
    {
        long? locId = TryGetLong(payload, "locationId", out long l) ? l : null;
        string? category = payload is { ValueKind: JsonValueKind.Object } obj && obj.TryGetProperty("category", out var c)
            ? c.GetString()
            : null;
        string sortBy = payload is { ValueKind: JsonValueKind.Object } obj2 && obj2.TryGetProperty("sortBy", out var sb)
            ? sb.GetString() ?? "modified"
            : "modified";
        string sortDir = payload is { ValueKind: JsonValueKind.Object } obj3 && obj3.TryGetProperty("sortDir", out var sd)
            ? sd.GetString() ?? "desc"
            : "desc";
        int offset = payload is { ValueKind: JsonValueKind.Object } obj4 && obj4.TryGetProperty("offset", out var off) && off.TryGetInt32(out int ov)
            ? ov
            : 0;
        int limit = payload is { ValueKind: JsonValueKind.Object } obj5 && obj5.TryGetProperty("limit", out var lim) && lim.TryGetInt32(out int lv)
            ? lv
            : 150;

        var res = await _fileRepo.QueryFilesAsync(new FilesQuery(locId, category, sortBy, sortDir, offset, limit));
        return BridgeResponse.Success(id, res);
    }

    private BridgeResponse HandleGlobalPause(string id, bool pause)
    {
        if (pause) _orchestrator.Pause();
        else _orchestrator.Resume();
        return BridgeResponse.Success(id, _orchestrator.CurrentStatus);
    }

    private BridgeResponse HandleGlobalCancel(string id)
    {
        _orchestrator.CancelActive();
        return BridgeResponse.Success(id, _orchestrator.CurrentStatus);
    }

    private async Task<BridgeResponse> HandleOpenFileAsync(string id, JsonElement? payload, bool folderOnly)
    {
        if (!TryGetLong(payload, "fileId", out long fileId))
        {
            return BridgeResponse.Fail(id, "INVALID_REQUEST", "fileId is required.");
        }

        var file = await _fileRepo.GetByIdAsync(fileId);
        if (file is null || (!File.Exists(file.DisplayPath) && !Directory.Exists(file.DisplayPath)))
        {
            return BridgeResponse.Fail(id, "NOT_FOUND", "File no longer exists on disk.");
        }

        if (folderOnly)
        {
            Process.Start(new ProcessStartInfo("explorer.exe", $"/select,\"{file.DisplayPath}\"")
            {
                UseShellExecute = true
            });
        }
        else
        {
            Process.Start(new ProcessStartInfo(file.DisplayPath) { UseShellExecute = true });
        }

        return BridgeResponse.Success(id);
    }

    private static bool TryGetLong(JsonElement? payload, string prop, out long value)
    {
        value = 0;
        return payload is { ValueKind: JsonValueKind.Object } obj &&
               obj.TryGetProperty(prop, out var el) &&
               el.ValueKind == JsonValueKind.Number &&
               el.TryGetInt64(out value);
    }

    private BridgeResponse HandleUiReady(string id)
    {
        UiReadyReceived?.Invoke();
        return BridgeResponse.Success(id);
    }

    private BridgeResponse HandleHideFloating(string id)
    {
        HideFloatingRequested?.Invoke();
        return BridgeResponse.Success(id);
    }

    private BridgeResponse HandleResizeFloating(string id, JsonElement? payload)
    {
        if (payload is { ValueKind: JsonValueKind.Object } obj &&
            obj.TryGetProperty("height", out var hp) &&
            hp.TryGetDouble(out var h))
        {
            double? w = obj.TryGetProperty("width", out var wp) && wp.TryGetDouble(out var wVal)
                ? wVal
                : null;
            ResizeFloatingRequested?.Invoke(h, w);
        }
        return BridgeResponse.Success(id);
    }

    private async Task<BridgeResponse> HandleSearchQueryAsync(string id, JsonElement? payload)
    {
        if (payload is not { ValueKind: JsonValueKind.Object } obj ||
            !obj.TryGetProperty("rawQuery", out var qp))
        {
            return BridgeResponse.Fail(id, "INVALID_REQUEST", "rawQuery is required.");
        }

        long queryId = obj.TryGetProperty("queryId", out var idp) && idp.TryGetInt64(out var qid)
            ? qid
            : Interlocked.Increment(ref _latestQueryId);
        int limit = obj.TryGetProperty("limit", out var lp) && lp.TryGetInt32(out var lval) ? lval : 50;

        _activeSearchCts?.Cancel();
        _activeSearchCts?.Dispose();
        _activeSearchCts = new CancellationTokenSource(TimeSpan.FromMilliseconds(1500));

        var result = await _searchEngine.SearchAsync(queryId, qp.GetString() ?? string.Empty, limit, _activeSearchCts.Token);
        return BridgeResponse.Success(id, result);
    }

    private BridgeResponse HandleSearchCancel(string id)
    {
        _activeSearchCts?.Cancel();
        return BridgeResponse.Success(id);
    }

    private async Task<BridgeResponse> HandlePreviewLoadAsync(string id, JsonElement? payload)
    {
        if (!TryGetLong(payload, "fileId", out long fileId))
        {
            return BridgeResponse.Fail(id, "INVALID_REQUEST", "fileId is required.");
        }

        string mode = payload is { ValueKind: JsonValueKind.Object } obj &&
                      obj.TryGetProperty("mode", out var mp)
            ? mp.GetString() ?? "compact"
            : "compact";

        var terms = new List<string>();
        if (payload is { ValueKind: JsonValueKind.Object } obj2 &&
            obj2.TryGetProperty("queryTerms", out var tp) &&
            tp.ValueKind == JsonValueKind.Array)
        {
            foreach (var item in tp.EnumerateArray())
            {
                var s = item.GetString();
                if (!string.IsNullOrWhiteSpace(s)) terms.Add(s);
            }
        }

        var preview = await _previewService.LoadPreviewAsync(fileId, mode, terms);
        return preview is null
            ? BridgeResponse.Fail(id, "NOT_FOUND", "Indexed file not found.")
            : BridgeResponse.Success(id, preview);
    }

    private async Task<BridgeResponse> HandleFavoriteToggleAsync(string id, JsonElement? payload)
    {
        if (!TryGetLong(payload, "fileId", out long fileId))
        {
            return BridgeResponse.Fail(id, "INVALID_REQUEST", "fileId is required.");
        }
        bool isFav = payload is { ValueKind: JsonValueKind.Object } obj &&
                     obj.TryGetProperty("isFavorite", out var fp) &&
                     fp.GetBoolean();
        await _favRepo.SetFavoriteAsync(fileId, isFav);
        return BridgeResponse.Success(id, new { fileId, isFavorite = isFav });
    }

    private async Task<BridgeResponse> HandleHistoryRecordAsync(string id, JsonElement? payload)
    {
        if (payload is { ValueKind: JsonValueKind.Object } obj &&
            obj.TryGetProperty("query", out var qp))
        {
            await _historyRepo.RecordAsync(qp.GetString() ?? string.Empty);
        }
        return BridgeResponse.Success(id);
    }

    private async Task<BridgeResponse> HandleHistoryClearAsync(string id)
    {
        await _historyRepo.ClearAsync();
        return BridgeResponse.Success(id);
    }

    private async Task<BridgeResponse> HandleFavoriteClearAsync(string id)
    {
        await _favRepo.ClearAsync();
        return BridgeResponse.Success(id);
    }

    private async Task<BridgeResponse> HandleHistoryRemoveAsync(string id, JsonElement? payload)
    {
        if (!TryGetLong(payload, "historyId", out long historyId))
        {
            return BridgeResponse.Fail(id, "INVALID_REQUEST", "historyId is required.");
        }
        await _historyRepo.RemoveAsync(historyId);
        return BridgeResponse.Success(id);
    }

    private static object GetCommonFoldersAndDrives()
    {
        var folders = new[]
        {
            new { label = "Documents", path = Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments) },
            new { label = "Downloads", path = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "Downloads") },
            new { label = "Desktop", path = Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory) },
            new { label = "Pictures", path = Environment.GetFolderPath(Environment.SpecialFolder.MyPictures) }
        }.Where(f => !string.IsNullOrWhiteSpace(f.path) && Directory.Exists(f.path)).ToArray();

        var drives = DriveInfo.GetDrives()
            .Where(d => d.IsReady && d.DriveType == DriveType.Fixed)
            .Select(d => new
            {
                label = string.IsNullOrWhiteSpace(d.VolumeLabel) ? d.Name : $"{d.VolumeLabel} ({d.Name.TrimEnd('\\')})",
                path = d.RootDirectory.FullName,
                totalGb = Math.Round(d.TotalSize / (1024.0 * 1024 * 1024), 1),
                freeGb = Math.Round(d.AvailableFreeSpace / (1024.0 * 1024 * 1024), 1)
            }).ToArray();

        return new { folders, drives };
    }

    private BridgeResponse HandleOnboardingComplete(string id)
    {
        var next = _settingsStore.Current with { OnboardingCompleted = true };
        _settingsStore.Save(next);
        SettingsUpdated?.Invoke(next);
        return BridgeResponse.Success(id, next);
    }

    private async Task<BridgeResponse> HandleRetryFailedAsync(string id)
    {
        int count = await _contentRepo.RequeueFailedExtractionsAsync();
        if (count > 0) _extractionWorker.TriggerPendingPump();
        return BridgeResponse.Success(id, new { requeued = count });
    }

    private async Task<BridgeResponse> HandleClearCompletedJobsAsync(string id)
    {
        await _jobRepo.ClearCompletedJobsAsync();
        return BridgeResponse.Success(id);
    }

    private static object GetStorageInfo()
    {
        long dbBytes = File.Exists(AppPaths.DatabasePath) ? new FileInfo(AppPaths.DatabasePath).Length : 0;
        long walBytes = File.Exists(AppPaths.DatabasePath + "-wal") ? new FileInfo(AppPaths.DatabasePath + "-wal").Length : 0;
        return new
        {
            dataDirectory = AppPaths.DataDirectory,
            databasePath = AppPaths.DatabasePath,
            databaseBytes = dbBytes + walBytes,
            isPortable = AppPaths.IsPortableMode
        };
    }

    private async Task<BridgeResponse> HandleVerifyDbAsync(string id)
    {
        var (ok, msg) = await _migrator.VerifyIntegrityAsync();
        return BridgeResponse.Success(id, new { ok, message = msg });
    }

    private async Task<BridgeResponse> HandleResetDbAsync(string id, bool clearAll)
    {
        _orchestrator.CancelActive();
        await _migrator.ResetIndexAsync(clearAll);
        return BridgeResponse.Success(id, new { reset = true });
    }

    private async Task<BridgeResponse> HandleExportDiagnosticsAsync(string id, JsonElement? payload)
    {
        bool includePaths = payload is { ValueKind: JsonValueKind.Object } obj &&
                            obj.TryGetProperty("includePaths", out var ip) &&
                            ip.GetBoolean();

        string? targetPath = await System.Windows.Application.Current.Dispatcher.InvokeAsync(() =>
        {
            var dlg = new Microsoft.Win32.SaveFileDialog
            {
                Title = "Export FindIt Diagnostic Report",
                FileName = $"findit-diagnostics-{DateTime.Now:yyyyMMdd-HHmmss}.json",
                Filter = "JSON files (*.json)|*.json"
            };
            return dlg.ShowDialog() == true ? dlg.FileName : null;
        });

        if (string.IsNullOrWhiteSpace(targetPath)) return BridgeResponse.Success(id, new { exported = false });

        var stats = await _jobRepo.GetHomeStatsAsync(_orchestrator.CurrentStatus.State);
        var locs = await _locRepo.ListAsync();
        var report = new
        {
            exportedAtUtc = DateTimeOffset.UtcNow.ToString("O"),
            appVersion = "0.5.0-beta.1",
            osVersion = Environment.OSVersion.VersionString,
            isPortable = AppPaths.IsPortableMode,
            hotkeyRegistered = _hotkeyManager.Status.IsRegistered,
            settings = _settingsStore.Current,
            stats = new
            {
                stats.TotalIndexedFiles,
                stats.IndexedLocationsCount,
                stats.ContentIndexedFiles,
                stats.PendingExtractionFiles,
                stats.FailedExtractionFiles,
                stats.IndexingState
            },
            locations = locs.Select(l => new
            {
                l.Id,
                path = includePaths ? l.RootPath : "<redacted>",
                l.Status,
                l.FileCount,
                l.LastError
            })
        };

        await File.WriteAllTextAsync(targetPath, JsonSerializer.Serialize(report, new JsonSerializerOptions(BridgeJsonOptions.Default) { WriteIndented = true }));
        return BridgeResponse.Success(id, new { exported = true, path = targetPath });
    }

    private async Task<BridgeResponse> HandleCopyPathAsync(string id, JsonElement? payload)
    {
        if (!TryGetLong(payload, "fileId", out long fileId))
        {
            return BridgeResponse.Fail(id, "INVALID_REQUEST", "fileId is required.");
        }
        var file = await _fileRepo.GetByIdAsync(fileId);
        if (file is null) return BridgeResponse.Fail(id, "NOT_FOUND", "File not found.");

        await System.Windows.Application.Current.Dispatcher.InvokeAsync(() =>
        {
            System.Windows.Clipboard.SetText(file.DisplayPath);
        });
        return BridgeResponse.Success(id, new { copied = true });
    }

    private async Task<BridgeResponse> HandleShowPropertiesAsync(string id, JsonElement? payload)
    {
        if (!TryGetLong(payload, "fileId", out long fileId))
        {
            return BridgeResponse.Fail(id, "INVALID_REQUEST", "fileId is required.");
        }
        var file = await _fileRepo.GetByIdAsync(fileId);
        if (file is null || (!File.Exists(file.DisplayPath) && !Directory.Exists(file.DisplayPath)))
        {
            return BridgeResponse.Fail(id, "NOT_FOUND", "File no longer exists on disk.");
        }

        var info = new SHELLEXECUTEINFO
        {
            cbSize = Marshal.SizeOf<SHELLEXECUTEINFO>(),
            lpVerb = "properties",
            lpFile = file.DisplayPath,
            nShow = 5,
            fMask = 0x0000000C
        };
        ShellExecuteEx(ref info);
        return BridgeResponse.Success(id);
    }

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Auto)]
    private struct SHELLEXECUTEINFO
    {
        public int cbSize;
        public uint fMask;
        public IntPtr hwnd;
        [MarshalAs(UnmanagedType.LPTStr)] public string lpVerb;
        [MarshalAs(UnmanagedType.LPTStr)] public string lpFile;
        [MarshalAs(UnmanagedType.LPTStr)] public string lpParameters;
        [MarshalAs(UnmanagedType.LPTStr)] public string lpDirectory;
        public int nShow;
        public IntPtr hInstApp;
        public IntPtr lpIDList;
        [MarshalAs(UnmanagedType.LPTStr)] public string lpClass;
        public IntPtr hkeyClass;
        public uint dwHotKey;
        public IntPtr hIcon;
        public IntPtr hProcess;
    }

    [DllImport("shell32.dll", CharSet = CharSet.Auto)]
    private static extern bool ShellExecuteEx(ref SHELLEXECUTEINFO lpExecInfo);

    private BridgeResponse HandleOpenMain(string id, JsonElement? payload)
    {
        if (payload is { ValueKind: JsonValueKind.Object } obj &&
            obj.TryGetProperty("action", out var act) &&
            act.GetString() == "showFloating")
        {
            ShowFloatingRequested?.Invoke();
            return BridgeResponse.Success(id);
        }

        string? route = null;
        if (payload is { ValueKind: JsonValueKind.Object } rObj &&
            rObj.TryGetProperty("route", out var rp))
        {
            route = rp.GetString();
        }
        OpenMainRequested?.Invoke(route);
        return BridgeResponse.Success(id);
    }

    private BridgeResponse HandlePerfFocused(string id, JsonElement? payload)
    {
        bool hasFocus = payload is { ValueKind: JsonValueKind.Object } obj &&
            obj.TryGetProperty("hasFocus", out var fp) &&
            fp.GetBoolean();
        FocusPerfReceived?.Invoke(hasFocus);
        return BridgeResponse.Success(id);
    }

    private BridgeResponse HandleHotkeyTest(string id, JsonElement? payload)
    {
        if (payload is null) return BridgeResponse.Fail(id, "INVALID_REQUEST", "Missing hotkey payload.");
        var candidate = payload.Value.Deserialize<HotkeyConfig>(BridgeJsonOptions.Default);
        if (candidate is null) return BridgeResponse.Fail(id, "INVALID_REQUEST", "Invalid hotkey payload.");
        var status = _hotkeyManager.TestCandidate(candidate);
        return BridgeResponse.Success(id, status);
    }

    private BridgeResponse HandleHotkeyReset(string id)
    {
        var updated = _settingsStore.Current with { Hotkey = HotkeyConfig.Default };
        _settingsStore.Save(updated);
        var hkStatus = _hotkeyManager.Register(updated.Hotkey);
        SettingsUpdated?.Invoke(updated);
        return BridgeResponse.Success(id, new { settings = updated, hotkeyStatus = hkStatus });
    }

    private BridgeResponse HandleSettingsUpdate(string id, JsonElement? payload)
    {
        if (payload is not { ValueKind: JsonValueKind.Object } obj)
        {
            return BridgeResponse.Fail(id, "INVALID_REQUEST", "Invalid settings patch.");
        }

        var next = _settingsStore.Current;

        if (obj.TryGetProperty("theme", out var th) &&
            Enum.TryParse<ThemePreference>(th.GetString(), ignoreCase: true, out var themeVal))
        {
            next = next with { Theme = themeVal };
        }
        if (obj.TryGetProperty("reducedMotion", out var rm) && rm.ValueKind is JsonValueKind.True or JsonValueKind.False)
            next = next with { ReducedMotion = rm.GetBoolean() };
        if (obj.TryGetProperty("defaultPreviewMode", out var dpm) && dpm.GetString() is string dpmStr)
            next = next with { DefaultPreviewMode = dpmStr };
        if (obj.TryGetProperty("startWithWindows", out var sw) && sw.ValueKind is JsonValueKind.True or JsonValueKind.False)
        {
            next = next with { StartWithWindows = sw.GetBoolean() };
            _startupManager.ApplyStartupSetting(next.StartWithWindows);
        }
        if (obj.TryGetProperty("stayInTray", out var st) && st.ValueKind is JsonValueKind.True or JsonValueKind.False)
            next = next with { StayInTray = st.GetBoolean() };
        if (obj.TryGetProperty("startMinimized", out var sm) && sm.ValueKind is JsonValueKind.True or JsonValueKind.False)
            next = next with { StartMinimized = sm.GetBoolean() };
        if (obj.TryGetProperty("showNotifications", out var sn) && sn.ValueKind is JsonValueKind.True or JsonValueKind.False)
            next = next with { ShowNotifications = sn.GetBoolean() };
        if (obj.TryGetProperty("notifyOnIndexingComplete", out var nic) && nic.ValueKind is JsonValueKind.True or JsonValueKind.False)
            next = next with { NotifyOnIndexingComplete = nic.GetBoolean() };
        if (obj.TryGetProperty("floatingQueryTtlMinutes", out var ttl) && ttl.TryGetInt32(out int ttlVal))
            next = next with { FloatingQueryTtlMinutes = Math.Clamp(ttlVal, 0, 60) };
        if (obj.TryGetProperty("resultLimit", out var rl) && rl.TryGetInt32(out int rlVal))
            next = next with { ResultLimit = Math.Clamp(rlVal, 10, 100) };
        if (obj.TryGetProperty("searchDebounceMs", out var sd) && sd.TryGetInt32(out int sdVal))
            next = next with { SearchDebounceMs = Math.Clamp(sdVal, 20, 300) };
        if (obj.TryGetProperty("enableFuzzyMatching", out var efm) && efm.ValueKind is JsonValueKind.True or JsonValueKind.False)
            next = next with { EnableFuzzyMatching = efm.GetBoolean() };
        if (obj.TryGetProperty("enableContentSearch", out var ecs) && ecs.ValueKind is JsonValueKind.True or JsonValueKind.False)
            next = next with { EnableContentSearch = ecs.GetBoolean() };
        if (obj.TryGetProperty("saveSearchHistory", out var ssh) && ssh.ValueKind is JsonValueKind.True or JsonValueKind.False)
            next = next with { SaveSearchHistory = ssh.GetBoolean() };
        if (obj.TryGetProperty("backgroundIndexingEnabled", out var bie) && bie.ValueKind is JsonValueKind.True or JsonValueKind.False)
            next = next with { BackgroundIndexingEnabled = bie.GetBoolean() };
        if (obj.TryGetProperty("extractionConcurrency", out var ec) && ec.TryGetInt32(out int ecVal))
            next = next with { ExtractionConcurrency = Math.Clamp(ecVal, 1, 4) };
        if (obj.TryGetProperty("reconciliationIntervalHours", out var rih) && rih.TryGetInt32(out int rihVal))
            next = next with { ReconciliationIntervalHours = Math.Clamp(rihVal, 1, 48) };
        if (obj.TryGetProperty("maxExtractFileSizeMb", out var mef) && mef.TryGetInt32(out int mefVal))
            next = next with { MaxExtractFileSizeMb = Math.Clamp(mefVal, 5, 100) };
        if (obj.TryGetProperty("excludedExtensions", out var ee) && ee.GetString() is string eeStr)
            next = next with { ExcludedExtensions = eeStr };
        if (obj.TryGetProperty("excludedFolders", out var ef) && ef.GetString() is string efStr)
            next = next with { ExcludedFolders = efStr };
        if (obj.TryGetProperty("includePathsInDiagnostics", out var ipd) && ipd.ValueKind is JsonValueKind.True or JsonValueKind.False)
            next = next with { IncludePathsInDiagnostics = ipd.GetBoolean() };
        if (obj.TryGetProperty("hotkey", out var hk))
        {
            var newHk = hk.Deserialize<HotkeyConfig>(BridgeJsonOptions.Default);
            if (newHk is not null)
            {
                next = next with { Hotkey = newHk };
                _hotkeyManager.Register(newHk);
            }
        }

        _settingsStore.Save(next);
        SettingsUpdated?.Invoke(next);
        return BridgeResponse.Success(id, new { settings = next, hotkeyStatus = _hotkeyManager.Status });
    }
}
