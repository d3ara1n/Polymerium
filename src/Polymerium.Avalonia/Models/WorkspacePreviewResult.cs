using System;
using System.Collections.Generic;
using Avalonia.Media.Imaging;

namespace Polymerium.Avalonia.Models;

public abstract class WorkspacePreviewResult : IDisposable
{
    public virtual void Dispose()
    {
    }

    public enum ArchiveEntryChangeKind
    {
        Added,
        Removed,
        Modified,
        Unchanged
    }

    public sealed record ArchiveDiffEntry(
        string Path,
        ArchiveEntryChangeKind Kind,
        long LiveSize,
        long ImportSize);

    public sealed class TextDiff : WorkspacePreviewResult
    {
        public required string? LiveText { get; init; }
        public required string? ImportText { get; init; }
        public required string Language { get; init; }
    }

    public sealed class TextSingle : WorkspacePreviewResult
    {
        public required string Text { get; init; }
        public required string Language { get; init; }
        public required long FileSize { get; init; }
    }

    public sealed class ImageComparison : WorkspacePreviewResult
    {
        public Bitmap? LiveImage { get; init; }
        public Bitmap? ImportImage { get; init; }
        public required int LiveWidth { get; init; }
        public required int LiveHeight { get; init; }
        public required int ImportWidth { get; init; }
        public required int ImportHeight { get; init; }
        public required long LiveSize { get; init; }
        public required long ImportSize { get; init; }

        public override void Dispose()
        {
            LiveImage?.Dispose();
            ImportImage?.Dispose();
        }
    }

    public sealed class ArchiveDiff : WorkspacePreviewResult
    {
        public required IReadOnlyList<ArchiveDiffEntry> Entries { get; init; }
        public required int AddedCount { get; init; }
        public required int RemovedCount { get; init; }
        public required int ModifiedCount { get; init; }
        public required int UnchangedCount { get; init; }
        public required long LiveSize { get; init; }
        public required long ImportSize { get; init; }
    }

    public sealed class LargeFile : WorkspacePreviewResult
    {
        public required long LiveSize { get; init; }
        public required long ImportSize { get; init; }
        public required string? LivePath { get; init; }
        public required string? ImportPath { get; init; }
        public required bool IsLikelyText { get; init; }
    }

    public sealed class BinarySummary : WorkspacePreviewResult
    {
        public required long LiveSize { get; init; }
        public required long ImportSize { get; init; }
        public required string? LiveHashPrefix { get; init; }
        public required string? ImportHashPrefix { get; init; }
        public required string? LivePath { get; init; }
        public required string? ImportPath { get; init; }
    }

    public sealed class Error : WorkspacePreviewResult
    {
        public required string Message { get; init; }
    }
}
