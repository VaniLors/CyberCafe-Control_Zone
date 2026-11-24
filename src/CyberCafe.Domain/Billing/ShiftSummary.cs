using CyberCafe.Domain.Billing;

namespace CyberCafe.Domain;

public sealed record ShiftSummary(
    int ShiftId,
    int EmployeeId,
    string EmployeeName,
    DateTimeOffset OpenedAt,
    DateTimeOffset? ClosedAt,
    ShiftStatus Status,
    decimal OpeningCash,
    decimal ExpectedCash,
    decimal? CountedCash,
    decimal? Difference,
    decimal TotalSales,
    decimal CashSales,
    decimal QrSales,
    decimal CardSales,
    decimal OtherSales,
    decimal SessionSales,
    decimal ProductSales,
    decimal ManualSales,
    decimal CashIncome,
    decimal CashExpenses,
    decimal CashWithdrawals,
    int SaleCount,
    int SessionCount)
{
    public static ShiftSummary Empty(Employee employee) => new(
        0,
        employee.Id,
        employee.DisplayName,
        DateTimeOffset.UtcNow,
        null,
        ShiftStatus.Open,
        0m,
        0m,
        null,
        null,
        0m, 0m, 0m, 0m, 0m, 0m, 0m, 0m, 0m, 0m, 0m, 0, 0);
}

public static class ShiftSummaryCalculator
{
    public static ShiftSummary Build(
        Shift shift,
        IEnumerable<Sale> sales,
        IEnumerable<CashMovement> movements,
        DateTimeOffset? now = null)
    {
        var validSales = sales.Where(s => !s.IsVoided).ToList();
        var validMovements = movements.ToList();

        var totalSales = validSales.Sum(s => s.Total);
        var cashSales = validSales
            .Where(s => s.PaymentMethod == PaymentMethod.Cash)
            .Sum(s => s.Total);

        var cashIncome = validMovements
            .Where(m => m.Type == CashMovementType.Income)
            .Sum(m => m.Amount);
        var cashExpenses = validMovements
            .Where(m => m.Type == CashMovementType.Expense)
            .Sum(m => m.Amount);
        var cashWithdrawals = validMovements
            .Where(m => m.Type == CashMovementType.Withdrawal)
            .Sum(m => m.Amount);

        var expectedCash = shift.OpeningCash
            + cashSales
            + cashIncome
            - cashExpenses
            - cashWithdrawals;

        var difference = shift.CountedCash.HasValue
            ? Math.Round(shift.CountedCash.Value - expectedCash, 2, MidpointRounding.AwayFromZero)
            : (decimal?)null;

        var sessions = validSales
            .Where(s => s.Kind == SaleKind.Session)
            .Select(s => s.SessionId)
            .Where(id => id.HasValue)
            .Distinct()
            .Count();

        return new ShiftSummary(
            shift.Id,
            shift.EmployeeId,
            shift.Employee?.DisplayName ?? string.Empty,
            shift.OpenedAt,
            shift.ClosedAt,
            shift.Status,
            shift.OpeningCash,
            Math.Round(expectedCash, 2, MidpointRounding.AwayFromZero),
            shift.CountedCash,
            difference,
            Round(totalSales),
            Round(cashSales),
            Round(validSales.Where(s => s.PaymentMethod == PaymentMethod.Qr).Sum(s => s.Total)),
            Round(validSales.Where(s => s.PaymentMethod == PaymentMethod.Card).Sum(s => s.Total)),
            Round(validSales.Where(s => s.PaymentMethod == PaymentMethod.Other).Sum(s => s.Total)),
            Round(validSales.Where(s => s.Kind == SaleKind.Session).Sum(s => s.Total)),
            Round(validSales.Where(s => s.Kind == SaleKind.Product).Sum(s => s.Total)),
            Round(validSales.Where(s => s.Kind == SaleKind.Manual).Sum(s => s.Total)),
            Round(cashIncome),
            Round(cashExpenses),
            Round(cashWithdrawals),
            validSales.Count,
            sessions);
    }

    private static decimal Round(decimal value)
        => Math.Round(value, 2, MidpointRounding.AwayFromZero);
}

public static class SessionChargeCalculator
{
    public sealed record Result(
        TimeSpan Elapsed,
        int ElapsedMinutes,
        int BillableMinutes,
        decimal TotalCharge,
        decimal PrepaidAmount,
        decimal ExtraDue,
        decimal UnusedPrepaid);

    public static Result Calculate(CafeSession session, DateTimeOffset at)
    {
        var end = session.EndedAt ?? at;
        var billing = BillingCalculator.Calculate(session.StartedAt, end, session.Billing);
        var extra = BillingCalculator.ExtraDue(billing.Amount, session.PrepaidAmount);
        var unused = BillingCalculator.UnusedPrepaid(billing.Amount, session.PrepaidAmount);

        return new Result(
            end - session.StartedAt,
            billing.ElapsedMinutes,
            billing.BillableMinutes,
            billing.Amount,
            session.PrepaidAmount,
            extra,
            unused);
    }
}
