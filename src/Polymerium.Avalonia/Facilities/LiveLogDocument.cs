using System;
using System.Collections.Generic;
using System.Collections.Specialized;
using System.Text;
using AvaloniaEdit.Document;
using ObservableCollections;
using Polymerium.Avalonia.Models;
using TridentCore.Core.Engines.Launching;

namespace Polymerium.Avalonia.Facilities;

internal sealed class LiveLogDocument : IDisposable
{
    private readonly ObservableFixedSizeRingBuffer<ScrapModel> _blocks;
    private readonly LinkedList<int> _lengths = [];

    public TextDocument Document { get; } = new();

    public LiveLogDocument(ObservableFixedSizeRingBuffer<ScrapModel> blocks)
    {
        _blocks = blocks;
        Document.UndoStack.SizeLimit = 0;
        Reset();
        _blocks.CollectionChanged += OnBlocksChanged;
    }

    public void Dispose() => _blocks.CollectionChanged -= OnBlocksChanged;

    private void OnBlocksChanged(in NotifyCollectionChangedEventArgs<ScrapModel> change)
    {
        switch (change.Action)
        {
            case NotifyCollectionChangedAction.Add:
                var text = Format(change.NewItem);
                _lengths.AddLast(text.Length);
                Document.Insert(Document.TextLength, text, AnchorMovementType.BeforeInsertion);
                break;
            case NotifyCollectionChangedAction.Remove:
                Document.Remove(0, _lengths.First!.Value);
                _lengths.RemoveFirst();
                break;
            case NotifyCollectionChangedAction.Replace:
                ReplaceTail(change.OldItem, change.NewItem);
                break;
            case NotifyCollectionChangedAction.Reset:
                Reset();
                break;
        }
    }

    private void ReplaceTail(ScrapModel oldBlock, ScrapModel block)
    {
        // 续行补到最后一个换行符之前，以免文档替换整个条目而清掉其中的文本选区。
        var continuation = block.Message[oldBlock.Message.Length..];
        Document.Insert(Document.TextLength - 1, continuation, AnchorMovementType.BeforeInsertion);
        _lengths.Last!.Value += continuation.Length;
    }

    private void Reset()
    {
        _lengths.Clear();
        var text = new StringBuilder();
        foreach (var block in _blocks)
        {
            var formatted = Format(block);
            _lengths.AddLast(formatted.Length);
            text.Append(formatted);
        }

        Document.Text = text.ToString();
    }

    private static string Format(ScrapModel block)
    {
        if (block is not { Time: { } time, Thread: { } thread })
        {
            return $"{block.Message}\n";
        }

        var timestamp = block.Date is { Length: > 0 } date ? $"{date} {time}" : time;
        var level = block.Level switch
        {
            ScrapLevel.Error => "ERROR",
            ScrapLevel.Warning => "WARN",
            _ => "INFO"
        };
        var sender = block.Sender is { Length: > 0 } name ? $" [{name}]" : string.Empty;
        return $"[{timestamp}] [{thread}/{level}]{sender}: {block.Message}\n";
    }
}
