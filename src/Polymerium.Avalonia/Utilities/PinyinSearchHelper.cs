using System;
using System.Collections.Concurrent;
using ToolGood.Words.Pinyin;

namespace Polymerium.Avalonia.Utilities;

public static class PinyinSearchHelper
{
    private const int MaxCacheSize = 4096;

    private static readonly ConcurrentDictionary<string, PinyinForms> Cache = new(StringComparer.Ordinal);

    public static bool Matches(string? text, string? query) => MatchScore(text, query) > 0;

    public static int MatchScore(string? text, string? query)
    {
        if (string.IsNullOrWhiteSpace(query))
        {
            return 1;
        }

        if (string.IsNullOrEmpty(text))
        {
            return 0;
        }

        var trimmed = query.AsSpan().Trim();
        if (text.AsSpan().Equals(trimmed, StringComparison.OrdinalIgnoreCase))
        {
            return 100;
        }

        if (text.AsSpan().StartsWith(trimmed, StringComparison.OrdinalIgnoreCase))
        {
            return 80;
        }

        if (text.AsSpan().Contains(trimmed, StringComparison.OrdinalIgnoreCase))
        {
            return 60;
        }

        if (!ContainsCjk(text))
        {
            return 0;
        }

        var forms = GetOrCompute(text);
        if (forms.Initials.AsSpan().StartsWith(trimmed, StringComparison.OrdinalIgnoreCase)
         || forms.Full.AsSpan().StartsWith(trimmed, StringComparison.OrdinalIgnoreCase))
        {
            return 55;
        }

        if (forms.Initials.AsSpan().Contains(trimmed, StringComparison.OrdinalIgnoreCase)
         || forms.Full.AsSpan().Contains(trimmed, StringComparison.OrdinalIgnoreCase))
        {
            return 35;
        }

        return 0;
    }

    private static PinyinForms GetOrCompute(string text)
    {
        if (Cache.TryGetValue(text, out var cached))
        {
            return cached;
        }

        var computed = new PinyinForms(WordsHelper.GetPinyin(text), WordsHelper.GetFirstPinyin(text));
        if (Cache.Count >= MaxCacheSize)
        {
            Cache.Clear();
        }

        Cache[text] = computed;
        return computed;
    }

    private static bool ContainsCjk(ReadOnlySpan<char> text)
    {
        foreach (var c in text)
        {
            if (c is (>= '\u4E00' and <= '\u9FFF') or (>= '\u3400' and <= '\u4DBF'))
            {
                return true;
            }
        }

        return false;
    }

    private readonly record struct PinyinForms(string Full, string Initials);
}
