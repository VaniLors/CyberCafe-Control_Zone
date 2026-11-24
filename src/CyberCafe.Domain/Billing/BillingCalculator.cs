namespace CyberCafe.Domain.Billing;

/// <summary>
/// Copia inmutable de una tarifa. Se guarda dentro de cada sesión para que
/// los cambios de precio futuros no alteren cuentas antiguas.
/// </summary>
public readonly record struct BillingSnapshot(
    decimal PricePerHour,
    int MinimumMinutes,
    int BillingIncrementMinutes,
    int GraceMinutes);

public readonly record struct BillingResult(
    int ElapsedMinutes,
    int BillableMinutes,
    decimal Amount,
    bool WithinGrace);

public static class BillingCalculator
{
    /// <summary>
    /// Calcula el cobro de una sesión entre dos momentos.
    /// Regla por defecto: 4 Bs/hora, mínimo 30 min, redondeo cada 30 min.
    /// Ejemplos: 30 min = 2 Bs, 60 min = 4 Bs, 90 min = 6 Bs, 61 min = 6 Bs.
    /// </summary>
    public static BillingResult Calculate(
        DateTimeOffset startedAt,
        DateTimeOffset endedAt,
        BillingSnapshot rate)
    {
        if (endedAt < startedAt)
        {
            endedAt = startedAt;
        }

        var elapsedMinutes = (int)Math.Ceiling((endedAt - startedAt).TotalMinutes);
        if (elapsedMinutes < 0)
        {
            elapsedMinutes = 0;
        }

        if (rate.GraceMinutes > 0 && elapsedMinutes <= rate.GraceMinutes)
        {
            return new BillingResult(elapsedMinutes, 0, 0m, true);
        }

        return CalculateForMinutes(elapsedMinutes, rate);
    }

    /// <summary>
    /// Calcula el precio de un bloque de minutos (usado para prepago).
    /// No aplica minutos de cortesía.
    /// </summary>
    public static BillingResult CalculateForMinutes(int minutes, BillingSnapshot rate)
    {
        if (minutes < 0)
        {
            minutes = 0;
        }

        var increment = rate.BillingIncrementMinutes <= 0 ? 1 : rate.BillingIncrementMinutes;
        var minimum = Math.Max(0, rate.MinimumMinutes);
        var billable = Math.Max(minimum, RoundUp(minutes, increment));
        var amount = Math.Round(
            billable / 60m * rate.PricePerHour,
            2,
            MidpointRounding.AwayFromZero);

        return new BillingResult(minutes, billable, amount, false);
    }

    /// <summary>Lo que falta cobrar cuando ya se pagó un prepago.</summary>
    public static decimal ExtraDue(decimal totalCharge, decimal prepaidAmount)
        => Math.Max(0m, totalCharge - prepaidAmount);

    /// <summary>Saldo a favor si el cliente se fue antes de consumir todo el prepago.</summary>
    public static decimal UnusedPrepaid(decimal totalCharge, decimal prepaidAmount)
        => Math.Max(0m, prepaidAmount - totalCharge);

    public static int RoundUp(int value, int step)
    {
        if (step <= 1)
        {
            return value;
        }

        return (value + step - 1) / step * step;
    }
}
