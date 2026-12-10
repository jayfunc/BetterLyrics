using BetterLyrics.Sdk.Abstractions.Plugins;
using BetterLyrics.Sdk.Enums;
using BetterLyrics.Sdk.Interfaces.Plugins;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using System.Text.Json;

namespace BetterLyrics.Core.Tests.Sdk;

[TestClass]
public sealed class PluginConfigBaseTests
{
    private sealed class FakeConfigurator : IConfigurator
    {
        public Dictionary<string, object> Values { get; } = [];

        public object Get(string key, object defaultValue)
        {
            return Values.TryGetValue(key, out var value) ? value : defaultValue;
        }

        public void Set(string key, object value, ConfigChangedBy configChangedBy)
        {
            Values[key] = value;
        }

        public event EventHandler<string, ConfigChangedBy>? OnConfigChanged;
    }

    private enum Mode
    {
        Fast,
        Precise
    }

    private sealed class TestConfig : PluginConfigBase
    {
        public string ReadString() => Get("fallback");

        public int ReadInt() => Get(7);

        public bool ReadBool() => Get(false);

        public Mode ReadMode() => Get(Mode.Fast);
    }

    [TestMethod]
    public void ReadsValuesPersistedAsJsonElements()
    {
        // SettingsIO deserializes Dictionary<string, object> into JsonElement values.
        using var document = JsonDocument.Parse(
            """{"ReadString":"hello","ReadInt":42,"ReadBool":true,"ReadMode":"Precise"}""");

        var configurator = new FakeConfigurator();
        foreach (var property in document.RootElement.EnumerateObject())
            configurator.Values[property.Name] = property.Value.Clone();

        var config = new TestConfig();
        config.BindConfigurator(configurator);

        Assert.AreEqual("hello", config.ReadString());
        Assert.AreEqual(42, config.ReadInt());
        Assert.IsTrue(config.ReadBool());
        Assert.AreEqual(Mode.Precise, config.ReadMode());
    }

    [TestMethod]
    public void FallsBackToDefaultsWhenValuesAreMissing()
    {
        var config = new TestConfig();
        config.BindConfigurator(new FakeConfigurator());

        Assert.AreEqual("fallback", config.ReadString());
        Assert.AreEqual(7, config.ReadInt());
        Assert.IsFalse(config.ReadBool());
        Assert.AreEqual(Mode.Fast, config.ReadMode());
    }
}
