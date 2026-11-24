using System.Globalization;
using Avalonia.Media;
using CyberCafe.Domain;

namespace CyberCafe.Desktop.ViewModels;

public static class Fmt
{
    public static readonly CultureInfo Culture = CultureInfo.GetCultureInfo("es-BO");

    public static string Money(decimal value) => $"Bs {value.ToString("0.00", Culture)}";

    public static string MoneyValue(decimal value) => value.ToString("0.00", Culture);

    public static string Time(DateTimeOffset? value)
        => value?.ToLocalTime().ToString("HH:mm", Culture) ?? "—";

    public static string Date(DateTimeOffset? value)
        => value?.ToLocalTime().ToString("dd/MM/yyyy HH:mm", Culture) ?? "—";

    public static string Duration(int totalMinutes)
    {
        if (totalMinutes < 0)
        {
            totalMinutes = 0;
        }

        var hours = totalMinutes / 60;
        var minutes = totalMinutes % 60;

        return hours <= 0
            ? $"{minutes} min"
            : minutes == 0
                ? $"{hours} h"
                : $"{hours} h {minutes:00} min";
    }

    public static string Duration(TimeSpan span)
        => Duration((int)Math.Ceiling(Math.Max(0, span.TotalMinutes)));

    public static string SignedMoney(decimal value, string positivePrefix = "+")
        => value switch
        {
            > 0 => $"{positivePrefix}{Money(value)}",
            < 0 => $"-{Money(Math.Abs(value))}",
            _ => Money(0),
        };

    public static decimal ParseMoney(string? text)
        => decimal.TryParse(
            (text ?? string.Empty).Replace(",", "."),
            NumberStyles.Number | NumberStyles.AllowDecimalPoint,
            CultureInfo.InvariantCulture,
            out var value)
            ? value
            : 0m;

    public static int ParseInt(string? text)
        => int.TryParse((text ?? string.Empty).Trim(), out var value) ? value : 0;
}

public static class Palette
{
    public static readonly IBrush Muted = Brush("#94A3B8");
    public static readonly IBrush Accent = Brush("#22D3EE");
    public static readonly IBrush Success = Brush("#22C55E");
    public static readonly IBrush Warning = Brush("#F59E0B");
    public static readonly IBrush Danger = Brush("#EF4444");
    public static readonly IBrush Purple = Brush("#A78BFA");
    public static readonly IBrush Slate = Brush("#64748B");

    public static IBrush Brush(string color) => new SolidColorBrush(Color.Parse(color));
}

public sealed record PaymentOption(PaymentMethod Value, string Label);

public sealed record TypeOption(ResourceType Value, string Label);

public sealed record CategoryOption(ProductCategory Value, string Label);

public static class Options
{
    public static IReadOnlyList<PaymentOption> Payments { get; } =
    [
        new(PaymentMethod.Cash, "Efectivo"),
        new(PaymentMethod.Qr, "QR / transferencia"),
    ];

    public static IReadOnlyList<TypeOption> ResourceTypes { get; } =
    [
        new(ResourceType.Pc, "PC"),
        new(ResourceType.Billar, "Billar"),
        new(ResourceType.Ps5, "Consola"),
    ];

    public static IReadOnlyList<CategoryOption> Categories { get; } =
    [
        new(ProductCategory.Soda, "Soda / agua"),
        new(ProductCategory.Snack, "Snack / galleta"),
        new(ProductCategory.Alcohol, "Bebida alcohólica"),
        new(ProductCategory.Other, "Otro"),
    ];

    public static string CategoryLabel(ProductCategory category) => category switch
    {
        ProductCategory.Soda => "Bebidas sin alcohol",
        ProductCategory.Snack => "Snacks",
        ProductCategory.Alcohol => "Bebidas alcohólicas",
        _ => "Otros",
    };

    public static string TypeLabel(ResourceType type) => type switch
    {
        ResourceType.Pc => "PC",
        ResourceType.Billar => "Billar",
        ResourceType.Ps5 => "Consola",
        _ => type.ToString(),
    };
}
