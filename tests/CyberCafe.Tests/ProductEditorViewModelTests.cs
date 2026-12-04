using CyberCafe.Contracts;
using CyberCafe.Desktop.ViewModels;
using CyberCafe.Domain;

namespace CyberCafe.Tests;

public class ProductEditorViewModelTests
{
    private static readonly DateTimeOffset Now = new(2026, 11, 27, 12, 0, 0, TimeSpan.Zero);

    [Fact]
    public void El_numero_de_casillas_es_el_stock_anotado()
    {
        var view = new ProductView(
            1,
            "Galletas",
            ProductCategory.Snack,
            5m,
            5,
            true,
            null,
            0,
            []);

        var row = new ProductEditorViewModel(view);

        Assert.Equal(5, row.VendiCells.Count);
        Assert.False(row.IsSoldOut);
        Assert.Equal(string.Empty, row.SoldOutText);
    }

    [Fact]
    public void Las_casillas_no_encogen_al_vender_y_muestran_agotado_al_final()
    {
        var row = new ProductEditorViewModel(new ProductView(
            1,
            "Galletas",
            ProductCategory.Snack,
            5m,
            5,
            true,
            null,
            0,
            []));

        var afterOne = new ProductView(
            1,
            "Galletas",
            ProductCategory.Snack,
            5m,
            4,
            true,
            null,
            1,
            [new ProductSaleView(11, 5m, Now)]);
        row.Update(afterOne);

        Assert.Equal(5, row.VendiCells.Count);
        Assert.Single(row.VendiCells, x => x.IsMarked);
        Assert.Equal(1, row.Quantity);
        Assert.False(row.IsSoldOut);

        var allSales = Enumerable.Range(0, 5)
            .Select(i => new ProductSaleView(11 + i, 5m, Now.AddMinutes(i)))
            .ToList();
        row.Update(new ProductView(
            1,
            "Galletas",
            ProductCategory.Snack,
            5m,
            0,
            true,
            null,
            5,
            allSales));

        Assert.Equal(5, row.VendiCells.Count);
        Assert.Equal(5, row.Quantity);
        Assert.True(row.IsSoldOut);
        Assert.Equal("Agotado: Galletas", row.SoldOutText);
    }

    [Fact]
    public void Un_producto_sin_stock_no_se_marca_como_agotado()
    {
        var row = new ProductEditorViewModel(new ProductView(
            2,
            "Cubata",
            ProductCategory.Alcohol,
            15m,
            null,
            true));

        Assert.Equal(ProductEditorViewModel.DefaultVendiColumnCount, row.VendiCells.Count);
        Assert.False(row.HasDefinedStock);
        Assert.False(row.IsSoldOut);
    }

    [Fact]
    public void La_cantidad_editada_se_guarda_como_stock()
    {
        var row = new ProductEditorViewModel(new ProductView(
            1,
            "Galletas",
            ProductCategory.Snack,
            5m,
            5,
            true,
            null,
            0,
            []));

        row.StockText = "8";

        var request = row.Build(out var error);

        Assert.Equal(string.Empty, error);
        Assert.NotNull(request);
        Assert.Equal(8, request!.Stock);
    }

    [Fact]
    public void La_cantidad_vacia_deja_el_producto_sin_stock()
    {
        var row = new ProductEditorViewModel(new ProductView(
            2,
            "Cubata",
            ProductCategory.Alcohol,
            15m,
            10,
            true));

        row.StockText = string.Empty;

        var request = row.Build(out var error);

        Assert.Equal(string.Empty, error);
        Assert.NotNull(request);
        Assert.Null(request!.Stock);
    }
}
