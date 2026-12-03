using System.Collections.Generic;
using System.Text;
using Polymerium.Avalonia.Models;
using TridentCore.Core.Engines.Launching;

namespace Polymerium.Avalonia.Utilities;

public static class ScrapBlockHelper
{
    public static IEnumerable<(ScrapModel Block, bool ExtendsTail)> Assemble(
        IEnumerable<Scrap> scraps,
        int maxBlockLines,
        ScrapModel? tail = null)
    {
        var level = tail?.Level ?? ScrapLevel.Information;
        var lineCount = tail?.LineCount ?? 0;
        Scrap? first = null;
        StringBuilder? message = null;

        foreach (var scrap in scraps)
        {
            if (scrap.Level is not null || lineCount == 0 || lineCount == maxBlockLines)
            {
                if (first is not null || message is not null)
                {
                    yield return FinishBlock();
                }

                tail = null;
                first = scrap;
                message = null;
                lineCount = 1;
                level = scrap.Level ?? level;
            }
            else
            {
                message ??= new StringBuilder(first?.Message ?? tail!.Message);
                message.Append('\n').Append(scrap.Message);
                lineCount++;
            }
        }

        if (first is not null || message is not null)
        {
            yield return FinishBlock();
        }

        (ScrapModel Block, bool ExtendsTail) FinishBlock() =>
            (new ScrapModel(message?.ToString() ?? first!.Message,
                            level,
                            first?.Date ?? tail?.Date,
                            first?.Time ?? tail?.Time,
                            first?.Thread ?? tail?.Thread,
                            first?.Sender ?? tail?.Sender,
                            lineCount), tail is not null);
    }
}
