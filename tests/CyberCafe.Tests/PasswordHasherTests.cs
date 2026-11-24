using CyberCafe.Domain.Security;

namespace CyberCafe.Tests;

public class PasswordHasherTests
{
    [Fact]
    public void Verifica_la_contrasena_correcta()
    {
        var hash = PasswordHasher.Hash("1234");

        Assert.True(PasswordHasher.Verify("1234", hash));
        Assert.False(PasswordHasher.Verify("4321", hash));
    }

    [Fact]
    public void Cada_hash_usa_una_sal_distinta()
    {
        var a = PasswordHasher.Hash("misma-clave");
        var b = PasswordHasher.Hash("misma-clave");

        Assert.NotEqual(a, b);
        Assert.True(PasswordHasher.Verify("misma-clave", a));
        Assert.True(PasswordHasher.Verify("misma-clave", b));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("texto-invalido")]
    public void Rechaza_hashes_invalidos(string? stored)
    {
        Assert.False(PasswordHasher.Verify("1234", stored));
    }
}
