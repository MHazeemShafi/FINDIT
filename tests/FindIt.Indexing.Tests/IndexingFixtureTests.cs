using System.IO;
using FindIt.Core.Logging;
using FindIt.Indexing;
using FindIt.Storage;
using FindIt.Storage.Models;
using FindIt.Storage.Repositories;
using Microsoft.Data.Sqlite;
using Xunit;

namespace FindIt.Indexing.Tests;

public sealed class IndexingFixtureTests : IDisposable
{
    private readonly string _tempRoot;
    private readonly string _dbPath;
    private readonly SemaphoreSlim _writerLock = new(1, 1);
    private readonly SqliteConnectionFactory _factory;
    private readonly DatabaseMigrator _migrator;
    private readonly IndexedLocationRepository _locRepo;
    private readonly FileMetadataRepository _fileRepo;
    private readonly IndexingJobRepository _jobRepo;
    private readonly ExclusionPolicy _policy = new();
    private readonly TestLogger _logger = new();

    public IndexingFixtureTests()
    {
        _tempRoot = Path.Combine(Path.GetTempPath(), $"findit-test-{Guid.NewGuid():N}");
        Directory.CreateDirectory(_tempRoot);
        _dbPath = Path.Combine(_tempRoot, "test-index.db");

        _factory = new SqliteConnectionFactory(_dbPath);
        _migrator = new DatabaseMigrator(_factory, _logger, _writerLock);
        _migrator.InitializeAndMigrate();

        _locRepo = new IndexedLocationRepository(_factory, _writerLock, _migrator);
        _fileRepo = new FileMetadataRepository(_factory, _writerLock);
        _jobRepo = new IndexingJobRepository(_factory, _writerLock);
    }

    public void Dispose()
    {
        SqliteConnection.ClearAllPools();
        _writerLock.Dispose();
        try { if (Directory.Exists(_tempRoot)) Directory.Delete(_tempRoot, true); } catch { /* ignore */ }
    }

    [Fact]
    public async Task Discovery_HandlesEmptyNestedUnicodeZeroByteReadOnlyAndLockedFiles()
    {
        string fixtureDir = Path.Combine(_tempRoot, "fixture1");
        string emptySub = Path.Combine(fixtureDir, "empty_sub");
        string nestedSub = Path.Combine(fixtureDir, "a", "b", "c");
        Directory.CreateDirectory(emptySub);
        Directory.CreateDirectory(nestedSub);

        File.WriteAllText(Path.Combine(fixtureDir, "zero.txt"), string.Empty);
        string unicodePath = Path.Combine(nestedSub, "résumé_日本語_📄.pdf");
        File.WriteAllText(unicodePath, "pdf-placeholder");

        string roPath = Path.Combine(fixtureDir, "readonly.cs");
        File.WriteAllText(roPath, "class A {}");
        File.SetAttributes(roPath, FileAttributes.ReadOnly);

        string longName = new string('x', 180) + ".md";
        File.WriteAllText(Path.Combine(nestedSub, longName), "# Long");

        // Duplicate filename in different folders
        File.WriteAllText(Path.Combine(fixtureDir, "notes.txt"), "1");
        File.WriteAllText(Path.Combine(nestedSub, "notes.txt"), "2");

        // Locked file (FileShare.None)
        string lockedPath = Path.Combine(fixtureDir, "locked.docx");
        using var lockStream = new FileStream(lockedPath, FileMode.Create, FileAccess.ReadWrite, FileShare.None);

        var scanner = new FilesystemDiscoveryScanner(_fileRepo, _locRepo, _jobRepo, _policy, _logger);
        var loc = await _locRepo.AddAsync(PathNormalizer.ToCanonical(fixtureDir), "fixture1", false);
        using var gate = new ManualResetEventSlim(true);

        await scanner.ScanLocationAsync(loc, "initial", gate, _ => { }, CancellationToken.None);

        var result = await _fileRepo.QueryFilesAsync(new FilesQuery(LocationId: loc.Id, Limit: 100));
        // 4 subdirs (empty_sub, a, b, c) + 7 files = 11 entries
        Assert.Equal(11, result.TotalCount);
        Assert.Contains(result.Items, f => f.FileName == "résumé_日本語_📄.pdf" && f.Category == "document");
        Assert.Contains(result.Items, f => f.FileName == "zero.txt" && f.SizeBytes == 0);
        Assert.Contains(result.Items, f => f.FileName == "readonly.cs" && f.Category == "code");
        Assert.Contains(result.Items, f => f.FileName == longName);
        Assert.Equal(2, result.Items.Count(f => f.FileName == "notes.txt"));

        // Rescanning must not create duplicate rows
        await scanner.ScanLocationAsync(loc, "rescan", gate, _ => { }, CancellationToken.None);
        var afterRescan = await _fileRepo.QueryFilesAsync(new FilesQuery(LocationId: loc.Id, Limit: 100));
        Assert.Equal(11, afterRescan.TotalCount);

        File.SetAttributes(roPath, FileAttributes.Normal);
    }

    [Fact]
    public async Task Discovery_LargeDirectoryAndExcludedFolders()
    {
        string dir = Path.Combine(_tempRoot, "large");
        string excluded = Path.Combine(dir, "node_modules");
        Directory.CreateDirectory(dir);
        Directory.CreateDirectory(excluded);

        for (int i = 0; i < 650; i++)
        {
            File.WriteAllText(Path.Combine(dir, $"item_{i:D4}.txt"), "data");
        }
        File.WriteAllText(Path.Combine(excluded, "ignored.js"), "ignored");
        File.WriteAllText(Path.Combine(dir, "~$temp.docx"), "lockfile");

        var scanner = new FilesystemDiscoveryScanner(_fileRepo, _locRepo, _jobRepo, _policy, _logger);
        var loc = await _locRepo.AddAsync(PathNormalizer.ToCanonical(dir), "large", false);
        using var gate = new ManualResetEventSlim(true);

        await scanner.ScanLocationAsync(loc, "initial", gate, _ => { }, CancellationToken.None);

        var res = await _fileRepo.QueryFilesAsync(new FilesQuery(LocationId: loc.Id, Limit: 10));
        Assert.Equal(650, res.TotalCount);
    }

    [Fact]
    public async Task Discovery_SkipsSymlinksAndJunctionsWithoutInfiniteLoop()
    {
        string dir = Path.Combine(_tempRoot, "links");
        string sub = Path.Combine(dir, "sub");
        Directory.CreateDirectory(sub);
        File.WriteAllText(Path.Combine(sub, "real.txt"), "ok");

        string junctionPath = Path.Combine(sub, "loop_junction");
        try
        {
            Directory.CreateSymbolicLink(junctionPath, dir);
        }
        catch
        {
            // If OS privilege blocks symlink creation in unprivileged test, skip link assertion gracefully
            return;
        }

        var scanner = new FilesystemDiscoveryScanner(_fileRepo, _locRepo, _jobRepo, _policy, _logger);
        var loc = await _locRepo.AddAsync(PathNormalizer.ToCanonical(dir), "links", false);
        using var gate = new ManualResetEventSlim(true);

        await scanner.ScanLocationAsync(loc, "initial", gate, _ => { }, CancellationToken.None);
        var res = await _fileRepo.QueryFilesAsync(new FilesQuery(LocationId: loc.Id, Limit: 50));
        Assert.Equal(2, res.TotalCount); // sub + real.txt only; loop_junction skipped
    }

    [Fact]
    public async Task Watcher_DetectsCreateModifyRenameMoveAndDelete()
    {
        string dir = Path.Combine(_tempRoot, "watch");
        string sub = Path.Combine(dir, "sub");
        Directory.CreateDirectory(sub);

        var scanner = new FilesystemDiscoveryScanner(_fileRepo, _locRepo, _jobRepo, _policy, _logger);
        using var watcher = new WatcherCoordinator(_fileRepo, _locRepo, _jobRepo, _policy, _logger);
        using var orchestrator = new IndexingOrchestrator(_locRepo, _fileRepo, _jobRepo, scanner, watcher, _logger);
        await orchestrator.StartAsync();

        var loc = await orchestrator.AddLocationAsync(dir, false);
        await Task.Delay(300);

        // Create
        string fileA = Path.Combine(dir, "alpha.txt");
        File.WriteAllText(fileA, "hello");
        await Task.Delay(800);

        var afterCreate = await _fileRepo.QueryFilesAsync(new FilesQuery(LocationId: loc.Id));
        Assert.Contains(afterCreate.Items, f => f.FileName == "alpha.txt");

        // Modify
        File.WriteAllText(fileA, "hello world modified");
        await Task.Delay(800);
        var afterModify = await _fileRepo.QueryFilesAsync(new FilesQuery(LocationId: loc.Id));
        Assert.Contains(afterModify.Items, f => f.FileName == "alpha.txt" && f.SizeBytes > 5);

        // Rename
        string fileB = Path.Combine(dir, "beta.txt");
        File.Move(fileA, fileB);
        await Task.Delay(500);
        var afterRename = await _fileRepo.QueryFilesAsync(new FilesQuery(LocationId: loc.Id));
        Assert.DoesNotContain(afterRename.Items, f => f.FileName == "alpha.txt");
        Assert.Contains(afterRename.Items, f => f.FileName == "beta.txt");

        // Move into sub
        string fileMoved = Path.Combine(sub, "beta.txt");
        File.Move(fileB, fileMoved);
        await Task.Delay(900);
        var afterMove = await _fileRepo.QueryFilesAsync(new FilesQuery(LocationId: loc.Id));
        Assert.Contains(afterMove.Items, f => f.DisplayPath.EndsWith(@"sub\beta.txt", StringComparison.OrdinalIgnoreCase));

        // Delete
        File.Delete(fileMoved);
        await Task.Delay(500);
        var afterDelete = await _fileRepo.QueryFilesAsync(new FilesQuery(LocationId: loc.Id));
        Assert.DoesNotContain(afterDelete.Items, f => f.FileName == "beta.txt");
    }

    [Fact]
    public async Task OverlappingRoots_RemovingOnePreservesSharedFiles()
    {
        string parent = Path.Combine(_tempRoot, "parent");
        string child = Path.Combine(parent, "child");
        Directory.CreateDirectory(child);
        File.WriteAllText(Path.Combine(parent, "top.txt"), "1");
        File.WriteAllText(Path.Combine(child, "nested.txt"), "2");

        var scanner = new FilesystemDiscoveryScanner(_fileRepo, _locRepo, _jobRepo, _policy, _logger);
        var locParent = await _locRepo.AddAsync(PathNormalizer.ToCanonical(parent), "parent", false);
        var locChild = await _locRepo.AddAsync(PathNormalizer.ToCanonical(child), "child", false);
        using var gate = new ManualResetEventSlim(true);

        await scanner.ScanLocationAsync(locParent, "initial", gate, _ => { }, CancellationToken.None);
        await _locRepo.RemoveAsync(locParent.Id);

        var remaining = await _fileRepo.QueryFilesAsync(new FilesQuery(LocationId: locChild.Id));
        Assert.Contains(remaining.Items, f => f.FileName == "nested.txt");
    }

    [Fact]
    public async Task RestartRecovery_And_CorruptDatabaseRebuild()
    {
        string dir = Path.Combine(_tempRoot, "recovery");
        Directory.CreateDirectory(dir);
        File.WriteAllText(Path.Combine(dir, "keep.txt"), "keep");

        var loc = await _locRepo.AddAsync(PathNormalizer.ToCanonical(dir), "recovery", false);
        long jobId = await _jobRepo.CreateJobAsync(loc.Id, "initial");
        Assert.True(jobId > 0);

        // Simulate restart recovery of interrupted job
        var interrupted = await _jobRepo.RecoverInterruptedJobsAsync();
        Assert.Contains(loc.Id, interrupted);

        // Simulate corrupt DB file and verify DatabaseMigrator rebuilds + restores locations
        SqliteConnection.ClearAllPools();
        File.WriteAllBytes(_dbPath, new byte[128]); // corrupt header
        var recoveredMigrator = new DatabaseMigrator(_factory, _logger, _writerLock);
        recoveredMigrator.InitializeAndMigrate();

        Assert.True(recoveredMigrator.NeedsRecovery);
        var restoredLocs = await _locRepo.ListAsync();
        Assert.Contains(restoredLocs, l => l.RootPath == PathNormalizer.ToCanonical(dir));
    }

    private sealed class TestLogger : IAppLogger
    {
        public void Info(string category, string message) { }
        public void Warn(string category, string message) { }
        public void Error(string category, string message, Exception? ex = null) { }
    }
}
