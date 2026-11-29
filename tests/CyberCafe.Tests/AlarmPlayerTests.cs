using System.Reflection;
using System.Runtime.InteropServices;
using CyberCafe.Desktop.Services;

namespace CyberCafe.Tests;

public class AlarmPlayerTests
{
    [Fact]
    public void MciSendString_usa_el_entry_point_real_de_winmm()
    {
        var method = typeof(AlarmPlayer).GetMethod(
            "MciSendString",
            BindingFlags.NonPublic | BindingFlags.Static);

        Assert.NotNull(method);

        var dllImport = method.GetCustomAttribute<DllImportAttribute>();
        Assert.NotNull(dllImport);
        Assert.Equal("winmm.dll", dllImport.Value);
        Assert.Equal("mciSendStringW", dllImport.EntryPoint);
        Assert.True(dllImport.ExactSpelling);
    }

    [Fact]
    public void PlaySound_usa_el_entry_point_real_de_winmm()
    {
        var method = typeof(AlarmPlayer).GetMethod(
            "PlaySound",
            BindingFlags.NonPublic | BindingFlags.Static);

        Assert.NotNull(method);

        var dllImport = method.GetCustomAttribute<DllImportAttribute>();
        Assert.NotNull(dllImport);
        Assert.Equal("winmm.dll", dllImport.Value);
        Assert.Equal("PlaySoundW", dllImport.EntryPoint);
        Assert.True(dllImport.ExactSpelling);
    }
}
