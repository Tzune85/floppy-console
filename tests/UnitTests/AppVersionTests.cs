using FloppyConsole;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace UnitTests;

[TestClass]
public class AppVersionTests
{
    [TestMethod]
    public void DisplayVersionMatchesApplicationAssembly()
    {
        var expected = typeof(AppVersion).Assembly.GetName().Version!.ToString(3);
        Assert.AreEqual(expected, AppVersion.Number);
        Assert.AreEqual("v" + expected, AppVersion.Display);
    }

    [TestMethod]
    public void PackageCheckRejectsWrongVersionBeforeResourceAccess()
    {
        Assert.AreEqual(3, PackageCheck.Run("not-the-assembly-version"));
    }
}
