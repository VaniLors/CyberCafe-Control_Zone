using System.Text;
using CyberCafe.Contracts;
using CyberCafe.Desktop.ViewModels;
using CyberCafe.Domain;

namespace CyberCafe.Desktop.Services;

/// <summary>
/// Genera el HISTORIAL de un turno como PDF y lo guarda en Descargas: quién usó cada
/// equipo, a qué hora entró y salió, qué se vendió y qué se anotó en caja.
/// No necesita impresora ni librerías externas: se abre el PDF y se imprime cuando quiera.
/// </summary>
public sealed class ShiftReportService
{
    private const float PageWidth = 595f;   // A4 en puntos
    private const float PageHeight = 842f;
    private const float Margin = 44f;
    private const float ContentWidth = PageWidth - 2 * Margin;
    private const float BottomLimit = PageHeight - 56f;

    private const string F1 = "/F1"; // Helvetica
    private const string F2 = "/F2"; // Helvetica-Bold

    /// <summary>
    /// Crea el PDF del historial y devuelve la ruta exacta donde se guardó.
    /// </summary>
    public string GenerateAndSave(ShiftSummaryView shift, ShiftDetailView? detail = null)
    {
        ArgumentNullException.ThrowIfNull(shift);

        var directory = ResolveDownloadsDirectory();
        Directory.CreateDirectory(directory);

        var baseName = BuildFileName(shift);
        var path = Path.Combine(directory, baseName);

        // No sobrescribir historiales anteriores con el mismo nombre.
        for (var i = 2; File.Exists(path); i++)
        {
            path = Path.Combine(
                directory,
                $"{Path.GetFileNameWithoutExtension(baseName)}_{i}.pdf");
        }

        File.WriteAllBytes(path, BuildPdf(shift, detail, DateTimeOffset.Now));
        return path;
    }

    /// <summary>Carpeta de descargas del usuario, tanto en Windows como en Linux/macOS.</summary>
    public static string ResolveDownloadsDirectory()
    {
        var profile = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);

        foreach (var name in new[] { "Downloads", "Descargas" })
        {
            var candidate = Path.Combine(profile, name);
            if (Directory.Exists(candidate))
            {
                return candidate;
            }
        }

        var fallback = Path.Combine(profile, "Downloads");
        Directory.CreateDirectory(fallback);
        return fallback;
    }

    internal static string BuildFileName(ShiftSummaryView shift)
    {
        var date = shift.OpenedAt.ToLocalTime().ToString("yyyy-MM-dd");
        var name = SanitizeFileName(shift.EmployeeName);
        return $"{date}_Historial_{name}_{shift.ShiftId}.pdf";
    }

    private static string SanitizeFileName(string value)
    {
        var invalid = Path.GetInvalidFileNameChars();
        var chars = (value ?? string.Empty)
            .Select(c => invalid.Contains(c) || char.IsControl(c) ? '_' : c)
            .ToArray();

        var clean = new string(chars).Trim();
        if (clean.Length == 0)
        {
            clean = "Empleado";
        }

        return clean.Length <= 40 ? clean : clean[..40];
    }

    /// <summary>
    /// Construye un PDF A4 válido (varias páginas si hace falta) con el historial del turno.
    /// Se expone para poder probarlo sin escribir en disco ni depender de la interfaz.
    /// </summary>
    public static byte[] BuildPdf(
        ShiftSummaryView shift,
        ShiftDetailView? detail = null,
        DateTimeOffset generatedAt = default)
    {
        var report = new PdfReport(shift.ShiftId, generatedAt == default ? DateTimeOffset.Now : generatedAt);
        DrawReport(report, shift, detail);
        return report.Build();
    }

    /// <summary>Sesiones del turno que pertenecen a un solo módulo.</summary>
    public static IReadOnlyList<ShiftSessionView> SessionsForModule(
        ShiftDetailView? detail,
        ResourceType type)
        => detail?.Sessions.Where(x => x.Type == type).ToList() ?? [];

    /// <summary>Ventas sueltas (impresiones, fotocopias, etc.) del módulo Otros servicios.</summary>
    public static IReadOnlyList<ShiftActivityView> OtherServicesForModule(ShiftDetailView? detail)
        => detail?.Activities.Where(x => x.Kind == "Otro servicio").ToList() ?? [];

    /// <summary>
    /// Genera el PDF de un módulo (PCs, Billar, Consolas u Otros servicios) con solo
    /// la historia de ese módulo dentro del turno indicado.
    /// </summary>
    public string GenerateModuleAndSave(
        string moduleName,
        ShiftSummaryView shift,
        IReadOnlyList<ShiftSessionView> sessions,
        IReadOnlyList<ShiftActivityView> activities)
    {
        ArgumentNullException.ThrowIfNull(shift);
        ArgumentException.ThrowIfNullOrWhiteSpace(moduleName);

        var directory = ResolveDownloadsDirectory();
        Directory.CreateDirectory(directory);

        var date = shift.OpenedAt.ToLocalTime().ToString("yyyy-MM-dd");
        var baseName = $"{date}_{SanitizeFileName(moduleName)}_{shift.ShiftId}.pdf";
        var path = Path.Combine(directory, baseName);

        for (var i = 2; File.Exists(path); i++)
        {
            path = Path.Combine(
                directory,
                $"{Path.GetFileNameWithoutExtension(baseName)}_{i}.pdf");
        }

        File.WriteAllBytes(
            path,
            BuildModulePdf(moduleName, shift, sessions, activities, DateTimeOffset.Now));
        return path;
    }

    /// <summary>Expone el PDF por módulo para poder probarlo sin escribir en disco.</summary>
    public static byte[] BuildModulePdf(
        string moduleName,
        ShiftSummaryView shift,
        IReadOnlyList<ShiftSessionView> sessions,
        IReadOnlyList<ShiftActivityView> activities,
        DateTimeOffset generatedAt = default)
    {
        var report = new PdfReport(
            shift.ShiftId,
            generatedAt == default ? DateTimeOffset.Now : generatedAt,
            $"CyberCafe - Historial de {moduleName}",
            $"Historial de {moduleName} · turno #{shift.ShiftId}");

        DrawModuleReport(report, moduleName, shift, sessions, activities);
        return report.Build();
    }

    private static void DrawModuleReport(
        PdfReport canvas,
        string moduleName,
        ShiftSummaryView shift,
        IReadOnlyList<ShiftSessionView> sessions,
        IReadOnlyList<ShiftActivityView> activities)
    {
        canvas.Header(shift);

        canvas.Section("MÓDULO Y TURNO");
        canvas.Row("Módulo", moduleName);
        canvas.Row("Empleado", shift.EmployeeName);
        canvas.Row("Numero de turno", shift.ShiftId.ToString());
        canvas.Row("Apertura", Fmt.Date(shift.OpenedAt));
        canvas.Row("Estado", shift.Status == ShiftStatus.Open ? "Abierto" : "Cerrado");

        canvas.Section("RESUMEN DEL MÓDULO");
        canvas.Row("Sesiones", sessions.Count.ToString());
        canvas.Row("Servicios sueltos", activities.Count.ToString());
        canvas.Row(
            "Total del módulo",
            Fmt.Money(sessions.Sum(x => x.Amount) + activities.Sum(x => x.Amount)),
            "#0E7490",
            bold: true);

        if (sessions.Count > 0)
        {
            canvas.Section($"SESIONES DE {moduleName.ToUpperInvariant()}");
            foreach (var session in sessions)
            {
                var startEnd = session.EndedAt is null
                    ? $"{Fmt.Time(session.StartedAt)} - en curso"
                    : $"{Fmt.Time(session.StartedAt)} - {Fmt.Time(session.EndedAt)}";
                var controllers = session.ControllerCount > 1 ? $" · {session.ControllerCount} mandos" : string.Empty;
                canvas.Entry(
                    Fmt.Time(session.StartedAt),
                    session.ResourceName,
                    $"{Options.TypeLabel(session.Type)} · {session.EmployeeName} · {startEnd} · {StatusText(session.Status)}{controllers}",
                    session.Amount > 0 ? Fmt.Money(session.Amount) : "-");
            }
        }

        if (activities.Count > 0)
        {
            canvas.Section($"SERVICIOS DE {moduleName.ToUpperInvariant()}");
            foreach (var activity in activities)
            {
                canvas.Entry(
                    Fmt.Time(activity.At),
                    activity.Title,
                    activity.Detail,
                    Fmt.Money(activity.Amount),
                    activity.Amount < 0 ? "#B45309" : "#15803D");
            }
        }

        if (sessions.Count == 0 && activities.Count == 0)
        {
            canvas.Section($"MOVIMIENTOS DE {moduleName.ToUpperInvariant()}");
            canvas.Row($"Sin movimientos en {moduleName}", "-");
        }

        canvas.Footer();
    }

    private static void DrawReport(
        PdfReport canvas,
        ShiftSummaryView shift,
        ShiftDetailView? detail)
    {
        canvas.Header(shift);

        canvas.Section("EL TURNO");
        canvas.Row("Empleado", shift.EmployeeName);
        canvas.Row("Numero de turno", shift.ShiftId.ToString());
        canvas.Row("Hora de entrada", Fmt.Date(shift.OpenedAt));
        canvas.Row(
            "Hora de salida",
            shift.ClosedAt is null ? "Turno abierto" : Fmt.Date(shift.ClosedAt));
        canvas.Row("Estado", shift.Status == ShiftStatus.Open ? "Abierto" : "Cerrado");

        canvas.Section("RESUMEN SENCILLO");
        canvas.Row("Caja inicial", Fmt.Money(shift.OpeningCash));
        canvas.Row("Ventas del turno", Fmt.Money(shift.TotalSales));
        canvas.Row("Cobrado en efectivo", Fmt.Money(shift.CashSales), "#15803D");
        canvas.Row("Cobrado con QR", Fmt.Money(shift.QrSales), "#681AB6");
        canvas.Row("Total en caja", Fmt.Money(shift.ExpectedCash), "#0E7490", bold: true);

        if (detail?.InitialProductCounts.Count > 0)
        {
            canvas.Section("PRODUCTOS DEJADOS AL ABRIR");
            foreach (var count in detail.InitialProductCounts)
            {
                canvas.Row(count.ProductName, $"x {count.Quantity}");
            }
        }

        canvas.Section("HISTORIAL DEL TURNO");
        var history = BuildShiftHistory(detail);
        if (history.Count == 0)
        {
            canvas.Row("Sin ventas ni sesiones en este turno", "-");
        }
        else
        {
            foreach (var line in history)
            {
                canvas.Entry(
                    Fmt.Time(line.At),
                    line.Title,
                    line.Detail,
                    line.Amount,
                    line.Color);
            }
        }

        canvas.Footer();
    }

    /// <summary>Una línea del historial: lo que pidieron o compraron, de más nuevo a más viejo.</summary>
    private sealed record HistoryLine(
        DateTimeOffset At,
        string Title,
        string Detail,
        string Amount,
        string Color = "#0F172A");

    private static IReadOnlyList<HistoryLine> BuildShiftHistory(ShiftDetailView? detail)
    {
        if (detail is null)
        {
            return [];
        }

        var sessions = detail.Sessions.Select(session =>
        {
            var startEnd = session.EndedAt is null
                ? $"{Fmt.Time(session.StartedAt)} - en curso"
                : $"{Fmt.Time(session.StartedAt)} - {Fmt.Time(session.EndedAt)}";
            var controllers = session.ControllerCount > 1 ? $" · {session.ControllerCount} mandos" : string.Empty;
            var info = $"{Options.TypeLabel(session.Type)} · {session.EmployeeName} · {startEnd} · {StatusText(session.Status)}{controllers}";

            return new HistoryLine(
                session.StartedAt,
                session.ResourceName,
                info,
                session.Amount > 0 ? Fmt.Money(session.Amount) : "-");
        });

        // Las ventas de una sesión ya están resumidas en su línea; aquí solo van las
        // compras sueltas (productos y otros servicios).
        var purchases = detail.Activities
            .Where(x => x.Kind != "Movimiento" && x.SessionId is null)
            .Select(x => new HistoryLine(
                x.At,
                x.Title,
                x.Detail,
                Fmt.Money(x.Amount),
                x.Amount < 0 ? "#B45309" : "#15803D"));

        return sessions
            .Concat(purchases)
            .OrderByDescending(x => x.At)
            .ToList();
    }

    private static string StatusText(SessionStatus status) => status switch
    {
        SessionStatus.Active => "en curso",
        SessionStatus.Finished => "finalizada",
        _ => "cancelada",
    };

    private static byte[] Ascii(string text) => Encoding.ASCII.GetBytes(text);

    /// <summary>Lienzo mínimo que escribe operadores PDF y reparte el contenido en páginas A4.</summary>
    private sealed class PdfReport
    {
        private readonly List<StringBuilder> _pages = [new()];
        private readonly int _shiftId;
        private readonly DateTimeOffset _generatedAt;
        private readonly string _reportTitle;
        private readonly string _pageLabel;
        private int _rowIndex;

        public PdfReport(
            int shiftId,
            DateTimeOffset generatedAt,
            string? reportTitle = null,
            string? pageLabel = null)
        {
            _shiftId = shiftId;
            _generatedAt = generatedAt;
            _reportTitle = reportTitle ?? "CyberCafe - Historial del turno";
            _pageLabel = pageLabel ?? $"Historial del turno #{shiftId}";
            Y = 112f;
        }

        private StringBuilder Current => _pages[^1];

        public float Y { get; private set; }

        public void Header(ShiftSummaryView shift)
        {
            FillRect(0, 0, PageWidth, 92, "#681AB6");
            Text(Margin, 40, "ZONA GAMER", F2, 21, "#FFFFFF");
            Text(Margin, 64, Trim(_reportTitle, 70), F1, 10, "#E9D5FF");
            Text(PageWidth - Margin, 40, $"Turno #{shift.ShiftId}", F2, 12, "#FFFFFF", right: true);
            Text(
                PageWidth - Margin,
                62,
                shift.Status == ShiftStatus.Open ? "Abierto" : "Cerrado",
                F1,
                10,
                "#E9D5FF",
                right: true);
        }

        public void Footer()
        {
            for (var i = 0; i < _pages.Count; i++)
            {
                var page = i + 1;
                var target = _pages[i];
                target.Append(
                    $"BT 0.396 0.459 0.537 rg {F1} 8 Tf 1 0 0 1 {F(Margin)} " +
                    $"{F(PageHeight - 34)} Tm ({Escape(_pageLabel)} - Generado el " +
                    $"{Escape(Fmt.Date(_generatedAt))} - Pagina {page}/{_pages.Count}) Tj ET\n");
            }
        }

        public void Section(string title)
        {
            Ensure(38f);
            FillRect(Margin, Y, ContentWidth, 24, "#EEF2FF");
            Text(Margin + 10, Y + 16, title, F2, 11, "#312E81");
            Y += 30;
            _rowIndex = 0;
        }

        public void Row(string label, string value, string? valueColor = null, bool bold = false)
        {
            Ensure(24f);
            if (_rowIndex++ % 2 == 0)
            {
                FillRect(Margin, Y - 2, ContentWidth, 22, "#F8FAFC");
            }

            Text(Margin + 10, Y + 13, Trim(label, 60), F1, 10, "#475569");
            Text(310, Y + 13, Trim(value, 42), bold ? F2 : F1, 10, valueColor ?? "#0F172A");
            Line(Margin, Y + 20, Margin + ContentWidth, Y + 20, "#E2E8F0", 0.4f);
            Y += 22;
        }

        public void Entry(
            string time,
            string title,
            string detail,
            string amount,
            string amountColor = "#0F172A")
        {
            Ensure(34f);
            if (_rowIndex++ % 2 == 0)
            {
                FillRect(Margin, Y - 2, ContentWidth, 30, "#F8FAFC");
            }

            Text(Margin + 8, Y + 12, time, F1, 9, "#64748B");
            Text(Margin + 52, Y + 11, Trim(title, 55), F2, 10, "#0F172A");
            Text(Margin + 52, Y + 24, Trim(detail, 74), F1, 8, "#64748B");
            Text(PageWidth - Margin - 8, Y + 12, amount, F2, 10, amountColor, right: true);
            Line(Margin, Y + 28, Margin + ContentWidth, Y + 28, "#E2E8F0", 0.4f);
            Y += 32;
        }

        public byte[] Build()
        {
            var contents = _pages.Select(page => Encoding.Latin1.GetBytes(page.ToString())).ToList();
            var pageCount = contents.Count;
            var pageIds = Enumerable.Range(0, pageCount).Select(i => 5 + i).ToList();
            var contentIds = Enumerable.Range(0, pageCount).Select(i => 5 + pageCount + i).ToList();

            using var stream = new MemoryStream();
            var offsets = new int[5 + 2 * pageCount];
            stream.Write(Ascii("%PDF-1.4\n"));

            WriteObject(stream, offsets, 1, "<< /Type /Catalog /Pages 2 0 R >>");
            WriteObject(
                stream,
                offsets,
                2,
                $"<< /Type /Pages /Kids [{string.Join(" ", pageIds.Select(x => $"{x} 0 R"))}] " +
                $"/Count {pageCount} >>");
            WriteObject(
                stream,
                offsets,
                3,
                "<< /Type /Font /Subtype /Type1 /BaseFont /Helvetica /Encoding /WinAnsiEncoding >>");
            WriteObject(
                stream,
                offsets,
                4,
                "<< /Type /Font /Subtype /Type1 /BaseFont /Helvetica-Bold /Encoding /WinAnsiEncoding >>");

            for (var i = 0; i < pageCount; i++)
            {
                WriteObject(
                    stream,
                    offsets,
                    pageIds[i],
                    $"<< /Type /Page /Parent 2 0 R /MediaBox [0 0 595 842] " +
                    $"/Resources << /Font << /F1 3 0 R /F2 4 0 R >> >> " +
                    $"/Contents {contentIds[i]} 0 R >>");
            }

            for (var i = 0; i < pageCount; i++)
            {
                var bytes = new List<byte>();
                bytes.AddRange(Ascii($"<< /Length {contents[i].Length} >>\nstream\n"));
                bytes.AddRange(contents[i]);
                bytes.AddRange(Ascii("\nendstream"));
                WriteObject(stream, offsets, contentIds[i], bytes.ToArray());
            }

            var xrefPosition = stream.Position;
            stream.Write(Ascii($"xref\n0 {offsets.Length}\n"));
            stream.Write(Ascii("0000000000 65535 f \n"));
            for (var i = 1; i < offsets.Length; i++)
            {
                stream.Write(Ascii($"{offsets[i]:D10} 00000 n \n"));
            }

            stream.Write(Ascii(
                $"trailer\n<< /Size {offsets.Length} /Root 1 0 R >>\n" +
                $"startxref\n{xrefPosition}\n%%EOF\n"));
            return stream.ToArray();
        }

        private void Ensure(float needed)
        {
            if (Y + needed <= BottomLimit)
            {
                return;
            }

            _pages.Add(new StringBuilder());
            Y = 70f;
            _rowIndex = 0;
            FillRect(0, 0, PageWidth, 50, "#F1F5F9");
            Text(Margin, 18, "ZONA GAMER", F2, 11, "#681AB6");
            Text(PageWidth - Margin, 18, Trim(_pageLabel, 55), F1, 9, "#475569", right: true);
            Line(Margin, 50, Margin + ContentWidth, 50, "#CBD5E1", 0.6f);
            Y = 62f;
        }

        private void FillRect(float x, float top, float width, float height, string color)
            => Current.Append($"{Color(color)} rg {F(x)} {F(PdfY(top + height))} {F(width)} {F(height)} re f\n");

        private void Line(float x1, float top1, float x2, float top2, string color, float width)
            => Current.Append(
                $"{Fx(width, "F2")} w {Color(color)} RG " +
                $"{F(x1)} {F(PdfY(top1))} m {F(x2)} {F(PdfY(top2))} l S\n");

        private void Text(
            float x,
            float top,
            string text,
            string font,
            float size,
            string color,
            bool right = false)
        {
            var position = right ? x - ApproxWidth(text, size) : x;
            Current.Append(
                $"BT {Color(color)} rg {font} {Fx(size, "F1")} Tf " +
                $"1 0 0 1 {F(position)} {F(PdfY(top))} Tm ({Escape(text)}) Tj ET\n");
        }

        private static float PdfY(float top) => PageHeight - top;

        private static float ApproxWidth(string text, float size) => text.Length * size * 0.52f;

        private static string Trim(string? text, int max)
        {
            var value = text ?? string.Empty;
            return value.Length <= max ? value : value[..max] + "...";
        }

        private static string Color(string hex)
        {
            var value = hex.TrimStart('#');
            var r = Convert.ToInt32(value[..2], 16) / 255f;
            var g = Convert.ToInt32(value[2..4], 16) / 255f;
            var b = Convert.ToInt32(value[4..6], 16) / 255f;
            return $"{Fx(r, "F3")} {Fx(g, "F3")} {Fx(b, "F3")}";
        }

        private static string F(float value) => Fx(value, "0.##");

        private static string Fx(float value, string format)
            => value.ToString(format, System.Globalization.CultureInfo.InvariantCulture);

        private static string Escape(string text)
        {
            var builder = new StringBuilder(text.Length);
            foreach (var original in text)
            {
                var c = original switch
                {
                    '\u2018' or '\u2019' or '\u02BC' => '\'',
                    '\u201C' or '\u201D' => '"',
                    '\u2013' or '\u2014' or '\u2212' => '-',
                    '\u2026' => '.',
                    '\u2022' or '\u00B7' => '-',
                    _ => original,
                };

                switch (c)
                {
                    case '\\':
                        builder.Append("\\\\");
                        break;
                    case '(':
                        builder.Append("\\(");
                        break;
                    case ')':
                        builder.Append("\\)");
                        break;
                    default:
                        builder.Append(c <= 255 ? c : '?');
                        break;
                }
            }

            return builder.ToString();
        }

        private static void WriteObject(MemoryStream stream, int[] offsets, int number, string body)
            => WriteObject(stream, offsets, number, Ascii(body));

        private static void WriteObject(MemoryStream stream, int[] offsets, int number, byte[] body)
        {
            offsets[number] = (int)stream.Position;
            stream.Write(Ascii($"{number} 0 obj\n"));
            stream.Write(body);
            stream.Write(Ascii("\nendobj\n"));
        }
    }
}
