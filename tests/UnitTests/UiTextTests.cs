using System.Globalization;
using FloppyConsole;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace UnitTests;

[TestClass]
public class UiTextTests
{
    [TestMethod]
    public void ItalianAndEnglishResourcesAreAvailable()
    {
        var it = CultureInfo.GetCultureInfo("it");
        var en = CultureInfo.GetCultureInfo("en");
        Assert.AreEqual("Avvia", UiText.Get("Launch", it));
        Assert.AreEqual("Launch", UiText.Get("Launch", en));
        Assert.AreEqual("Inserisci un floppy", UiText.Get("Insert", it));
        Assert.AreEqual("Insert a floppy", UiText.Get("Insert", en));
        Assert.AreEqual("SIMULAZIONE: ", UiText.Get("Simulation", it));
        Assert.AreEqual("SIMULATION: ", UiText.Get("Simulation", en));
    }
}
