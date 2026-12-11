using System;
using System.Globalization;
using Avalonia;
using Avalonia.Data.Converters;
using Avalonia.Media;
using FluentIcons.Avalonia;
using FluentIcons.Common;
using Huskui.Avalonia;
using Huskui.Avalonia.Converters;
using Polymerium.Avalonia.Models;
using TridentCore.Abstractions.Utilities;

namespace Polymerium.Avalonia.Converters;

public static class InternalConverters
{
    public static IValueConverter SymbolToIcon { get; } =
        new RelayConverter((value, parameter) =>
            value is Symbol symbol && parameter is double fontSize
                ? new SymbolIcon { Symbol = symbol, FontSize = fontSize }
                : null);

    public static IValueConverter LogHeader { get; } = new RelayConverter(value =>
    {
        if (value is not ScrapModel { Time: { } time, Thread: { } thread } log)
        {
            return string.Empty;
        }

        var timestamp = string.IsNullOrEmpty(log.Date) ? time : $"{log.Date} {time}";
        var source = string.IsNullOrEmpty(log.Sender) ? thread : $"{thread}/{log.Sender}";
        return $"[{timestamp}] [{source}] ";
    });

    public static IMultiValueConverter ZeroOr { get; } = new RelayMultiConverter((v, _, _) =>
    {
        if (v is [bool b, double d])
        {
            return b ? 0.0d : d;
        }

        return 0.0d;
    });

    public static IMultiValueConverter ToastHeaderOpacity { get; } = new RelayMultiConverter((v, parameter, _) =>
    {
        if (v is [Vector offset, double height, var revealOffset] && height > 0)
        {
            if (revealOffset is double start)
            {
                return Math.Clamp((offset.Y - start) / height, 0.0, 1.0);
            }

            return parameter is "Background" ? 0.0 : 1.0 - Math.Clamp(offset.Y / height, 0.0, 1.0);
        }

        return 0.0;
    });

    public static IValueConverter RatioToPercent { get; } = new RelayConverter(v => v switch
    {
        double d => d * 100d,
        _ => v
    });

    public static IValueConverter EnumTypeToList { get; } = new RelayConverter((v, _) =>
    {
        if (v is Type { IsEnum: true } t)
        {
            return Enum.GetValues(t);
        }

        return v;
    });

    public static IValueConverter UnsignedLongToMiBDoubleConverter { get; } = new RelayConverter(v => v switch
    {
        ulong l => (double)l / 1024 / 1024,
        _ => v
    });

    public static IValueConverter UnsignedLongToGiBDoubleConverter { get; } = new RelayConverter(v => v switch
    {
        ulong l => (double)l / 1024 / 1024 / 1024,
        _ => v
    });

    public static IValueConverter AccentColorToBrush { get; } = new RelayConverter((v, _) => v is AccentColor accent
        ? new SolidColorBrush(accent switch
        {
            AccentColor.System => Colors.Transparent,
            AccentColor.Neutral => Color.FromRgb(0x8D, 0x8D, 0x8D),
            AccentColor.Tomato => Color.FromRgb(0xDD, 0x44, 0x25),
            AccentColor.Red => Color.FromRgb(0xDC, 0x3E, 0x42),
            AccentColor.Ruby => Color.FromRgb(0xDC, 0x3B, 0x5D),
            AccentColor.Crimson => Color.FromRgb(0xDF, 0x34, 0x78),
            AccentColor.Pink => Color.FromRgb(0xCF, 0x38, 0x97),
            AccentColor.Plum => Color.FromRgb(0xAB, 0x4A, 0xBA),
            AccentColor.Purple => Color.FromRgb(0x83, 0x47, 0xB9),
            AccentColor.Violet => Color.FromRgb(0x6E, 0x56, 0xCF),
            AccentColor.Iris => Color.FromRgb(0x51, 0x51, 0xCD),
            AccentColor.Indigo => Color.FromRgb(0x33, 0x58, 0xD4),
            AccentColor.Blue => Color.FromRgb(0x00, 0x90, 0xFF),
            AccentColor.Cyan => Color.FromRgb(0x07, 0x97, 0xB9),
            AccentColor.Teal => Color.FromRgb(0x0D, 0x9B, 0x8A),
            AccentColor.Jade => Color.FromRgb(0x29, 0xA3, 0x83),
            AccentColor.Green => Color.FromRgb(0x2B, 0x9A, 0x66),
            AccentColor.Grass => Color.FromRgb(0x3E, 0x9B, 0x4F),
            AccentColor.Bronze => Color.FromRgb(0x95, 0x74, 0x68),
            AccentColor.Gold => Color.FromRgb(0x8C, 0x7A, 0x5E),
            AccentColor.Orange => Color.FromRgb(0xEF, 0x5F, 0x00),
            AccentColor.Amber => Color.FromRgb(0xFF, 0xC5, 0x3D),
            AccentColor.Yellow => Color.FromRgb(0xFF, 0xDC, 0x00),
            AccentColor.Lime => Color.FromRgb(0xBD, 0xEE, 0x63),
            AccentColor.Mint => Color.FromRgb(0x7D, 0xE0, 0xCB),
            AccentColor.Sky => Color.FromRgb(0x7C, 0xE2, 0xFE),
            AccentColor.Brown => Color.FromRgb(0xA0, 0x75, 0x53),
            AccentColor.Ember => Color.FromRgb(0xE8, 0xA8, 0x55),
            _ => Colors.Transparent
        })
        : AvaloniaProperty.UnsetValue);

    public static IMultiValueConverter LatencyToColorBrush { get; } = new RelayMultiConverter((values, _, _) =>
    {
        if (values is [double latency, ConnectionTestStatus status])
        {
            return status switch
            {
                ConnectionTestStatus.Failed => Brushes.Red,
                ConnectionTestStatus.Success => latency switch
                {
                    < 1000 => Application.Current?.TryGetResource("ControlSuccessBackgroundBrush",
                                                                  null,
                                                                  out var resource)
                           == true
                                  ? resource as SolidColorBrush
                                  : Brushes.Green,
                    _ => Application.Current?.TryGetResource("ControlWarningBackgroundBrush", null, out var resource)
                      == true
                             ? resource as SolidColorBrush
                             : Brushes.Orange
                },
                _ => Brushes.Gray
            };
        }

        return Brushes.Gray;
    });

    public static IValueConverter MiBToGiB { get; } = new RelayConverter(v => v switch
    {
        uint mib => mib / 1024d,
        _ => AvaloniaProperty.UnsetValue
    });

    public static IValueConverter InstanceUptime { get; } = new RelayConverter(v =>
    {
        if (v is not TimeSpan uptime)
        {
            return AvaloniaProperty.UnsetValue;
        }

        var clock = uptime.ToString(@"hh\:mm\:ss", CultureInfo.InvariantCulture);
        return uptime.Days > 0
            ? string.Format(CultureInfo.CurrentUICulture,
                            LanguageManager.Instance.InstanceDashboardPage_UptimeDaysFormat.Current(),
                            uptime.Days,
                            clock)
            : clock;
    });

    public static IMultiValueConverter InstanceStartTime { get; } = new RelayMultiConverter(v =>
    {
        if (v is not [DateTimeOffset startedAt, TimeSpan _])
        {
            return AvaloniaProperty.UnsetValue;
        }

        var local = startedAt.LocalDateTime;
        return local.ToString(local.Date == DateTime.Today ? "HH:mm" : "g", CultureInfo.CurrentUICulture);
    });

    public static IValueConverter CurrentCultureDateTime { get; } = new RelayConverter((v, _) =>
    {
        if (v is DateTime datetime)
        {
            return datetime.ToString("d", CultureInfo.CurrentUICulture);
        }

        return v;
    });

    public static IValueConverter SidebarExpandedToWidth { get; } =
        new RelayConverter((v, _) => v is true ? 160d : 64d);

    public static IValueConverter TagToBrush { get; } = new RelayConverter((v, _) =>
    {
        var name = v as string ?? string.Empty;
        Color[] palette =
        [
            Color.FromRgb(0x00, 0x90, 0xFF), // Blue
            Color.FromRgb(0x2B, 0x9A, 0x66), // Green
            Color.FromRgb(0xDC, 0x3E, 0x42), // Red
            Color.FromRgb(0xFF, 0xC5, 0x3D), // Amber
            Color.FromRgb(0x83, 0x47, 0xB9), // Purple
            Color.FromRgb(0xEF, 0x5F, 0x00), // Orange
            Color.FromRgb(0x0D, 0x9B, 0x8A), // Teal
            Color.FromRgb(0xAB, 0x4A, 0xBA) // Plum
        ];
        var index = Math.Abs(name.GetHashCode()) % palette.Length;
        return new SolidColorBrush(palette[index]);
    });

    public static IValueConverter LoaderToDisplayLabel { get; } =
        new RelayConverter(v => v is string lurl ? LoaderHelper.ToDisplayLabel(lurl) : v);
    public static IValueConverter LoaderIdToDisplayName { get; } =
        new RelayConverter(v => v is string identity ? LoaderHelper.ToDisplayName(identity) : v);

    public static IMultiValueConverter AreEqual { get; } =
        new RelayMultiConverter((values, _, _) => values is [var a, var b] && Equals(a, b));

    public static IValueConverter TopLeftCornerRadius { get; } =
        new RelayConverter((v, _) => v is CornerRadius r ? new CornerRadius(r.TopLeft, 0, 0, 0) : v);

    public static IValueConverter TopRightCornerRadius { get; } =
        new RelayConverter((v, _) => v is CornerRadius r ? new CornerRadius(0, r.TopRight, 0, 0) : v);
}
