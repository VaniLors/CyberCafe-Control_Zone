using CyberCafe.Desktop.Services;

namespace CyberCafe.Tests;

public class DesktopSessionStoreTests
{
    [Fact]
    public void Recuerda_el_perfil_hasta_que_se_cierra_sesion()
    {
        var temp = Path.Combine(Path.GetTempPath(), $"cybercafe-session-{Guid.NewGuid():N}");
        Directory.CreateDirectory(temp);

        try
        {
            var store = new DesktopSessionStore(temp);
            Assert.Null(store.Load());

            store.Save(7);
            Assert.Equal(7, store.Load());

            store.Clear();
            Assert.Null(store.Load());
        }
        finally
        {
            if (Directory.Exists(temp))
            {
                Directory.Delete(temp, recursive: true);
            }
        }
    }
}
