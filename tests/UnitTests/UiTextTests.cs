using System.Globalization;
using System.Collections;
using System.Linq;
using System.Resources;
using FloppyConsole;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace UnitTests;

[TestClass]
public class UiTextTests
{
    [TestMethod]
    public void EnglishResourcesHaveExactlyTheSameKeysAsItalian()
    {
        var manager = new ResourceManager("FloppyConsole.UiStrings", typeof(UiText).Assembly);
        var italian = manager.GetResourceSet(CultureInfo.InvariantCulture, true, false)!;
        var english = manager.GetResourceSet(CultureInfo.GetCultureInfo("en"), true, false)!;
        var italianKeys = italian.Cast<DictionaryEntry>().Select(entry => (string)entry.Key).OrderBy(key => key).ToArray();
        var englishKeys = english.Cast<DictionaryEntry>().Select(entry => (string)entry.Key).OrderBy(key => key).ToArray();
        CollectionAssert.AreEqual(italianKeys, englishKeys);
        Assert.IsTrue(italianKeys.Length > 30);
    }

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
