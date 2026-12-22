using System.Windows.Forms;
using WayPoint.App;
using WayPoint.Core.Pages;

namespace WayPoint.Tests;

/// <summary>A page window is never a stranger's: it carries the wayPoint diamond and says what it is for.</summary>
public sealed class PageWindowFrameTests
{
    private static byte[] Bytes(System.Drawing.Icon icon)
    {
        using var stream = new MemoryStream();
        icon.Save(stream);
        return stream.ToArray();
    }

    [Theory]
    [InlineData("Sign in to vAMSYS · wayPoint")]
    [InlineData(PageTitles.ChooseAirline)]
    [InlineData("Sign in to VATSIM · wayPoint")]
    public void The_page_window_carries_the_diamond_and_the_title(string title)
    {
        using var diamond = TrayIcon.Draw();
        var form = WebViewPageHost.Window.NewForm(title);
        var icon = form.Icon!;
        Assert.Equal(title, form.Text);
        Assert.True(form.ShowIcon);
        Assert.Equal(Bytes(diamond), Bytes(icon));
        form.Dispose();
        // The icon goes with the form.
        Assert.Throws<ObjectDisposedException>(() => _ = icon.Handle);
    }

    [Fact]
    public void The_titles_say_what_each_window_is_for()
    {
        Assert.Equal("Sign in to vAMSYS · wayPoint", VamsysPages.Title);
        Assert.Equal("Choose your airline · wayPoint", PageTitles.ChooseAirline);
        Assert.Equal("Sign in to VATSIM · wayPoint", VatsimForm.Place.Title);
        Assert.Equal("myVATSIM · wayPoint", VatsimForm.Place.LookTitle);
    }
}
