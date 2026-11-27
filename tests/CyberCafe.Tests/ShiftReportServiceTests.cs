using System.Text;
using System.Text.RegularExpressions;
using CyberCafe.Contracts;
using CyberCafe.Desktop.Services;
using CyberCafe.Domain;

namespace CyberCafe.Tests;

public class ShiftReportServiceTests
{
    private static ShiftSummaryView SampleShift() => new(
        ShiftId: 7,
        EmployeeId: 3,
        EmployeeName: "José Álvarez",
        OpenedAt: new DateTimeOffset(2026, 11, 19, 8, 0, 0, TimeSpan.Zero),
        ClosedAt: new DateTimeOffset(2026, 11, 19, 16, 0, 0, TimeSpan.Zero),
        Status: ShiftStatus.Closed,
        OpeningCash: 100m,
        ExpectedCash: 250.75m,
        CountedCash: 248m,
        Difference: -2.75m,
        TotalSales: 150.75m,
        CashSales: 100.75m,
        QrSales: 50m,
        CardSales: 0m,
        OtherSales: 0m,
        SessionSales: 90.75m,
        ProductSales: 60m,
        ManualSales: 0m,
        SaleCount: 9,
        SessionCount: 4);

    private static ShiftDetailView SampleDetail() => new(
        SessionSalesPc: 40.75m,
        SessionSalesBillar: 30m,
        SessionSalesConsolas: 20m,
        Sessions:
        [
            new ShiftSessionView(
                11,
                "PC 01",
                ResourceType.Pc,
                new DateTimeOffset(2026, 11, 19, 8, 15, 0, TimeSpan.Zero),
                new DateTimeOffset(2026, 11, 19, 9, 15, 0, TimeSpan.Zero),
                SessionStatus.Finished,
                10m,
                "José Álvarez"),
        ],
        Activities:
        [
            new ShiftActivityView(
                new DateTimeOffset(2026, 11, 19, 8, 15, 0, TimeSpan.Zero),
                "Impresión de documentos",
                "Otro servicio · efectivo",
                12m,
                "Otro servicio"),
            new ShiftActivityView(
                new DateTimeOffset(2026, 11, 19, 8, 15, 0, TimeSpan.Zero),
                "PC 01",
                "Sesión · efectivo",
                10m,
                "Venta",
                ResourceType.Pc,
                11),
            new ShiftActivityView(
                new DateTimeOffset(2026, 11, 19, 9, 0, 0, TimeSpan.Zero),
                "Gasto",
                "Papel",
                -3m,
                "Movimiento"),
        ],
        InitialProductCounts:
        [
            new ProductCountView(1, "Cerveza", 10),
        ]);

    [Fact]
    public void BuildPdf_ProducesValidPdf()
    {
        var bytes = ShiftReportService.BuildPdf(
            SampleShift(),
            SampleDetail(),
            new DateTimeOffset(2026, 11, 19, 17, 0, 0, TimeSpan.Zero));

        var text = Encoding.Latin1.GetString(bytes);

        Assert.StartsWith("%PDF-1.4", text);
        Assert.Contains("/Type /Catalog", text);
        Assert.Contains("/Type /Pages /Kids [5 0 R] /Count 1", text);
        Assert.Contains("/MediaBox [0 0 595 842]", text);
        Assert.Contains("/Contents 6 0 R", text);
        Assert.Contains("xref", text);
        Assert.Contains("startxref", text);
        Assert.EndsWith("%%EOF\n", text);
    }

    [Fact]
    public void BuildPdf_UsesInvariantNumbersAndIncludesHistoryData()
    {
        var bytes = ShiftReportService.BuildPdf(
            SampleShift(),
            SampleDetail(),
            new DateTimeOffset(2026, 11, 19, 17, 0, 0, TimeSpan.Zero));

        var text = Encoding.Latin1.GetString(bytes);

        // Los números del PDF nunca deben usar coma decimal (cultura es-BO).
        Assert.DoesNotContain("0,408", text);
        Assert.Contains("0.408 0.102 0.714 rg", text); // color lila #681AB6

        Assert.Contains("ZONA GAMER", text);
        Assert.Contains("CyberCafe - Historial del turno", text);
        Assert.Contains("Jos", text); // acento codificado en Latin-1
        Assert.Contains("Turno #7", text);
        Assert.Contains("Bs 250,75", text);
        Assert.Contains("Bs 100,75", text);
        Assert.Contains("Bs 50,00", text);
        Assert.Contains("Hora de entrada", text);
        Assert.Contains("Hora de salida", text);
        Assert.Contains("RESUMEN SENCILLO", text);
        Assert.Contains("HISTORIAL DEL TURNO", text);
    }

    [Fact]
    public void BuildPdf_IncludesSessionsActivitiesAndInitialProductCounts()
    {
        var bytes = ShiftReportService.BuildPdf(
            SampleShift(),
            SampleDetail(),
            new DateTimeOffset(2026, 11, 19, 17, 0, 0, TimeSpan.Zero));

        var text = Encoding.Latin1.GetString(bytes);

        Assert.Contains("PRODUCTOS DEJADOS AL ABRIR", text);
        Assert.Contains("Cerveza", text);
        Assert.Contains("Hora de entrada", text);
        Assert.Contains("Hora de salida", text);
        Assert.Contains("HISTORIAL DEL TURNO", text);
        Assert.Contains("PC 01", text);
        Assert.Contains("finalizada", text);
        Assert.Contains("Impresión de documentos", text);
        Assert.Contains("Otro servicio - efectivo", text);
        Assert.Contains("Bs 12,00", text);
    }

    [Fact]
    public void BuildPdf_ShowsPurchasesInDescendingOrder()
    {
        var detail = SampleDetail() with
        {
            Activities =
            [
                new ShiftActivityView(
                    new DateTimeOffset(2026, 11, 19, 9, 0, 0, TimeSpan.Zero),
                    "Fotocopias",
                    "Otro servicio · QR",
                    5m,
                    "Otro servicio"),
                new ShiftActivityView(
                    new DateTimeOffset(2026, 11, 19, 8, 30, 0, TimeSpan.Zero),
                    "2x Cerveza",
                    "Producto · efectivo",
                    10m,
                    "Producto"),
            ],
        };

        var bytes = ShiftReportService.BuildPdf(
            SampleShift(),
            detail,
            new DateTimeOffset(2026, 11, 19, 17, 0, 0, TimeSpan.Zero));

        var text = Encoding.Latin1.GetString(bytes);
        var fotocopias = text.IndexOf("Fotocopias", StringComparison.Ordinal);
        var cerveza = text.IndexOf("2x Cerveza", StringComparison.Ordinal);
        var pc = text.IndexOf("PC 01", StringComparison.Ordinal);

        Assert.True(fotocopias >= 0 && cerveza >= 0 && pc >= 0);
        Assert.True(fotocopias < cerveza);
        Assert.True(cerveza < pc);
        Assert.DoesNotContain("MOVIMIENTOS", text);
    }

    [Fact]
    public void BuildPdf_AddsPagesWhenHistoryIsLong()
    {
        var many = Enumerable.Range(0, 90)
            .Select(i => new ShiftActivityView(
                new DateTimeOffset(2026, 11, 19, 8, 0, 0, TimeSpan.Zero).AddMinutes(i),
                $"Venta {i}",
                "Producto · efectivo",
                1m,
                "Venta"))
            .ToList();
        var detail = SampleDetail() with { Activities = many, Sessions = [], InitialProductCounts = [] };

        var bytes = ShiftReportService.BuildPdf(
            SampleShift(),
            detail,
            new DateTimeOffset(2026, 11, 19, 17, 0, 0, TimeSpan.Zero));

        var text = Encoding.Latin1.GetString(bytes);
        var count = Regex.Match(text, @"/Type /Pages /Kids \[[^\]]+\] /Count (\d+)");
        Assert.True(count.Success);
        Assert.True(int.Parse(count.Groups[1].Value) > 1);
        Assert.Contains("Pagina 1/", text);
        Assert.Contains("Pagina 2/", text);
    }

    [Fact]
    public void Los_filtros_de_modulo_separan_sesiones_y_otros_servicios()
    {
        var detail = SampleDetail() with
        {
            Sessions =
            [
                new ShiftSessionView(
                    11, "PC 01", ResourceType.Pc,
                    new DateTimeOffset(2026, 11, 19, 8, 15, 0, TimeSpan.Zero),
                    null, SessionStatus.Active, 10m, "José"),
                new ShiftSessionView(
                    12, "Billar 1", ResourceType.Billar,
                    new DateTimeOffset(2026, 11, 19, 9, 15, 0, TimeSpan.Zero),
                    null, SessionStatus.Active, 0m, "Andrés"),
            ],
        };

        var pcs = ShiftReportService.SessionsForModule(detail, ResourceType.Pc);
        var billares = ShiftReportService.SessionsForModule(detail, ResourceType.Billar);
        var consolas = ShiftReportService.SessionsForModule(detail, ResourceType.Ps5);
        var manuales = ShiftReportService.OtherServicesForModule(detail);

        Assert.Single(pcs);
        Assert.Equal("PC 01", pcs[0].ResourceName);
        Assert.Single(billares);
        Assert.Equal("Billar 1", billares[0].ResourceName);
        Assert.Empty(consolas);

        Assert.Single(manuales);
        Assert.Equal("Impresión de documentos", manuales[0].Title);
        Assert.Equal("Otro servicio", manuales[0].Kind);
        Assert.Null(manuales[0].ResourceType);
    }

    [Fact]
    public void BuildModulePdf_OnlyIncludesThatModuleHistory()
    {
        var detail = SampleDetail();

        var bytes = ShiftReportService.BuildModulePdf(
            "PCs",
            SampleShift(),
            ShiftReportService.SessionsForModule(detail, ResourceType.Pc),
            [],
            new DateTimeOffset(2026, 11, 19, 17, 0, 0, TimeSpan.Zero));

        var text = Encoding.Latin1.GetString(bytes);

        Assert.StartsWith("%PDF-1.4", text);
        Assert.Contains("CyberCafe - Historial de PCs", text);
        Assert.Contains("Historial de PCs - turno #7", text);
        Assert.Contains("SESIONES DE PCS", text);
        Assert.Contains("PC 01", text);
        Assert.Contains("Bs 10,00", text);
        Assert.DoesNotContain("Impresión de documentos", text);
        Assert.DoesNotContain("Papel", text);
    }

    [Fact]
    public void BuildModulePdf_OtherServicesOnlyIncludesManualSales()
    {
        var detail = SampleDetail();

        var bytes = ShiftReportService.BuildModulePdf(
            "Otros servicios",
            SampleShift(),
            [],
            ShiftReportService.OtherServicesForModule(detail),
            new DateTimeOffset(2026, 11, 19, 17, 0, 0, TimeSpan.Zero));

        var text = Encoding.Latin1.GetString(bytes);

        Assert.Contains("CyberCafe - Historial de Otros servicios", text);
        Assert.Contains("SERVICIOS DE OTROS SERVICIOS", text);
        Assert.Contains("Impresión de documentos", text);
        Assert.Contains("Bs 12,00", text);
        Assert.DoesNotContain("PC 01", text);
        Assert.DoesNotContain("Papel", text);
    }

    [Fact]
    public void ResolveDownloadsDirectory_ReturnsExistingFolder()
    {
        var directory = ShiftReportService.ResolveDownloadsDirectory();

        Assert.False(string.IsNullOrWhiteSpace(directory));
        Assert.True(Directory.Exists(directory));
        Assert.Contains("Descarga", directory, StringComparison.OrdinalIgnoreCase);
    }
}
