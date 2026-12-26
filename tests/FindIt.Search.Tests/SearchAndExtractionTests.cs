using System.IO;
using DocumentFormat.OpenXml;
using DocumentFormat.OpenXml.Packaging;
using DocumentFormat.OpenXml.Spreadsheet;
using DocumentFormat.OpenXml.Wordprocessing;
using FindIt.Core.Logging;
using FindIt.Extraction;
using FindIt.Indexing;
using FindIt.Search;
using FindIt.Storage;
using FindIt.Storage.Repositories;
using Microsoft.Data.Sqlite;
using UglyToad.PdfPig.Content;
using UglyToad.PdfPig.Fonts.Standard14Fonts;
using UglyToad.PdfPig.Writer;
using Xunit;
using A = DocumentFormat.OpenXml.Drawing;
using P = DocumentFormat.OpenXml.Presentation;

namespace FindIt.Search.Tests;

public sealed class SearchAndExtractionTests : IDisposable
{
    private readonly string _tempRoot;
    private readonly string _dbPath;
    private readonly SemaphoreSlim _writerLock = new(1, 1);
    private readonly SqliteConnectionFactory _factory;
    private readonly DatabaseMigrator _migrator;
    private readonly IndexedLocationRepository _locRepo;
    private readonly FileMetadataRepository _fileRepo;
    private readonly FileContentRepository _contentRepo;
    private readonly FavoritesRepository _favRepo;
    private readonly RecentSearchesRepository _historyRepo;
    private readonly IndexingJobRepository _jobRepo;
    private readonly ContentExtractorService _extractor = new();
    private readonly SearchEngine _searchEngine;
    private readonly PreviewService _previewService;
    private readonly TestLogger _logger = new();

    public SearchAndExtractionTests()
    {
        _tempRoot = Path.Combine(Path.GetTempPath(), $"findit-search-test-{Guid.NewGuid():N}");
        Directory.CreateDirectory(_tempRoot);
        _dbPath = Path.Combine(_tempRoot, "search.db");

        _factory = new SqliteConnectionFactory(_dbPath);
        _migrator = new DatabaseMigrator(_factory, _logger, _writerLock);
        _migrator.InitializeAndMigrate();

        _locRepo = new IndexedLocationRepository(_factory, _writerLock, _migrator);
        _fileRepo = new FileMetadataRepository(_factory, _writerLock);
        _contentRepo = new FileContentRepository(_factory, _writerLock);
        _favRepo = new FavoritesRepository(_factory, _writerLock);
        _historyRepo = new RecentSearchesRepository(_factory, _writerLock);
        _jobRepo = new IndexingJobRepository(_factory, _writerLock);
        _searchEngine = new SearchEngine(_factory, _favRepo);
        _previewService = new PreviewService(_fileRepo, _contentRepo, _favRepo, _extractor);
    }

    public void Dispose()
    {
        SqliteConnection.ClearAllPools();
        _writerLock.Dispose();
        try { if (Directory.Exists(_tempRoot)) Directory.Delete(_tempRoot, true); } catch { /* ignore */ }
    }

    [Fact]
    public void QueryParser_ParsesOperatorsAndFallsBackOnUnknownPrefix()
    {
        var q = SearchQueryParser.Parse("type:pdf ext:java in:Downloads size:>10MB modified:7d is:favorite content:\"database connection\" http:8080");
        Assert.Equal("document", q.TypeFilter);
        Assert.Equal("java", q.ExtensionFilter);
        Assert.Equal("Downloads", q.LocationFilter);
        Assert.Equal(10L * 1024 * 1024, q.MinSizeBytes);
        Assert.NotNull(q.ModifiedAfterUtcMs);
        Assert.True(q.FavoritesOnly);
        Assert.Contains("database connection", q.ExactPhrases);
        Assert.Contains("http:8080", q.GeneralTerms);
    }

    [Fact]
    public async Task FilenameSearch_RankingTiers_ShortQueries_And_TypoFuzzy()
    {
        string dir = Path.Combine(_tempRoot, "names");
        Directory.CreateDirectory(dir);
        File.WriteAllText(Path.Combine(dir, "report.txt"), "x");
        File.WriteAllText(Path.Combine(dir, "report_2026.txt"), "x");
        File.WriteAllText(Path.Combine(dir, "annual_report_final.txt"), "x");
        File.WriteAllText(Path.Combine(dir, "normalization.md"), "x");
        File.WriteAllText(Path.Combine(dir, "ab.txt"), "x");
        File.WriteAllText(Path.Combine(dir, "résumé_é.txt"), "x");

        await IndexAndExtractDirectoryAsync(dir);

        // Tiering: exact > prefix > substring
        var res = await _searchEngine.SearchAsync(1, "report");
        Assert.True(res.Results.Count >= 3);
        Assert.Equal("report.txt", res.Results[0].FileName);
        Assert.Equal("Exact filename match", res.Results[0].MatchExplanation);
        Assert.Equal("report_2026.txt", res.Results[1].FileName);
        Assert.Equal("Filename starts with query", res.Results[1].MatchExplanation);
        Assert.Equal("annual_report_final.txt", res.Results[2].FileName);
        Assert.Equal("Filename contains query", res.Results[2].MatchExplanation);

        // Short <3 char query fallback
        var shortRes = await _searchEngine.SearchAsync(2, "ab");
        Assert.Contains(shortRes.Results, r => r.FileName == "ab.txt");

        // Typo-tolerant fuzzy match ("normalzation" -> "normalization.md")
        var fuzzyRes = await _searchEngine.SearchAsync(3, "normalzation");
        Assert.Contains(fuzzyRes.Results, r => r.FileName == "normalization.md" && r.MatchExplanation.Contains("fuzzy"));
    }

    [Fact]
    public async Task ContentExtraction_AllFormats_Fts5Search_And_Preview()
    {
        string dir = Path.Combine(_tempRoot, "docs");
        string sub = Path.Combine(dir, "Downloads");
        Directory.CreateDirectory(sub);

        // Text, Markdown, Code, HTML (with script tag that must be stripped)
        File.WriteAllText(Path.Combine(dir, "notes.txt"), "database connection pooling guide");
        File.WriteAllText(Path.Combine(dir, "readme.md"), "# Architecture\nLocal-first search");
        File.WriteAllText(Path.Combine(dir, "Main.java"), "public class Main { void normalizeDatabase() {} }");
        File.WriteAllText(Path.Combine(dir, "script.py"), "def connect_db(): return 'postgresql'");
        File.WriteAllText(Path.Combine(dir, "app.ts"), "export const findIt = true;");
        File.WriteAllText(Path.Combine(dir, "query.sql"), "SELECT * FROM files_name_fts;");
        File.WriteAllText(Path.Combine(dir, "page.html"), "<html><script>alert('xss')</script><body>Safe Body Text</body></html>");
        File.WriteAllText(Path.Combine(dir, "empty.txt"), "");
        File.WriteAllText(Path.Combine(dir, "corrupt.pdf"), "not a real pdf");
        File.WriteAllBytes(Path.Combine(dir, "photo.png"), [0x89, 0x50, 0x4E, 0x47]);

        // Real PDF via PdfPig builder
        string pdfPath = Path.Combine(sub, "db_lecture.pdf");
        CreateSamplePdf(pdfPath, "Boyce-Codd Normal Form and database normalization principles.");

        // Real DOCX, PPTX, XLSX via OpenXML
        CreateSampleDocx(Path.Combine(dir, "proposal.docx"), "Enterprise database connection specification");
        CreateSamplePptx(Path.Combine(dir, "deck.pptx"), "Slide deck covering FindIt architecture");
        CreateSampleXlsx(Path.Combine(dir, "customers.xlsx"), "ContosoEnterprise");

        await IndexAndExtractDirectoryAsync(dir);

        // Exact phrase search
        var phraseRes = await _searchEngine.SearchAsync(10, "content:\"database connection\"");
        Assert.Contains(phraseRes.Results, r => r.FileName == "notes.txt");
        Assert.Contains(phraseRes.Results, r => r.FileName == "proposal.docx");

        // PDF + in:Downloads filter
        var pdfRes = await _searchEngine.SearchAsync(11, "type:pdf in:Downloads normalization");
        Assert.Single(pdfRes.Results);
        Assert.Equal("db_lecture.pdf", pdfRes.Results[0].FileName);

        // PPTX & XLSX
        var pptxRes = await _searchEngine.SearchAsync(12, "FindIt architecture");
        Assert.Contains(pptxRes.Results, r => r.FileName == "deck.pptx");

        var xlsxRes = await _searchEngine.SearchAsync(13, "ContosoEnterprise");
        Assert.Contains(xlsxRes.Results, r => r.FileName == "customers.xlsx");

        // HTML script stripping
        var htmlRes = await _searchEngine.SearchAsync(14, "Safe Body Text");
        Assert.Contains(htmlRes.Results, r => r.FileName == "page.html");
        var xssRes = await _searchEngine.SearchAsync(15, "alert");
        Assert.DoesNotContain(xssRes.Results, r => r.FileName == "page.html");

        // Corrupt PDF did not crash indexer and is still filename-searchable
        var corruptRes = await _searchEngine.SearchAsync(16, "corrupt.pdf");
        Assert.Single(corruptRes.Results);
        Assert.Equal("failed", corruptRes.Results[0].ContentStatus);

        // Compact & Expanded Preview + match navigation spans
        var proposalId = phraseRes.Results.First(r => r.FileName == "proposal.docx").FileId;
        var compact = await _previewService.LoadPreviewAsync(proposalId, "compact", ["database"]);
        Assert.NotNull(compact);
        Assert.Equal("text", compact!.PreviewKind);
        Assert.NotEmpty(compact.Matches);

        var expanded = await _previewService.LoadPreviewAsync(proposalId, "expanded", ["database"]);
        Assert.NotNull(expanded);
        Assert.Contains("Enterprise database connection", expanded!.Text);

        // Image metadata-only fallback
        var imgRes = await _searchEngine.SearchAsync(17, "type:image photo");
        Assert.Single(imgRes.Results);
        var imgPreview = await _previewService.LoadPreviewAsync(imgRes.Results[0].FileId, "compact", []);
        Assert.Equal("unsupported", imgPreview!.PreviewKind);

        // Favorites & Recent Searches persistence
        await _favRepo.SetFavoriteAsync(proposalId, true);
        var favRes = await _searchEngine.SearchAsync(18, "is:favorite");
        Assert.Single(favRes.Results);
        Assert.Equal(proposalId, favRes.Results[0].FileId);

        await _historyRepo.RecordAsync("database normalization");
        var history = await _historyRepo.ListAsync();
        Assert.Contains(history, h => h.Query == "database normalization");

        // Delete file -> FTS5 & metadata cleanup
        await _fileRepo.DeleteByPathOrPrefixAsync(PathNormalizer.ToCanonical(pdfPath));
        var afterDel = await _searchEngine.SearchAsync(19, "Boyce-Codd");
        Assert.DoesNotContain(afterDel.Results, r => r.FileName == "db_lecture.pdf");
    }

    [Fact]
    public async Task BatchedExtraction_And_DatabaseIntegrityVerification_Work()
    {
        string dir = Path.Combine(_tempRoot, "batch_ext");
        Directory.CreateDirectory(dir);
        for (int i = 0; i < 60; i++)
        {
            File.WriteAllText(Path.Combine(dir, $"doc_{i:D2}.txt"), $"batch extraction document {i} findit");
        }

        var scanner = new FilesystemDiscoveryScanner(_fileRepo, _locRepo, _jobRepo, new ExclusionPolicy(), _logger);
        var loc = await _locRepo.AddAsync(PathNormalizer.ToCanonical(dir), "batch_ext", false);
        using var gate = new ManualResetEventSlim(true);
        await scanner.ScanLocationAsync(loc, "initial", gate, _ => { }, CancellationToken.None);

        using var worker = new ContentExtractionWorker(_fileRepo, _contentRepo, _jobRepo, _extractor, _logger);
        worker.Start(gate);

        var sw = System.Diagnostics.Stopwatch.StartNew();
        while (sw.Elapsed.TotalSeconds < 10)
        {
            var stats = await _jobRepo.GetHomeStatsAsync("idle");
            if (stats.ContentIndexedFiles >= 60) break;
            await Task.Delay(50);
        }

        var finalStats = await _jobRepo.GetHomeStatsAsync("idle");
        Assert.Equal(60, finalStats.ContentIndexedFiles);

        var (ok, msg) = await _migrator.VerifyIntegrityAsync();
        Assert.True(ok, msg);

        await _migrator.ResetIndexAsync(clearLocationsAndHistory: false);
        var afterReset = await _jobRepo.GetHomeStatsAsync("idle");
        Assert.Equal(0, afterReset.TotalIndexedFiles);
    }

    private async Task IndexAndExtractDirectoryAsync(string dir)
    {
        var policy = new ExclusionPolicy();
        var scanner = new FilesystemDiscoveryScanner(_fileRepo, _locRepo, _jobRepo, policy, _logger);
        var loc = await _locRepo.AddAsync(PathNormalizer.ToCanonical(dir), Path.GetFileName(dir), false);
        using var gate = new ManualResetEventSlim(true);
        await scanner.ScanLocationAsync(loc, "initial", gate, _ => { }, CancellationToken.None);

        var pendingIds = await _contentRepo.GetPendingExtractionIdsAsync(500);
        foreach (var id in pendingIds)
        {
            var file = await _fileRepo.GetByIdAsync(id);
            if (file is null) continue;
            var res = await _extractor.ExtractAsync(file.DisplayPath, file.Extension, CancellationToken.None);
            await _contentRepo.UpsertContentAsync(id, res.Text, res.ToContentStatus(), res.ErrorCode);
        }
    }

    private static void CreateSamplePdf(string path, string text)
    {
        var builder = new PdfDocumentBuilder();
        var page = builder.AddPage(UglyToad.PdfPig.Content.PageSize.A4);
        var font = builder.AddStandard14Font(Standard14Font.Helvetica);
        page.AddText(text, 12, new UglyToad.PdfPig.Core.PdfPoint(25, 700), font);
        File.WriteAllBytes(path, builder.Build());
    }

    private static void CreateSampleDocx(string path, string text)
    {
        using var doc = WordprocessingDocument.Create(path, WordprocessingDocumentType.Document);
        var main = doc.AddMainDocumentPart();
        main.Document = new Document(new Body(new Paragraph(new DocumentFormat.OpenXml.Wordprocessing.Run(new DocumentFormat.OpenXml.Wordprocessing.Text(text)))));
    }

    private static void CreateSamplePptx(string path, string text)
    {
        using var pres = PresentationDocument.Create(path, PresentationDocumentType.Presentation);
        var presPart = pres.AddPresentationPart();
        presPart.Presentation = new P.Presentation();
        var slidePart = presPart.AddNewPart<SlidePart>();
        slidePart.Slide = new P.Slide(
            new P.CommonSlideData(
                new P.ShapeTree(
                    new P.NonVisualGroupShapeProperties(
                        new P.NonVisualDrawingProperties { Id = 1, Name = "" },
                        new P.NonVisualGroupShapeDrawingProperties(),
                        new P.ApplicationNonVisualDrawingProperties()),
                    new P.GroupShapeProperties(new A.TransformGroup()),
                    new P.Shape(
                        new P.NonVisualShapeProperties(
                            new P.NonVisualDrawingProperties { Id = 2, Name = "Title" },
                            new P.NonVisualShapeDrawingProperties(new A.ShapeLocks { NoGrouping = true }),
                            new P.ApplicationNonVisualDrawingProperties()),
                        new P.ShapeProperties(),
                        new P.TextBody(
                            new A.BodyProperties(),
                            new A.ListStyle(),
                            new A.Paragraph(new A.Run(new A.Text(text))))))));
        presPart.Presentation.SlideIdList = new P.SlideIdList(new P.SlideId { Id = 256, RelationshipId = presPart.GetIdOfPart(slidePart) });
    }

    private static void CreateSampleXlsx(string path, string cellText)
    {
        using var wb = SpreadsheetDocument.Create(path, SpreadsheetDocumentType.Workbook);
        var wbPart = wb.AddWorkbookPart();
        wbPart.Workbook = new Workbook();
        var wsPart = wbPart.AddNewPart<WorksheetPart>();
        wsPart.Worksheet = new Worksheet(
            new SheetData(
                new Row(
                    new Cell { DataType = CellValues.InlineString, InlineString = new InlineString(new DocumentFormat.OpenXml.Spreadsheet.Text(cellText)) })));
        var sheets = wbPart.Workbook.AppendChild(new Sheets());
        sheets.Append(new Sheet { Id = wbPart.GetIdOfPart(wsPart), SheetId = 1, Name = "Summary" });
    }

    private sealed class TestLogger : IAppLogger
    {
        public void Info(string category, string message) { }
        public void Warn(string category, string message) { }
        public void Error(string category, string message, Exception? ex = null) { }
    }
}
