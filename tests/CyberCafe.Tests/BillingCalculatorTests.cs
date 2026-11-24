using CyberCafe.Domain.Billing;

namespace CyberCafe.Tests;

public class BillingCalculatorTests
{
    private static readonly BillingSnapshot PcRate = new(4m, 30, 30, 0);
    private static readonly BillingSnapshot BillarRate = new(8m, 30, 30, 0);

    [Theory]
    [InlineData(30, 2)]
    [InlineData(60, 4)]
    [InlineData(90, 6)]
    [InlineData(120, 8)]
    public void Pc_cobra_los_bloques_esperados(int minutes, decimal expected)
    {
        var result = BillingCalculator.CalculateForMinutes(minutes, PcRate);

        Assert.Equal(expected, result.Amount);
        Assert.Equal(minutes, result.BillableMinutes);
    }

    [Fact]
    public void Un_minuto_extra_redondea_al_siguiente_bloque()
    {
        var result = BillingCalculator.CalculateForMinutes(61, PcRate);

        Assert.Equal(90, result.BillableMinutes);
        Assert.Equal(6m, result.Amount);
    }

    [Fact]
    public void Menos_del_minimo_cobra_el_minimo()
    {
        var result = BillingCalculator.CalculateForMinutes(5, PcRate);

        Assert.Equal(30, result.BillableMinutes);
        Assert.Equal(2m, result.Amount);
    }

    [Fact]
    public void Respeta_la_cortesia()
    {
        var rate = new BillingSnapshot(4m, 30, 30, 5);
        var start = new DateTimeOffset(2026, 1, 1, 10, 0, 0, TimeSpan.Zero);

        var result = BillingCalculator.Calculate(start, start.AddMinutes(4), rate);

        Assert.True(result.WithinGrace);
        Assert.Equal(0m, result.Amount);
    }

    [Fact]
    public void Billar_65_minutos_cobra_90_minutos()
    {
        var start = new DateTimeOffset(2026, 1, 1, 20, 0, 0, TimeSpan.Zero);
        var result = BillingCalculator.Calculate(start, start.AddMinutes(65), BillarRate);

        Assert.Equal(90, result.BillableMinutes);
        Assert.Equal(12m, result.Amount);
    }

    [Fact]
    public void Prepago_detecta_extra_y_saldo_no_usado()
    {
        Assert.Equal(2m, BillingCalculator.ExtraDue(6m, 4m));
        Assert.Equal(0m, BillingCalculator.ExtraDue(4m, 6m));
        Assert.Equal(2m, BillingCalculator.UnusedPrepaid(4m, 6m));
    }
}
