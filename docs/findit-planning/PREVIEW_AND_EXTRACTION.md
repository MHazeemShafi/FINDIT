# FindIt — Preview & Content Extraction Specification

---

## 1. Format Support Matrix (MVP)

| Format / Category | Filename Index | Metadata Index | Content Extraction | Searchable Content | Preview Support | Limits & Notes |
|---|---|---|---|---|---|---|
| **Plain Text / Markdown** (`.txt`, `.md`) | Yes | Yes | Streaming UTF-8/BOM `StreamReader` | Yes | Compact & Expanded (raw/formatted text) | Max 10 MB file; max 500 KB extracted text; binary NUL-byte check |
| **Web & Config** (`.html`, `.css`, `.js`, `.ts`, `.jsx`, `.tsx`, `.json`, `.xml`) | Yes | Yes | Streaming text reader (HTML stripped/raw text) | Yes | Compact & Expanded (read-only plain text; **no** HTML execution) | Max 10 MB file; max 500 KB text; scripts never executed |
| **Source Code** (`.py`, `.java`, `.c`, `.cpp`, `.sql`) | Yes | Yes | Streaming text reader | Yes | Compact & Expanded (read-only plain text) | Max 10 MB file; max 500 KB text |
| **PDF** (`.pdf`) | Yes | Yes | `UglyToad.PdfPig` (0.1.16, Apache-2.0) | Yes (embedded text only) | Text-only Compact & Expanded (not visual page render) | Max 50 MB / 500 pages / 15s timeout; scanned PDFs yield 0 text (no OCR in MVP) |
| **Word** (`.docx`) | Yes | Yes | `DocumentFormat.OpenXml` (3.5.1, MIT) | Yes | Text-only Compact & Expanded (paragraphs/tables) | Max 25 MB / 500 KB text; `.doc` (legacy binary) & `.docm` (macros) unsupported in MVP |
| **PowerPoint** (`.pptx`) | Yes | Yes | `DocumentFormat.OpenXml` (3.5.1, MIT) | Yes | Text-only Compact & Expanded (slide text + notes) | Max 50 MB / 300 slides / 500 KB text; no visual slide render |
| **Excel** (`.xlsx`) | Yes | Yes | `DocumentFormat.OpenXml` (3.5.1, MIT) | Yes | Text-only Compact & Expanded (sheet names + cell values) | Max 25 MB / 50 sheets / 100k cells / 500 KB text |
| **Images** (`.png`, `.jpg`, `.jpeg`, `.webp`, `.gif`, `.svg`) | Yes | Yes | **No** (MVP excludes OCR) | Filename + metadata only | Lazy image thumbnail in Compact/Expanded Preview (SVG rendered safely as `<img>` only, never inline script) | Max 25 MB thumbnail decode |
| **Archives / Binaries / Unknown** (`.zip`, `.exe`, `.dll`, etc.) | Yes | Yes | **No** | Filename + metadata only | Unsupported-format fallback (metadata + Open Original) | Excluded from content extraction |

---

## 2. Extraction Safety & Edge Cases

1. **Untrusted Input Isolation:**
   - All files opened with `FileShare.ReadWrite | FileShare.Delete` in **read-only** mode (`FileAccess.Read`).
   - Office macros are never executed (we parse XML streams via `DocumentFormat.OpenXml`, never launching COM Automation / Word / Excel).
   - HTML and SVG previews are never executed as active documents: HTML text is extracted for search and displayed as escaped plain text in preview; SVG previews load strictly via `<img src="...">` with CSP disabling scripts.
2. **Encrypted / Password-Protected Files:**
   - Catch `PdfDocumentEncryptedException` (PdfPig) and encrypted OpenXML package exceptions → mark `content_status = 'failed'`, `content_error_code = 'ENCRYPTED_FILE'`, and surface a clear *"Password-protected file — filename searchable only"* message.
3. **Corrupt / Truncated / Malformed Files:**
   - Catch `IOException`, `XmlException`, `InvalidDataException`, and `OperationCanceledException` per-file so one corrupt document never halts the indexing pipeline.
4. **Zip-Bomb / XML-Bomb Protection (Office Open XML):**
   - Enforce a `CancellationTokenSource` per-file timeout (e.g., `15 seconds`), strict extracted-character cap (`500,000` chars), and `XmlReaderSettings { DtdProcessing = DtdProcessing.Prohibit }` when reading custom XML streams.
5. **Encoding Detection:**
   - Detect UTF-8/UTF-16 BOM; otherwise validate UTF-8 and fall back to Windows-1252/system default only if no binary NUL bytes appear in the first 8 KB.
