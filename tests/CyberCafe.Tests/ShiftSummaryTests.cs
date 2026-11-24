using CyberCafe.Domain;

namespace CyberCafe.Tests;

public class ShiftSummaryTests
{
    [Fact]
    public void Calcula_efectivo_esperado_y_diferencia()
    {
        var shift = new Shift
        {
            Id = 1,
            EmployeeId = 1,
            Employee = new Employee { Id = 1, DisplayName = "Luis" },
            OpeningCash = 100m,
            Status = ShiftStatus.Closed,
            CountedCash = 130m,
        };

        var sales = new List<Sale>
        {
            new() { Total = 10m, PaymentMethod = PaymentMethod.Cash, Kind = SaleKind.Session, SessionId = 1 },
            new() { Total = 15m, PaymentMethod = PaymentMethod.Cash, Kind = SaleKind.Product },
            new() { Total = 5m, PaymentMethod = PaymentMethod.Qr, Kind = SaleKind.Product },
            new() { Total = 99m, PaymentMethod = PaymentMethod.Cash, Kind = SaleKind.Manual, IsVoided = true },
        };

        var movements = new List<CashMovement>
        {
            new() { Type = CashMovementType.Expense, Amount = 5m },
            new() { Type = CashMovementType.Income, Amount = 10m },
        };

        var summary = ShiftSummaryCalculator.Build(shift, sales, movements);

        Assert.Equal(30m, summary.TotalSales);
        Assert.Equal(25m, summary.CashSales);
        Assert.Equal(5m, summary.QrSales);
        Assert.Equal(130m, summary.ExpectedCash);
        Assert.Equal(0m, summary.Difference);
        Assert.Equal(1, summary.SessionCount);
    }

    [Fact]
    public void Separa_ventas_por_tipo()
    {
        var shift = new Shift
        {
            Id = 1,
            EmployeeId = 1,
            Employee = new Employee { Id = 1, DisplayName = "Andres" },
            OpeningCash = 0m,
        };

        var sales = new List<Sale>
        {
            new() { Total = 4m, PaymentMethod = PaymentMethod.Cash, Kind = SaleKind.Session },
            new() { Total = 8m, PaymentMethod = PaymentMethod.Cash, Kind = SaleKind.Session },
            new() { Total = 3m, PaymentMethod = PaymentMethod.Cash, Kind = SaleKind.Product },
            new() { Total = 2m, PaymentMethod = PaymentMethod.Qr, Kind = SaleKind.Manual },
        };

        var summary = ShiftSummaryCalculator.Build(shift, sales, []);

        Assert.Equal(17m, summary.TotalSales);
        Assert.Equal(12m, summary.SessionSales);
        Assert.Equal(3m, summary.ProductSales);
        Assert.Equal(2m, summary.ManualSales);
        Assert.Equal(15m, summary.ExpectedCash);
        Assert.Equal(2m, summary.QrSales);
    }
}
