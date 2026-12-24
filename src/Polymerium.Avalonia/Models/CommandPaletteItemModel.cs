using System;
using System.Collections.Generic;
using CommunityToolkit.Mvvm.ComponentModel;
using FluentIcons.Common;

namespace Polymerium.Avalonia.Models;

public partial class CommandPaletteItemModel(
    string id,
    CommandPaletteCategory category,
    string title,
    Symbol icon,
    Action execute,
    string? subtitle = null,
    Uri? thumbnail = null,
    string? shortcutHint = null,
    IReadOnlyList<string>? keywords = null,
    bool searchOnly = false) : ObservableObject
{
    public string Id { get; } = id;

    public CommandPaletteCategory Category { get; } = category;

    public string Title { get; } = title;

    public string? Subtitle { get; } = subtitle;

    public Symbol Icon { get; } = icon;

    public Uri? Thumbnail { get; } = thumbnail;

    public string? ShortcutHint { get; } = shortcutHint;

    public IReadOnlyList<string> Keywords { get; } = keywords ?? [];

    public bool SearchOnly { get; } = searchOnly;

    public Action Execute { get; } = execute;

    [ObservableProperty]
    public partial bool IsSelected { get; set; }
}
