using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Security.Cryptography;
using System.Threading;
using System.Threading.Tasks;
using Avalonia.Media.Imaging;
using Polymerium.Avalonia.Models;

namespace Polymerium.Avalonia.Utilities;

public static class WorkspacePreviewHelper
{
    public const long MAX_TEXT_PREVIEW_BYTES = 1024 * 1024;
    private const int BINARY_PROBE_BYTES = 8192;
    private const int MAX_ARCHIVE_DIFF_ENTRIES = 400;

    private static readonly HashSet<string> ImageExtensions = new(StringComparer.OrdinalIgnoreCase)
    {
        ".png",
        ".jpg",
        ".jpeg",
        ".webp",
        ".bmp",
        ".gif"
    };

    private static readonly HashSet<string> ArchiveExtensions = new(StringComparer.OrdinalIgnoreCase)
    {
        ".zip",
        ".jar",
        ".mrpack",
        ".litemod"
    };

    private static readonly HashSet<string> KnownBinaryExtensions = new(StringComparer.OrdinalIgnoreCase)
    {
        ".nbt",
        ".dat",
        ".dat_old",
        ".mca",
        ".mcr",
        ".ogg",
        ".wav",
        ".mp3",
        ".flac",
        ".ttf",
        ".otf",
        ".woff",
        ".woff2",
        ".class",
        ".dll",
        ".exe",
        ".so",
        ".dylib",
        ".bin",
        ".db",
        ".sqlite",
        ".sqlite3",
        ".gz",
        ".xz",
        ".bz2",
        ".7z",
        ".rar",
        ".pdf",
        ".ico",
        ".icns",
        ".schematic",
        ".schem",
        ".litematic"
    };

    public static Task<WorkspacePreviewResult> LoadDiffAsync(
        string? livePath,
        string? importPath,
        bool forceLargeText = false,
        CancellationToken token = default) =>
        Task.Run(() => LoadDiffCore(livePath, importPath, forceLargeText, token), token);

    public static Task<WorkspacePreviewResult> LoadSingleFileAsync(
        string path,
        bool forceLargeText = false,
        CancellationToken token = default) =>
        Task.Run(() => LoadSingleCore(path, forceLargeText, token), token);

    private static WorkspacePreviewResult LoadDiffCore(
        string? livePath,
        string? importPath,
        bool forceLargeText,
        CancellationToken token)
    {
        try
        {
            var hasLive = !string.IsNullOrEmpty(livePath) && File.Exists(livePath);
            var hasImport = !string.IsNullOrEmpty(importPath) && File.Exists(importPath);
            var liveSize = hasLive ? new FileInfo(livePath!).Length : 0;
            var importSize = hasImport ? new FileInfo(importPath!).Length : 0;
            var ext = Path.GetExtension(hasLive ? livePath! : importPath ?? string.Empty);

            if (ImageExtensions.Contains(ext))
            {
                return BuildImageComparison(hasLive ? livePath : null, hasImport ? importPath : null, liveSize, importSize);
            }

            if (ArchiveExtensions.Contains(ext))
            {
                return BuildArchiveDiff(hasLive ? livePath : null, hasImport ? importPath : null, liveSize, importSize, token);
            }

            var isBinary = KnownBinaryExtensions.Contains(ext)
                        || (hasLive && IsBinaryFile(livePath!))
                        || (hasImport && IsBinaryFile(importPath!));

            if (isBinary)
            {
                return BuildBinarySummary(hasLive ? livePath : null, hasImport ? importPath : null, liveSize, importSize);
            }

            if (!forceLargeText && (liveSize > MAX_TEXT_PREVIEW_BYTES || importSize > MAX_TEXT_PREVIEW_BYTES))
            {
                return new WorkspacePreviewResult.LargeFile
                {
                    LiveSize = liveSize,
                    ImportSize = importSize,
                    LivePath = hasLive ? livePath : null,
                    ImportPath = hasImport ? importPath : null,
                    IsLikelyText = true
                };
            }

            token.ThrowIfCancellationRequested();
            var liveText = hasLive ? File.ReadAllText(livePath!) : null;
            token.ThrowIfCancellationRequested();
            var importText = hasImport ? File.ReadAllText(importPath!) : null;

            return new WorkspacePreviewResult.TextDiff
            {
                LiveText = liveText,
                ImportText = importText,
                Language = ResolveCodeLanguage(ext)
            };
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch (Exception ex)
        {
            return new WorkspacePreviewResult.Error { Message = ex.Message };
        }
    }

    private static WorkspacePreviewResult LoadSingleCore(
        string path,
        bool forceLargeText,
        CancellationToken token)
    {
        try
        {
            if (!File.Exists(path))
            {
                return new WorkspacePreviewResult.Error { Message = "File not found." };
            }

            var size = new FileInfo(path).Length;
            var ext = Path.GetExtension(path);

            if (ImageExtensions.Contains(ext))
            {
                return BuildImageComparison(path, null, size, 0);
            }

            if (ArchiveExtensions.Contains(ext))
            {
                return BuildArchiveDiff(path, null, size, 0, token);
            }

            if (KnownBinaryExtensions.Contains(ext) || IsBinaryFile(path))
            {
                return BuildBinarySummary(path, null, size, 0);
            }

            if (!forceLargeText && size > MAX_TEXT_PREVIEW_BYTES)
            {
                return new WorkspacePreviewResult.LargeFile
                {
                    LiveSize = size,
                    ImportSize = 0,
                    LivePath = path,
                    ImportPath = null,
                    IsLikelyText = true
                };
            }

            token.ThrowIfCancellationRequested();
            var text = File.ReadAllText(path);
            return new WorkspacePreviewResult.TextSingle
            {
                Text = text,
                Language = ResolveCodeLanguage(ext),
                FileSize = size
            };
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch (Exception ex)
        {
            return new WorkspacePreviewResult.Error { Message = ex.Message };
        }
    }

    private static WorkspacePreviewResult BuildImageComparison(
        string? livePath,
        string? importPath,
        long liveSize,
        long importSize)
    {
        Bitmap? liveBitmap = null;
        Bitmap? importBitmap = null;
        try
        {
            if (livePath is not null)
            {
                using var stream = File.OpenRead(livePath);
                liveBitmap = new Bitmap(stream);
            }

            if (importPath is not null)
            {
                using var stream = File.OpenRead(importPath);
                importBitmap = new Bitmap(stream);
            }

            return new WorkspacePreviewResult.ImageComparison
            {
                LiveImage = liveBitmap,
                ImportImage = importBitmap,
                LiveWidth = liveBitmap?.PixelSize.Width ?? 0,
                LiveHeight = liveBitmap?.PixelSize.Height ?? 0,
                ImportWidth = importBitmap?.PixelSize.Width ?? 0,
                ImportHeight = importBitmap?.PixelSize.Height ?? 0,
                LiveSize = liveSize,
                ImportSize = importSize
            };
        }
        catch
        {
            liveBitmap?.Dispose();
            importBitmap?.Dispose();
            return BuildBinarySummary(livePath, importPath, liveSize, importSize);
        }
    }

    private static WorkspacePreviewResult BuildArchiveDiff(
        string? livePath,
        string? importPath,
        long liveSize,
        long importSize,
        CancellationToken token)
    {
        try
        {
            var liveEntries = ReadArchiveIndex(livePath);
            var importEntries = ReadArchiveIndex(importPath);
            var allPaths = new HashSet<string>(liveEntries.Keys, StringComparer.Ordinal);
            allPaths.UnionWith(importEntries.Keys);

            var added = 0;
            var removed = 0;
            var modified = 0;
            var unchanged = 0;
            var diffEntries = new List<WorkspacePreviewResult.ArchiveDiffEntry>();

            foreach (var entryPath in allPaths.OrderBy(x => x, StringComparer.OrdinalIgnoreCase))
            {
                token.ThrowIfCancellationRequested();
                var inLive = liveEntries.TryGetValue(entryPath, out var liveMeta);
                var inImport = importEntries.TryGetValue(entryPath, out var importMeta);

                if (inLive && !inImport)
                {
                    added++;
                    if (diffEntries.Count < MAX_ARCHIVE_DIFF_ENTRIES)
                    {
                        diffEntries.Add(new(entryPath,
                                            WorkspacePreviewResult.ArchiveEntryChangeKind.Added,
                                            liveMeta.Length,
                                            0));
                    }
                }
                else if (!inLive && inImport)
                {
                    removed++;
                    if (diffEntries.Count < MAX_ARCHIVE_DIFF_ENTRIES)
                    {
                        diffEntries.Add(new(entryPath,
                                            WorkspacePreviewResult.ArchiveEntryChangeKind.Removed,
                                            0,
                                            importMeta.Length));
                    }
                }
                else if (liveMeta.Crc32 != importMeta.Crc32 || liveMeta.Length != importMeta.Length)
                {
                    modified++;
                    if (diffEntries.Count < MAX_ARCHIVE_DIFF_ENTRIES)
                    {
                        diffEntries.Add(new(entryPath,
                                            WorkspacePreviewResult.ArchiveEntryChangeKind.Modified,
                                            liveMeta.Length,
                                            importMeta.Length));
                    }
                }
                else
                {
                    unchanged++;
                }
            }

            return new WorkspacePreviewResult.ArchiveDiff
            {
                Entries = diffEntries,
                AddedCount = added,
                RemovedCount = removed,
                ModifiedCount = modified,
                UnchangedCount = unchanged,
                LiveSize = liveSize,
                ImportSize = importSize
            };
        }
        catch
        {
            return BuildBinarySummary(livePath, importPath, liveSize, importSize);
        }
    }

    private static Dictionary<string, (long Length, uint Crc32)> ReadArchiveIndex(string? path)
    {
        var result = new Dictionary<string, (long Length, uint Crc32)>(StringComparer.Ordinal);
        if (string.IsNullOrEmpty(path) || !File.Exists(path))
        {
            return result;
        }

        using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
        using var archive = new ZipArchive(stream, ZipArchiveMode.Read, leaveOpen: false);
        foreach (var entry in archive.Entries)
        {
            if (entry.FullName.EndsWith('/'))
            {
                continue;
            }

            result[entry.FullName] = (entry.Length, entry.Crc32);
        }

        return result;
    }

    private static WorkspacePreviewResult.BinarySummary BuildBinarySummary(
        string? livePath,
        string? importPath,
        long liveSize,
        long importSize) =>
        new()
        {
            LiveSize = liveSize,
            ImportSize = importSize,
            LiveHashPrefix = ComputeShortHash(livePath, liveSize),
            ImportHashPrefix = ComputeShortHash(importPath, importSize),
            LivePath = livePath,
            ImportPath = importPath
        };

    private static string? ComputeShortHash(string? path, long size)
    {
        if (string.IsNullOrEmpty(path) || !File.Exists(path) || size > 64 * 1024 * 1024)
        {
            return null;
        }

        try
        {
            using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
            var hash = SHA256.HashData(stream);
            return Convert.ToHexStringLower(hash.AsSpan(0, 6));
        }
        catch
        {
            return null;
        }
    }

    private static bool IsBinaryFile(string path)
    {
        try
        {
            using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
            Span<byte> buffer = stackalloc byte[BINARY_PROBE_BYTES];
            var read = stream.Read(buffer);
            if (read == 0)
            {
                return false;
            }

            var controlCount = 0;
            for (var i = 0; i < read; i++)
            {
                var b = buffer[i];
                if (b == 0)
                {
                    return true;
                }

                if (b < 0x20 && b is not ((byte)'\t' or (byte)'\n' or (byte)'\r' or 0x0C))
                {
                    controlCount++;
                }
            }

            return (double)controlCount / read > 0.15;
        }
        catch
        {
            return true;
        }
    }

    private static string ResolveCodeLanguage(string extension) =>
        extension.ToLowerInvariant() switch
        {
            ".json" or ".json5" or ".mcmeta" => "json",
            ".toml" => "toml",
            ".yaml" or ".yml" => "yaml",
            ".xml" or ".axaml" or ".xaml" => "xml",
            ".js" or ".mjs" or ".cjs" => "javascript",
            ".ts" => "typescript",
            ".zs" => "javascript",
            ".cfg" or ".ini" or ".properties" or ".conf" => "ini",
            ".md" => "markdown",
            ".sh" => "bash",
            ".bat" or ".cmd" => "batch",
            ".ps1" => "powershell",
            ".cs" => "csharp",
            ".java" => "java",
            ".py" => "python",
            ".css" => "css",
            ".html" or ".htm" => "html",
            ".glsl" or ".vsh" or ".fsh" => "glsl",
            _ => "plaintext"
        };
}
